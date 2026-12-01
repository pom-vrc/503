using System.Collections.Generic;
using System.Linq;
using SkinnedAtlaser2.Runtime;
using UnityEditor;
using UnityEngine;

namespace SkinnedAtlaser2.Editors
{
    /// <summary>
    /// Inspector for SkinnedMeshAtlaser2: the target-material groups, a per-material "which group"
    /// dropdown, the Guess Groups button, merge options, the renderer include list and a bake
    /// button. The live NDMF build path (Play mode / upload) is unaffected by the bake button.
    /// </summary>
    [CustomEditor(typeof(SkinnedMeshAtlaser2))]
    public class SkinnedMeshAtlaser2Editor : Editor
    {
        private const string ToolName = "Skinned Mesh Atlaser 2";
        private const string OutputFolder = "Assets/SkinnedAtlaser2 Output";

        private static string T(string english) => SkinnedAtlaser2Localization.T(english);
        private static string T(string english, params object[] args) => SkinnedAtlaser2Localization.T(english, args);

        public override void OnInspectorGUI()
        {
            var my = (SkinnedMeshAtlaser2)target;
            my.SanitizeInEditor();

            SkinnedAtlaser2Localization.DrawLanguageBar();

            DrawScanFields();

            // Scanned once per repaint and shared by everything below.
            var scanned = AtlasProcessor.CollectMaterials(my);

            EditorGUILayout.Space();
            DrawGroups(my, scanned);

            EditorGUILayout.Space();
            DrawMaterials(my, scanned);

            EditorGUILayout.Space();
            DrawMergeFields(my);

            EditorGUILayout.Space();
            DrawSkinnedMeshList(my);

            EditorGUILayout.Space();
            DrawBakeSection(my, scanned);
        }

        // ------------------------------------------------------------------ scan

        private void DrawScanFields()
        {
            serializedObject.Update();
            EditorGUILayout.LabelField(T("Scan"), EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty(nameof(SkinnedMeshAtlaser2.ignoreRegularMeshes)),
                new GUIContent(T("Ignore Regular Meshes"),
                    T("When enabled, plain (non-skinned) MeshRenderers under this GameObject are left untouched. Disable to include their materials too.")));
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty(nameof(SkinnedMeshAtlaser2.defaultAtlasSize)),
                new GUIContent(T("Default Atlas Size"),
                    T("The largest atlas size 'Guess Groups' will pick, and the size newly added groups start with.")));
            serializedObject.ApplyModifiedProperties();
        }

        // ------------------------------------------------------------------ groups

        private void DrawGroups(SkinnedMeshAtlaser2 my, List<Material> scanned)
        {
            EditorGUILayout.LabelField(T("Target Materials"), EditorStyles.boldLabel);
            GUILayout.Label(
                T("Each target material is a template. Every material assigned to it is combined into one new material that keeps the target's shader and settings; the members' textures are packed into the target's matching texture slots (main texture, normal map, masks, emission...). Settings and on/off toggles always come from the target."),
                EditorStyles.wordWrappedMiniLabel);

            if (my.groups.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    T("No groups yet. Press Guess Groups to get a starting point, or add a target material and assign materials to it below."),
                    MessageType.Info);
            }

            var removeId = 0;
            foreach (var group in my.groups.ToList())
            {
                if (group == null) continue;
                if (DrawGroup(my, group, scanned)) removeId = group.id;
            }

            if (removeId != 0)
            {
                Undo.RecordObject(my, "Remove Atlas Group");
                my.RemoveGroup(removeId);
                EditorUtility.SetDirty(my);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(T("Add Target Material")))
                {
                    Undo.RecordObject(my, "Add Atlas Group");
                    my.AddGroup($"Group {my.groups.Count + 1}", null);
                    EditorUtility.SetDirty(my);
                }

                var guessContent = new GUIContent(T("Guess Groups"),
                    T("Sorts the materials by blend mode (opaque / cutout / transparent / fur), culling and outline setup, and picks a target material for each group. You can change everything afterwards."));
                if (GUILayout.Button(guessContent)) GuessGroups(my);

