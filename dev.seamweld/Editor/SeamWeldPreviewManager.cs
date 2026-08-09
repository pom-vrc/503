using System.Collections.Generic;
using SeamWeld.Runtime;
using UnityEditor;
using UnityEngine;

namespace SeamWeld.Editors
{
    /// <summary>
    /// Temporary in-scene preview of the welded result. Mirrors
    /// dev.shapekeydecimator's ShapeKeyDecimatorPreviewManager: preview state is never held in
    /// editor-side static fields, only in <see cref="SeamWeldPreviewMarker"/> components scattered
    /// through the scene, so "is this component previewing?" is answered by scanning the scene
    /// rather than trusting state that a domain reload or a crash could desync.
    ///
    /// Each affected renderer gets a duplicate sibling GameObject showing the welded mesh, while the
    /// original is disabled - the same shape as the decimator's preview, and for the same reason:
    /// it keeps the original renderer's mesh reference completely untouched, so hashing "what would
    /// this preview be built from" never has to special-case "currently previewing".
    /// </summary>
    [InitializeOnLoad]
    public static class SeamWeldPreviewManager
    {
        private static readonly Color OnColor = new Color(0.36f, 0.82f, 0.42f);

        static SeamWeldPreviewManager()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) DisableAll();
            };
            AssemblyReloadEvents.beforeAssemblyReload += DisableAll;
            EditorApplication.delayCall += SweepOrphans;
        }

        // ------------------------------------------------------------------ queries

        public static List<SeamWeldPreviewMarker> GetMarkers(SeamWeldTarget component) => FindMarkers(component);

        public static bool IsPreviewing(SeamWeldTarget component) => FindMarkers(component).Count > 0;

        public static int GetBuiltHash(IList<SeamWeldPreviewMarker> markers) => markers.Count > 0 ? markers[0].builtHash : 0;

        public static bool IsStale(SeamWeldTarget component, IList<SeamWeldPreviewMarker> markers) =>
            markers.Count > 0 && GetBuiltHash(markers) != ComputeHash(component);

        public static Color OnBackgroundColor => OnColor;

        /// <summary>Everything that changes the welded output. Any difference invalidates the live preview.</summary>
        public static int ComputeHash(SeamWeldTarget component)
        {
            unchecked
            {
                var hash = 17;
                if (component.renderers != null)
                {
                    foreach (var r in component.renderers)
                    {
                        hash = hash * 31 + (r != null ? r.GetInstanceID() : 0);
                        hash = hash * 31 + (r != null && r.sharedMesh != null ? r.sharedMesh.GetInstanceID() : 0);
                    }
                }
                hash = hash * 31 + component.weldDistance.GetHashCode();
                return hash == 0 ? 1 : hash;
            }
        }

        // ------------------------------------------------------------------ enable / disable

        /// <summary>
        /// Rebuilds the preview from scratch. Returns false when the current settings produce no
        /// boundary groups, in which case preview is left off.
        /// </summary>
        public static bool Enable(SeamWeldTarget component, out int boundaryGroupCount, out int candidateVertexCount)
        {
            Disable(component);

            List<SeamWeldProcessor.Result> results;
            try
            {
                EditorUtility.DisplayProgressBar("Seam Weld", SeamWeldLocalization.T("Building preview…"), 0.5f);
                results = SeamWeldProcessor.Process(component, out boundaryGroupCount, out candidateVertexCount);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (results.Count == 0) return false;

            var hash = ComputeHash(component);

            foreach (var result in results)
            {
                var source = result.renderer;
                if (source == null || source.sharedMesh == null) continue;

                result.mesh.name = source.sharedMesh.name + " (Seam Weld Preview)";
                result.mesh.hideFlags = HideFlags.DontSave;

                var copyObject = Object.Instantiate(source.gameObject, source.transform.parent);
                copyObject.name = source.gameObject.name + " (Seam Weld Preview)";
                copyObject.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
                MarkDontSaveRecursively(copyObject);

                // The duplicate must not carry its own weld target / marker, or it would be treated
                // as another previewable (or already-previewing) component.
                foreach (var stale in copyObject.GetComponentsInChildren<SeamWeldTarget>(true)) Object.DestroyImmediate(stale);
                foreach (var stale in copyObject.GetComponentsInChildren<SeamWeldPreviewMarker>(true)) Object.DestroyImmediate(stale);

                var copiedRenderer = copyObject.GetComponent<SkinnedMeshRenderer>();
                if (copiedRenderer == null)
                {
                    // Should not happen, but never leave a half-built preview behind.
                    Object.DestroyImmediate(copyObject);
                    Object.DestroyImmediate(result.mesh);
                    continue;
                }

                copiedRenderer.sharedMesh = result.mesh;
                copiedRenderer.enabled = true;

                var marker = copyObject.AddComponent<SeamWeldPreviewMarker>();
                marker.owner = component;
                marker.original = source;
                marker.generatedMesh = result.mesh;
                marker.builtHash = hash;
                marker.boundaryGroupCount = boundaryGroupCount;
                marker.candidateVertexCount = candidateVertexCount;

                // Only promise to switch the original back on if we were the one who switched it off.
                marker.reEnableOriginalOnTeardown = source.enabled;
                if (source.enabled)
                {
                    source.enabled = false;
                    if (!component.previewDisabledRenderers.Contains(source)) component.previewDisabledRenderers.Add(source);
                }
            }

            EditorUtility.SetDirty(component);
            return true;
        }

        public static void Disable(SeamWeldTarget component)
        {
            foreach (var marker in FindMarkers(component)) TearDown(marker);

            // Belt and braces: restore anything recorded as disabled whose marker has gone missing.
            if (component != null)
            {
                if (component.previewDisabledRenderers != null)
                {
                    foreach (var renderer in component.previewDisabledRenderers)
                        if (renderer != null) renderer.enabled = true;
                    component.previewDisabledRenderers.Clear();
                }
                EditorUtility.SetDirty(component);
            }
        }

        public static void DisableAll()
        {
            foreach (var marker in FindAllMarkers()) TearDown(marker);

            foreach (var component in Resources.FindObjectsOfTypeAll<SeamWeldTarget>())
            {
                if (!IsInLoadedScene(component.gameObject)) continue;
                if (component.previewDisabledRenderers == null || component.previewDisabledRenderers.Count == 0) continue;

                foreach (var renderer in component.previewDisabledRenderers)
                    if (renderer != null) renderer.enabled = true;
                component.previewDisabledRenderers.Clear();
                EditorUtility.SetDirty(component);
            }
        }

        /// <summary>
        /// Cleans up previews whose owning component is gone, and re-enables renderers that were
        /// recorded as preview-disabled but have no live preview to justify it.
        /// </summary>
        public static void SweepOrphans()
        {
            foreach (var marker in FindAllMarkers())
                if (marker.owner == null) TearDown(marker);

            foreach (var component in Resources.FindObjectsOfTypeAll<SeamWeldTarget>())
            {
                if (!IsInLoadedScene(component.gameObject)) continue;
                if (component.previewDisabledRenderers == null || component.previewDisabledRenderers.Count == 0) continue;
                if (IsPreviewing(component)) continue;

                foreach (var renderer in component.previewDisabledRenderers)
                    if (renderer != null) renderer.enabled = true;
                component.previewDisabledRenderers.Clear();
                EditorUtility.SetDirty(component);
            }
        }

        [MenuItem("Tools/Seam Weld/Turn Off All Previews")]
        private static void DisableAllMenu()
        {
            DisableAll();
            SweepOrphans();
        }

        // ------------------------------------------------------------------ internals

        private static void TearDown(SeamWeldPreviewMarker marker)
        {
            if (marker == null) return;

            if (marker.reEnableOriginalOnTeardown && marker.original != null) marker.original.enabled = true;

            var gameObject = marker.gameObject;
            var mesh = marker.generatedMesh;

            if (gameObject != null) Object.DestroyImmediate(gameObject);
            if (mesh != null) Object.DestroyImmediate(mesh);
        }

        private static List<SeamWeldPreviewMarker> FindMarkers(SeamWeldTarget component)
        {
            var result = new List<SeamWeldPreviewMarker>();
            if (component == null) return result;

            foreach (var marker in FindAllMarkers())
                if (marker.owner == component) result.Add(marker);
            return result;
        }

        private static List<SeamWeldPreviewMarker> FindAllMarkers()
        {
            var result = new List<SeamWeldPreviewMarker>();
            foreach (var marker in Resources.FindObjectsOfTypeAll<SeamWeldPreviewMarker>())
            {
                if (marker == null || marker.gameObject == null) continue;
                if (!IsInLoadedScene(marker.gameObject)) continue;
                result.Add(marker);
            }
            return result;
        }

        private static bool IsInLoadedScene(GameObject gameObject) => gameObject.scene.IsValid();

        private static void MarkDontSaveRecursively(GameObject root)
        {
            root.hideFlags |= HideFlags.DontSave;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                child.gameObject.hideFlags |= HideFlags.DontSave;
        }
    }
}
