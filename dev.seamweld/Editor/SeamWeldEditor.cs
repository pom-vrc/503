using System.Collections.Generic;
using System.IO;
using System.Linq;
using SeamWeld.Runtime;
using UnityEditor;
using UnityEngine;

namespace SeamWeld.Editors
{
    /// <summary>
    /// Custom inspector for SeamWeldTarget: renderer/weld-distance fields, a live scene preview
    /// (mirrors dev.shapekeydecimator's preview button), and a "bake" button that runs the weld right
    /// now on duplicates and saves the result as real, inspectable assets. The live NDMF build path
    /// (Play mode / upload) is unaffected by either of these.
    /// </summary>
    [CustomEditor(typeof(SeamWeldTarget))]
    public class SeamWeldEditor : Editor
    {
        private const string ToolName = "Seam Weld";
        private const string OutputFolder = "Assets/SeamWeld Output";

        /// <summary>Idle time after a settings change before a live preview is rebuilt.</summary>
        private const double PreviewRebuildDelay = 0.35d;

        private double _previewDirtySince = -1d;
        private bool _previewRebuildQueued;

        private static string T(string english) => SeamWeldLocalization.T(english);
        private static string T(string english, params object[] args) => SeamWeldLocalization.T(english, args);

        public override void OnInspectorGUI()
        {
            var my = (SeamWeldTarget)target;
            my.SanitizeInEditor();

            SeamWeldLocalization.DrawLanguageBar();

            serializedObject.Update();
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty(nameof(SeamWeldTarget.renderers)),
                new GUIContent(T("Skinned Meshes"),
                    T("Two or more Skinned Mesh Renderers whose shared boundary should be blended into one continuous surface (e.g. a face mesh and a body mesh). Assumes the avatar is in its rest/bind pose.")),
                true);
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty(nameof(SeamWeldTarget.weldDistance)),
                new GUIContent(T("Weld Distance"),
                    T("How close two vertices from different renderers must be (in meters) to be treated as the same seam point. Too small and a genuine gap won't be found; too large risks matching unrelated nearby geometry.")));
            serializedObject.ApplyModifiedProperties();

