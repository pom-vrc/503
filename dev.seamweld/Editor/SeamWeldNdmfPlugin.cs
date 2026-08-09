// Requires NDMF (nadena.dev.ndmf). If your project does not have NDMF installed, delete this one
// file: everything else, including the "Create Welded Copy" button, compiles without it.

using System.Linq;
using nadena.dev.ndmf;
using SeamWeld.Editors;
using SeamWeld.Runtime;
using UnityEngine;

[assembly: ExportsPlugin(typeof(SeamWeldNdmfPlugin))]

namespace SeamWeld.Editors
{
    public class SeamWeldNdmfPlugin : Plugin<SeamWeldNdmfPlugin>
    {
        public override string QualifiedName => "dev.seamweld.SeamWeldTarget";
        public override string DisplayName => "Seam Weld - Weld Seam Target";

        protected override void Configure()
        {
            InPhase(BuildPhase.Transforming)
                // Run after polygon-reducing / atlasing tools so the weld sees the final geometry
                // and UVs, and before mesh/material mergers so they don't have to deal with a
                // half-welded boundary. Every AfterPlugin/BeforePlugin call is a no-op if that
                // plugin isn't installed.
                .AfterPlugin("dev.hai-vr.prefabulous.universal.DeletePolygons")
                .AfterPlugin("dev.shapekeydecimator.DecimatePolygonsByShapeKey")
                .AfterPlugin("dev.materialatlaser.AtlasSkinnedMeshMaterials")
                .BeforePlugin("com.anatawa12.avatar-optimizer")
                .Run("Weld Seam Target", WeldSeams);
        }

        private void WeldSeams(BuildContext context)
        {
            var components = context.AvatarRootTransform
                .GetComponentsInChildren<SeamWeldTarget>(true)
                .ToList();
            if (components.Count == 0) return;

            foreach (var component in components)
            {
                if (component == null) continue;

                var results = SeamWeldProcessor.Process(component, out _, out _);
                foreach (var result in results)
                {
                    if (result.renderer == null || result.renderer.sharedMesh == null) continue;
                    result.mesh.name = result.renderer.sharedMesh.name + " (Seam Welded)";
                    result.renderer.sharedMesh = result.mesh;
                }
            }

            foreach (var component in components)
            {
                if (component != null) Object.DestroyImmediate(component);
            }
        }
    }
}
