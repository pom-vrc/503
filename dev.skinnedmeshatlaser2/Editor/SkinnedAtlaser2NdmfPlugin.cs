// Requires NDMF (nadena.dev.ndmf). If your project does not have NDMF installed, delete this
// one file: the runtime component, processor and inspector compile fine without it.

using System.Linq;
using nadena.dev.ndmf;
using SkinnedAtlaser2.Editors;
using SkinnedAtlaser2.Runtime;
using UnityEngine;

[assembly: ExportsPlugin(typeof(SkinnedAtlaser2NdmfPlugin))]

namespace SkinnedAtlaser2.Editors
{
    public class SkinnedAtlaser2NdmfPlugin : Plugin<SkinnedAtlaser2NdmfPlugin>
    {
        public override string QualifiedName => "dev.skinnedmeshatlaser2.SkinnedMeshAtlaser2";
        public override string DisplayName => "Skinned Mesh Atlaser 2";

        protected override void Configure()
        {
            InPhase(BuildPhase.Transforming)
                // After polygon-reducing / vertex-editing tools so the final geometry gets atlased
                // (and renderers they reference still exist), before mesh/material mergers so those
                // see already-atlased, trivially mergeable materials. Every call is a no-op if that
                // plugin isn't installed.
                .AfterPlugin("dev.hai-vr.prefabulous.universal.DeletePolygons")
                .AfterPlugin("dev.shapekeydecimator.DecimatePolygonsByShapeKey")
                .AfterPlugin("dev.seamweld.SeamWeldTarget")
                .BeforePlugin("com.anatawa12.avatar-optimizer")
                .Run("Skinned Mesh Atlaser 2", Atlas);
        }

        private void Atlas(BuildContext context)
        {
            var components = context.AvatarRootTransform
                .GetComponentsInChildren<SkinnedMeshAtlaser2>(true)
                .ToList();
            if (components.Count == 0) return;

            foreach (var component in components)
            {
                if (component == null) continue;
                AtlasProcessor.Process(component);
            }

            foreach (var component in components)
            {
                if (component != null) Object.DestroyImmediate(component);
            }
        }
    }
}
