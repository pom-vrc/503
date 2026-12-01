ai

# pom-vrc's VRChat Avatar Tools

A small VPM repository with six avatar optimization tools:

- **[Shape Key Decimator](dev.shapekeydecimator/)** (`dev.shapekeydecimator`) - reduces polygon
  count in the regions each blend shape moves, plus an optional whole-mesh pass.
- **[Material Atlaser](dev.materialatlaser/)** (`dev.materialatlaser`) - packs SkinnedMeshRenderer
  materials' main textures into shared atlases (up to 8K) and merges meshes/material slots down
  to as few as one.
- **[Bone Merger](dev.bonemerger/)** (`dev.bonemerger`) - right-click one or more bones in the
  Hierarchy to merge them into their parent, redistributing skin weights and recomputing bindposes
  so affected meshes deform identically.
- **[Zero Scale Bone Cutter](dev.zeroscalecutter/)** (`dev.zeroscalecutter`) - removes the portion
  of a skinned mesh driven by zero-scale bones, a common trick for permanently hiding geometry.
- **[Seam Weld](dev.seamweld/)** (`dev.seamweld`) - removes the shading seam between two or more
  Skinned Mesh Renderers you assign (e.g. a face mesh and a body mesh) by blending their normals
  and tangents at the shared boundary, without merging the renderers or touching UVs/materials.
- **[Skinned Mesh Atlaser 2](dev.skinnedmeshatlaser2/)** (`dev.skinnedmeshatlaser2`) - a
  material atlaser where you choose what combines into what: define target materials (shader and
  settings templates), assign each material to a target (or press Guess Groups to sort
  opaque/cutout/transparent/fur automatically and adjust), and every texture slot the target
  shares - main, normal, masks, emission, shadow textures - is packed into its own atlas.

Shape Key Decimator, Material Atlaser, Skinned Mesh Atlaser 2, Zero Scale Bone Cutter and Seam Weld are all NDMF-based and
non-destructive: nothing is written to your project until you enter Play mode or upload, and the
original mesh/material/texture assets are never modified. Bone Merger is the exception - it's a
destructive command that runs immediately when invoked (Undo/Ctrl+Z reverts it), since merging
bones only makes sense as a one-time, permanent decision rather than something to redo on every
build.

All six tools have English/Japanese UI (Shape Key Decimator, Material Atlaser, Skinned Mesh Atlaser 2,
Zero Scale Bone Cutter and Seam Weld have a language toggle at the top of their Inspector; Bone Merger's is under
Tools > Bone Merger > Language, since it has no persistent Inspector).

## Installing

**One-click (VCC / ALCOM):**

[![Add to VCC](https://img.shields.io/badge/-Add%20to%20VCC-blue?style=for-the-badge)](https://pom-vrc.github.io/503/)

**Manually, via VRChat Creator Companion / ALCOM:** add this repository listing URL under
Settings -> Packages -> Add Repository:

```
https://raw.githubusercontent.com/pom-vrc/503/master/index.json
```

Then add any of "Shape Key Decimator", "Material Atlaser", "Bone Merger", "Zero Scale Bone
Cutter", "Seam Weld" or "Skinned Mesh Atlaser 2" to your avatar project from the Packages tab, same as any other VCC package.

**Via Unity Package Manager directly (no VCC):** Window -> Package Manager -> "+" -> Add package
from git URL:

```
https://github.com/pom-vrc/503.git?path=/dev.shapekeydecimator
https://github.com/pom-vrc/503.git?path=/dev.materialatlaser
https://github.com/pom-vrc/503.git?path=/dev.bonemerger
https://github.com/pom-vrc/503.git?path=/dev.zeroscalecutter
https://github.com/pom-vrc/503.git?path=/dev.seamweld
https://github.com/pom-vrc/503.git?path=/dev.skinnedmeshatlaser2
```

**One-click installer:** double-click `dev.shapekeydecimator.unitypackage`,
`dev.materialatlaser.unitypackage`, `dev.bonemerger.unitypackage`,
`dev.zeroscalecutter.unitypackage`, `dev.seamweld.unitypackage` or
`dev.skinnedmeshatlaser2.unitypackage` (attached to each package's first
GitHub Release) to install without VCC - these are tiny installer stubs (using anatawa12's VPM
Package Auto Installer) that add the repository above and install the package automatically.

## License

MIT - see [LICENSE](LICENSE).
