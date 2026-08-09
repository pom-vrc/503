using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamWeld.Runtime
{
    /// <summary>
    /// Non-destructive seam welder.
    ///
    /// During an NDMF build (entering Play mode, or uploading an avatar) the listed Skinned Mesh
    /// Renderers are scanned for vertices that sit at (almost) the same position across two
    /// different renderers - the seam where, say, a face mesh and a body mesh are meant to read as
    /// one continuous surface but don't share any vertices. Those boundary vertices get their
    /// positions snapped together and their normals/tangents blended using both meshes' triangles,
    /// so the hard shading line at the seam disappears. Vertex count, UVs, bone weights, blend
    /// shapes and materials are never touched, and each renderer keeps its own material slots - this
    /// does not merge the renderers.
    ///
    /// The original mesh assets are never modified. Processing happens on the in-memory copy of the
    /// avatar that NDMF builds, so this is safe to leave on an avatar at all times - nothing changes
    /// until you actually enter Play mode or upload.
    /// </summary>
    [AddComponentMenu("Seam Weld/Seam Weld Target")]
    [DisallowMultipleComponent]
    public class SeamWeldTarget : MonoBehaviour
#if VRC_SDK_VRCSDK3 && !UDON
        , VRC.SDKBase.IEditorOnly
#endif
    {
        [Tooltip("Two or more Skinned Mesh Renderers whose shared boundary should be blended into one continuous surface (e.g. a face mesh and a body mesh). Assumes the avatar is in its rest/bind pose.")]
        [SerializeField] public SkinnedMeshRenderer[] renderers = Array.Empty<SkinnedMeshRenderer>();

        [Tooltip("How close two vertices from different renderers must be (in meters) to be treated as the same seam point. Too small and a genuine gap won't be found; too large risks matching unrelated nearby geometry. Independently authored meshes rarely align tighter than a few millimeters, so the default is more generous than you might expect.")]
        [SerializeField] public float weldDistance = 0.005f;

        /// <summary>
        /// Renderers that preview mode disabled. Preview objects themselves are never written to the
        /// scene, so if the editor is interrupted hard enough that they vanish without a teardown
        /// (a crash, a forced reload) this list is what lets the originals be switched back on. Not
        /// shown in the inspector; managed entirely by the preview manager.
        /// </summary>
        [HideInInspector] [SerializeField]
        public List<Renderer> previewDisabledRenderers = new List<Renderer>();

        public void SanitizeInEditor()
        {
            if (renderers == null) renderers = Array.Empty<SkinnedMeshRenderer>();
            if (weldDistance <= 0f) weldDistance = 0.005f;
            if (previewDisabledRenderers == null) previewDisabledRenderers = new List<Renderer>();
        }
    }

    /// <summary>
    /// Attached to a temporary preview duplicate. Everything needed to undo a preview lives here
    /// rather than in editor-side state, so a preview can always be found and torn down by scanning
    /// the scene - no matter what happened to the editor in between. Mirrors
    /// dev.shapekeydecimator's ShapeKeyDecimatorPreviewMarker pattern.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public class SeamWeldPreviewMarker : MonoBehaviour
#if VRC_SDK_VRCSDK3 && !UDON
        , VRC.SDKBase.IEditorOnly
#endif
    {
        public SeamWeldTarget owner;
        public SkinnedMeshRenderer original;
        public bool reEnableOriginalOnTeardown;
        public Mesh generatedMesh;

        /// <summary>Settings hash the preview was built from, used to detect staleness.</summary>
        public int builtHash;

        /// <summary>
        /// The whole weld pass's totals, duplicated onto every marker it produced purely so the
        /// inspector can show them without re-running the algorithm just to display a number.
        /// </summary>
        public int boundaryGroupCount;
        public int candidateVertexCount;
    }
}