            if (SeamWeldProcessor.CountValidRenderers(my) < 2)
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(
                    T("Add at least two Skinned Mesh Renderers above - Seam Weld needs two meshes to find a shared boundary between."),
                    MessageType.Warning);
                return;
            }

            EditorGUILayout.Space();
            DrawPreviewSection(my);

            EditorGUILayout.Space();
            DrawBakeSection(my);
        }

        // ------------------------------------------------------------------ preview

        /// <summary>
        /// Preview toggle, plus the debounced rebuild when settings change while it is on. Rebuilds
        /// wait for the drag to finish and for a short idle gap, so scrubbing the weld distance
        /// queues exactly one rebuild instead of one per frame.
        /// </summary>
        private void DrawPreviewSection(SeamWeldTarget my)
        {
            var markers = SeamWeldPreviewManager.GetMarkers(my);
            var previewing = markers.Count > 0;

            if (previewing && !_previewRebuildQueued && SeamWeldPreviewManager.IsStale(my, markers))
            {
                if (_previewDirtySince < 0d) _previewDirtySince = EditorApplication.timeSinceStartup;

                var settled = GUIUtility.hotControl == 0 &&
                              EditorApplication.timeSinceStartup - _previewDirtySince > PreviewRebuildDelay;
                if (settled)
                {
                    _previewRebuildQueued = true;
                    var component = my;
                    EditorApplication.delayCall += () =>
                    {
                        _previewRebuildQueued = false;
                        _previewDirtySince = -1d;
                        if (component == null) return;
                        SeamWeldPreviewManager.Enable(component, out _, out _);
                        if (this != null) Repaint();
                    };
                }
                else
                {
                    Repaint();
                }
            }
            else if (!_previewRebuildQueued)
            {
                _previewDirtySince = -1d;
            }

            var previousColor = GUI.backgroundColor;
            if (previewing) GUI.backgroundColor = SeamWeldPreviewManager.OnBackgroundColor;

            var label = previewing
                ? (_previewDirtySince >= 0d ? T("PREVIEW ON  •  updating…") : T("PREVIEW ON  •  click to turn off"))
                : T("Preview Seam Weld");
            var toggled = GUILayout.Button(label, GUILayout.Height(26f));

            GUI.backgroundColor = previousColor;

            if (toggled)
            {
                if (previewing)
                {
                    SeamWeldPreviewManager.Disable(my);
                    previewing = false;
                }
                else
                {
                    previewing = SeamWeldPreviewManager.Enable(my, out _, out _);
                    if (!previewing)
                    {
                        EditorUtility.DisplayDialog(ToolName,
                            T("Nothing to preview. No boundary vertices were found within the weld distance - try raising it, or check that the selected meshes actually meet near each other."),
                            T("OK"));
                    }
                }
                _previewDirtySince = -1d;
                Repaint();
            }

            markers = SeamWeldPreviewManager.GetMarkers(my);
            if (markers.Count > 0)
            {
                var affectedRenderers = markers.Select(m => m.original).Where(r => r != null).Distinct().Count();
                EditorGUILayout.HelpBox(
                    T("{0} boundary vertex group(s) found across {1} renderer(s).", markers[0].boundaryGroupCount, affectedRenderers),
                    MessageType.None);
            }

            GUILayout.Label(previewing
                    ? T("Showing a temporary welded duplicate of each affected renderer; the originals are switched off. Turning preview off restores them and deletes the duplicates. Preview also ends automatically when you enter Play mode.")
                    : T("Temporarily swaps in a welded duplicate of each affected renderer so you can judge the result in the scene. Nothing is saved and the duplicates never enter a scene file or a build."),
                EditorStyles.wordWrappedMiniLabel);
        }

        // ------------------------------------------------------------------ bake

        private static void DrawBakeSection(SeamWeldTarget my)
        {
            GUILayout.Label(
                T("Welding happens during the build (Play mode or avatar upload). Your original mesh assets are never modified."),
                EditorStyles.wordWrappedMiniLabel);

            if (GUILayout.Button(T("Create Welded Copy In Hierarchy"), GUILayout.Height(26f)))
            {
                // Baking from a preview-disabled original would be confusing, so drop it first.
                SeamWeldPreviewManager.Disable(my);
                CreateWeldedCopies(my);
            }

            GUILayout.Label(
                T("Bakes the result now: saves the welded meshes as assets and adds a welded duplicate of each affected renderer next to the original."),
                EditorStyles.wordWrappedMiniLabel);
        }

        private static void CreateWeldedCopies(SeamWeldTarget my)
        {
            List<SeamWeldProcessor.Result> results;
            int boundaryGroupCount;
            try
            {
                EditorUtility.DisplayProgressBar(ToolName, T("Welding…"), 0.5f);
                results = SeamWeldProcessor.Process(my, out boundaryGroupCount, out _);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (results.Count == 0)
            {
                EditorUtility.DisplayDialog(ToolName,
                    T("Nothing to weld. No boundary vertices were found within the weld distance - try raising it, or check that the selected meshes actually meet near each other."),
                    T("OK"));
                return;
            }

            if (!AssetDatabase.IsValidFolder(OutputFolder))
                AssetDatabase.CreateFolder("Assets", "SeamWeld Output");

            var created = new List<GameObject>();
            foreach (var result in results)
            {
                var source = result.renderer;
                if (source == null || source.sharedMesh == null) continue;

                var assetPath = AssetDatabase.GenerateUniqueAssetPath(
                    $"{OutputFolder}/{SanitizeFileName(source.sharedMesh.name)}_Welded.asset");
                result.mesh.name = Path.GetFileNameWithoutExtension(assetPath);
                AssetDatabase.CreateAsset(result.mesh, assetPath);

                var copy = Object.Instantiate(source.gameObject, source.transform.parent);
                copy.name = source.gameObject.name + " (Seam Welded)";
                copy.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);

                foreach (var stale in copy.GetComponentsInChildren<SeamWeldTarget>(true)) Object.DestroyImmediate(stale);

                var copiedRenderer = copy.GetComponent<SkinnedMeshRenderer>();
                if (copiedRenderer == null)
                {
                    Object.DestroyImmediate(copy);
                    continue;
                }
                copiedRenderer.sharedMesh = result.mesh;

                Undo.RegisterCreatedObjectUndo(copy, "Create Welded Copy");
                created.Add(copy);
            }

            AssetDatabase.SaveAssets();
            if (created.Count > 0) Selection.objects = created.Cast<Object>().ToArray();

            EditorUtility.DisplayDialog(ToolName,
                T("Created welded copies: {0} renderer(s), {1} boundary vertex group(s).\n\nMeshes saved to {2}.",
                    created.Count, boundaryGroupCount, OutputFolder),
                T("OK"));
        }

        private static string SanitizeFileName(string value)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }
    }
}