                using (new EditorGUI.DisabledScope(my.groups.Count == 0 && my.assignments.Count == 0))
                {
                    if (GUILayout.Button(new GUIContent(T("Clear All"), T("Removes every group and assignment."))))
                    {
                        Undo.RecordObject(my, "Clear Atlas Groups");
                        my.groups.Clear();
                        my.assignments.Clear();
                        EditorUtility.SetDirty(my);
                    }
                }
            }

            EditorGUI.BeginChangeCheck();
            var separate = EditorGUILayout.ToggleLeft(
                new GUIContent(T("Keep different shaders in separate groups"),
                    T("When off, materials with different shaders can share a group (the target's shader is used). When on, each shader gets its own groups.")),
                my.keepShadersSeparateWhenGuessing);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(my, "Change Guess Option");
                my.keepShadersSeparateWhenGuessing = separate;
                EditorUtility.SetDirty(my);
            }
        }

        /// <summary>Draws one group box. Returns true when the user asked to remove it.</summary>
        private static bool DrawGroup(SkinnedMeshAtlaser2 my, AtlasGroup group, List<Material> scanned)
        {
            var remove = false;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var name = EditorGUILayout.TextField(group.name);
                    var size = (AtlasResolution)EditorGUILayout.EnumPopup(
                        new GUIContent("", T("Maximum size of this group's atlas textures.")),
                        group.atlasSize, GUILayout.Width(70f));
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(my, "Edit Atlas Group");
                        group.name = name;
                        group.atlasSize = size;
                        EditorUtility.SetDirty(my);
                    }

                    if (GUILayout.Button(new GUIContent("×", T("Remove this group")), EditorStyles.miniButton, GUILayout.Width(22f)))
                    {
                        remove = true;
                    }
                }

                EditorGUI.BeginChangeCheck();
                var targetMaterial = (Material)EditorGUILayout.ObjectField(
                    new GUIContent(T("Target Material"), T("The material whose shader and settings the combined material copies.")),
                    group.targetMaterial, typeof(Material), false);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(my, "Change Target Material");
                    group.targetMaterial = targetMaterial;
                    EditorUtility.SetDirty(my);
                }

                if (group.targetMaterial == null)
                {
                    EditorGUILayout.HelpBox(
                        T("Pick a target material - this group does nothing until one is set."), MessageType.Warning);
                    return remove;
                }

                var members = AtlasProcessor.GetGroupMembers(my, group, scanned, out _);
                if (members.Count == 0)
                {
                    EditorGUILayout.LabelField(T("Nothing assigned to this group yet."), EditorStyles.miniLabel);
                }
                else if (!AtlasProcessor.IsActive(group, members))
                {
                    EditorGUILayout.LabelField(T("Only the target itself is assigned - nothing to combine."), EditorStyles.miniLabel);
                }
                else
                {
                    EditorGUILayout.LabelField(T("{0} material(s) → 1 material", members.Count), EditorStyles.miniLabel);
                    var slots = AtlasProcessor.GetAtlasedSlotNames(group, members);
                    GUILayout.Label(T("Atlased texture slots: {0}", string.Join(", ", slots)), EditorStyles.wordWrappedMiniLabel);
                }
            }
            return remove;
        }

        private void GuessGroups(SkinnedMeshAtlaser2 my)
        {
            if ((my.groups.Count > 0 || my.assignments.Count > 0) &&
                !EditorUtility.DisplayDialog(ToolName,
                    T("Replace the current groups and assignments with a new guess?"), T("Replace"), T("Cancel")))
            {
                return;
            }

            Undo.RecordObject(my, "Guess Atlas Groups");
            var result = AtlasGuesser.Guess(my);
            EditorUtility.SetDirty(my);

            EditorUtility.DisplayDialog(ToolName,
                T("Guessed {0} group(s) covering {1} material(s). {2} material(s) left uncombined.",
                    result.Groups, result.Assigned, result.Uncombined),
                T("OK"));
        }

        // ------------------------------------------------------------------ materials

        private static void DrawMaterials(SkinnedMeshAtlaser2 my, List<Material> scanned)
        {
            EditorGUILayout.LabelField(T("Materials ({0})", scanned.Count), EditorStyles.boldLabel);

            if (scanned.Count == 0)
            {
                EditorGUILayout.HelpBox(T("No materials were found on the included renderers."), MessageType.Info);
                return;
            }

            // Popup entries: "Don't combine" first, then one per group. Index 0 <-> group id 0.
            var options = new List<string> { T("Don't combine") };
            var optionIds = new List<int> { 0 };
            for (var i = 0; i < my.groups.Count; i++)
            {
                var group = my.groups[i];
                if (group == null) continue;
                var targetName = group.targetMaterial != null ? group.targetMaterial.name : "-";
                options.Add($"{i + 1}: {group.name} ({targetName})");
                optionIds.Add(group.id);
            }
            var optionArray = options.ToArray();

            var users = AtlasProcessor.CollectMaterialUsers(my);

            foreach (var material in scanned)
            {
                var tiled = !AtlasTextureUtil.HasIdentityTiling(material);
                var traits = MaterialClassifier.Classify(material);
                var usedBy = users.TryGetValue(material, out var names) ? string.Join(", ", names) : "";

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(true))
                    {
                        EditorGUILayout.ObjectField(material, typeof(Material), false, GUILayout.MinWidth(90f));
                    }

                    var shaderName = material.shader != null ? material.shader.name : "-";
                    var shaderLabel = shaderName.Substring(shaderName.LastIndexOf('/') + 1);
                    GUILayout.Label(
                        new GUIContent($"{shaderLabel} · {traits.Describe()}",
                            $"{shaderName}\n{T("Used by: {0}", usedBy)}"),
                        EditorStyles.miniLabel, GUILayout.MinWidth(60f), GUILayout.MaxWidth(190f));

                    if (tiled)
                    {
                        GUILayout.Label(
                            new GUIContent("⚠",
                                T("This material's main texture has tiling/offset set, so it can't be atlased safely. It stays as its own material.")),
                            GUILayout.Width(18f));
                    }

                    using (new EditorGUI.DisabledScope(tiled))
                    {
                        var currentId = my.GetGroupId(material);
                        var currentIndex = Mathf.Max(0, optionIds.IndexOf(currentId));

                        EditorGUI.BeginChangeCheck();
                        var newIndex = EditorGUILayout.Popup(currentIndex, optionArray, GUILayout.Width(190f));
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(my, "Assign Material To Group");
                            my.SetGroupId(material, optionIds[newIndex]);
                            EditorUtility.SetDirty(my);
                        }
                    }
                }
            }

            var summary = AtlasProcessor.Summarize(my, scanned);
            EditorGUILayout.HelpBox(
                T("Result: {0} material(s) → {1} output material(s). {2} material(s) stay as they are.",
                    summary.CombinedMaterials, summary.OutputMaterials, summary.UntouchedMaterials),
                MessageType.None);
        }

        // ------------------------------------------------------------------ merge

        private void DrawMergeFields(SkinnedMeshAtlaser2 my)
        {
            serializedObject.Update();
            EditorGUILayout.LabelField(T("Merge"), EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty(nameof(SkinnedMeshAtlaser2.mergeSkinnedMeshesAndMaterialSlots)),
                new GUIContent(T("Merge Skinned Meshes And Material Slots"),
                    T("After atlasing, combine every affected SkinnedMeshRenderer into one SkinnedMeshRenderer sharing a merged mesh. Renderers that rely on being toggled independently (e.g. via animated active-state) should not be merged.")));
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty(nameof(SkinnedMeshAtlaser2.mergedMeshName)),
                new GUIContent(T("Merged Mesh Name"),
                    T("Name of the merged mesh. If it matches one of the included skinned meshes by name, that renderer survives the merge as-is (keeping references such as the Avatar Descriptor's eyelids/viseme mesh intact). Otherwise it's just the new name (and the surviving renderer's GameObject is renamed too). Leave blank for the first included skinned mesh's name plus \" (Merged)\".")));
            serializedObject.ApplyModifiedProperties();

            if (my.mergeSkinnedMeshesAndMaterialSlots) DrawMergeTargetPreview(my);
        }

        private static void DrawMergeTargetPreview(SkinnedMeshAtlaser2 my)
        {
            var included = AtlasProcessor.GetIncludedSkinnedRenderers(my);
            var trimmedName = my.mergedMeshName?.Trim();

            if (string.IsNullOrEmpty(trimmedName))
            {
                EditorGUILayout.HelpBox(
                    T("Merged mesh will be named \"{0}\".", AtlasProcessor.ComputeDefaultMergedMeshName(my)),
                    MessageType.None);
                return;
            }

            var mergeTarget = AtlasProcessor.FindNamedMergeTarget(my, included);
            if (mergeTarget != null)
            {
                EditorGUILayout.HelpBox(
                    T("Merging into \"{0}\" - it survives as-is, so anything referencing it directly (like the Avatar Descriptor's eyelids/viseme mesh) keeps working.", mergeTarget.name),
                    MessageType.None);
            }
            else
            {
                var fallback = included.Length > 0 ? included[0].name : my.gameObject.name;
                EditorGUILayout.HelpBox(
                    T("No included skinned mesh named \"{0}\" - will merge into \"{1}\" instead and name the result \"{0}\".", trimmedName, fallback),
                    MessageType.Info);
            }
        }

        // ------------------------------------------------------------------ renderer list

        private static void DrawSkinnedMeshList(SkinnedMeshAtlaser2 my)
        {
            var scanned = AtlasProcessor.ScanSkinnedRenderers(my);
            var includedCount = scanned.Count(r => !my.excludedRenderers.Contains(r));

            EditorGUILayout.LabelField(T("Skinned Meshes ({0}/{1} included)", includedCount, scanned.Length), EditorStyles.boldLabel);

            if (scanned.Length == 0)
            {
                EditorGUILayout.HelpBox(
                    T("No SkinnedMeshRenderers with a mesh assigned were found under this GameObject."), MessageType.Info);
                return;
            }

            foreach (var renderer in scanned)
            {
                var excluded = my.excludedRenderers.Contains(renderer);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var included = EditorGUILayout.ToggleLeft(GUIContent.none, !excluded, GUILayout.Width(20f));
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(my, included ? "Include Skinned Mesh" : "Exclude Skinned Mesh");
                        if (included) my.excludedRenderers.Remove(renderer);
                        else if (!excluded) my.excludedRenderers.Add(renderer);
                        EditorUtility.SetDirty(my);
                    }

                    using (new EditorGUI.DisabledScope(true))
                    {
                        EditorGUILayout.ObjectField(renderer, typeof(SkinnedMeshRenderer), true);
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(T("Include All")))
                {
                    Undo.RecordObject(my, "Include All Skinned Meshes");
                    my.excludedRenderers.Clear();
                    EditorUtility.SetDirty(my);
                }
                if (GUILayout.Button(T("Exclude All")))
                {
                    Undo.RecordObject(my, "Exclude All Skinned Meshes");
                    my.excludedRenderers = scanned.ToList();
                    EditorUtility.SetDirty(my);
                }
            }
        }

        // ------------------------------------------------------------------ bake

        private static void DrawBakeSection(SkinnedMeshAtlaser2 my, List<Material> scanned)
        {
            GUILayout.Label(
                T("Atlasing normally happens during the build (Play mode or avatar upload) and never touches your original assets. This button does the same work right now instead, on a duplicate, and saves the result as real project assets you can inspect."),
                EditorStyles.wordWrappedMiniLabel);

            var hasWork = AtlasProcessor.Summarize(my, scanned).OutputMaterials > 0;
            using (new EditorGUI.DisabledScope(!hasWork))
            {
                if (GUILayout.Button(T("Create Optimized Copy In Hierarchy"), GUILayout.Height(26f)))
                {
                    CreateOptimizedCopy(my);
                }
            }

            if (!hasWork)
            {
                EditorGUILayout.HelpBox(
                    T("Nothing to combine yet - set up at least one group with assigned materials above."),
                    MessageType.Info);
            }
        }

        private static void CreateOptimizedCopy(SkinnedMeshAtlaser2 my)
        {
            var sourceGameObject = my.gameObject;
            var sourceTransform = my.transform;

            GameObject copy = null;
            try
            {
                EditorUtility.DisplayProgressBar(ToolName, T("Atlasing and merging…"), 0.5f);

                copy = Instantiate(sourceGameObject, sourceTransform.parent);
                copy.name = sourceGameObject.name + " (Atlased)";
                copy.transform.SetSiblingIndex(sourceTransform.GetSiblingIndex() + 1);

                var copiedComponent = copy.GetComponent<SkinnedMeshAtlaser2>();
                AtlasProcessor.Process(copiedComponent);
                DestroyImmediate(copiedComponent);

                SaveGeneratedAssets(copy);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Undo.RegisterCreatedObjectUndo(copy, "Create Optimized Copy");
            Selection.activeGameObject = copy;

            var renderers = copy.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var meshCount = renderers.Select(r => r.sharedMesh).Where(m => m != null).Distinct().Count();
            var materialCount = renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().Count();

            EditorUtility.DisplayDialog(ToolName,
                T("Created '{0}' with {1} mesh(es) and {2} material slot(s) total.\n\nMeshes and materials saved to {3}.",
                    copy.name, meshCount, materialCount, OutputFolder),
                T("OK"));
        }

        /// <summary>
        /// Atlas textures are already real assets by this point. What is still purely in memory is
        /// the remapped/merged meshes and the output materials, so those are saved here; anything
        /// already backed by an asset (an untouched original) is left alone.
        /// </summary>
        private static void SaveGeneratedAssets(GameObject copy)
        {
            if (!AssetDatabase.IsValidFolder(OutputFolder))
            {
                AssetDatabase.CreateFolder("Assets", "SkinnedAtlaser2 Output");
            }

            var savedMeshes = new HashSet<Mesh>();
            var savedMaterials = new HashSet<Material>();

            foreach (var renderer in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh != null)
                {
                    SaveIfGenerated(renderer.sharedMesh, ".asset", savedMeshes);
                }

                foreach (var material in renderer.sharedMaterials)
                {
                    if (material != null) SaveIfGenerated(material, ".mat", savedMaterials);
                }
            }

            AssetDatabase.SaveAssets();
        }

        private static void SaveIfGenerated<TAsset>(TAsset asset, string extension, HashSet<TAsset> seen)
            where TAsset : Object
        {
            if (!seen.Add(asset)) return;
            if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(asset))) return; // already a real asset

            var path = AssetDatabase.GenerateUniqueAssetPath(
                $"{OutputFolder}/{AtlasTextureUtil.SanitizeFileName(asset.name)}{extension}");
            AssetDatabase.CreateAsset(asset, path);
        }
    }
}
