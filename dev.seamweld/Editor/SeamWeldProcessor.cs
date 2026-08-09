using System.Collections.Generic;
using SeamWeld.Runtime;
using UnityEngine;

namespace SeamWeld.Editors
{
    /// <summary>
    /// Bridges a <see cref="SeamWeldTarget"/> component to the pure <see cref="SeamWeldCore"/>
    /// algorithm. Used identically by the NDMF build pass, the preview manager, and the editor's
    /// bake button - none of those duplicate the weld logic itself, only what happens to the result.
    /// </summary>
    public static class SeamWeldProcessor
    {
        public class Result
        {
            public SkinnedMeshRenderer renderer;
            public Mesh mesh;
        }

        /// <summary>
        /// Runs the weld for one component's current renderers/weld distance and returns a fresh
        /// mesh per affected renderer. Nothing here touches a renderer or an asset - the caller
        /// decides what to do with the result.
        /// </summary>
        public static List<Result> Process(SeamWeldTarget component, out int boundaryGroupCount, out int candidateVertexCount)
        {
            boundaryGroupCount = 0;
            candidateVertexCount = 0;
            var results = new List<Result>();
            if (component == null || component.renderers == null) return results;

            var plan = SeamWeldCore.ComputeWeld(component.renderers, component.weldDistance);
            boundaryGroupCount = plan.boundaryGroups.Count;
            candidateVertexCount = plan.candidateVertexCount;
            if (plan.boundaryGroups.Count == 0) return results;

            foreach (var kv in SeamWeldCore.BuildWeldedMeshes(plan))
            {
                results.Add(new Result { renderer = kv.Key, mesh = kv.Value });
            }
            return results;
        }

        /// <summary>How many of the assigned renderers are non-null and carry a mesh - the minimum for there to be any work at all.</summary>
        public static int CountValidRenderers(SeamWeldTarget component)
        {
            if (component == null || component.renderers == null) return 0;
            var count = 0;
            foreach (var r in component.renderers)
            {
                if (r != null && r.sharedMesh != null) count++;
            }
            return count;
        }
    }
}
