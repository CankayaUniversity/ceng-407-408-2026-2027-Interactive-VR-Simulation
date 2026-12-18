# scripts

## Overview
Developer utilities for the web editor's assets. They are not part of the browser bundle.

## Interface
- `inspect-glb.mjs`: `node scripts/inspect-glb.mjs [path]`. The default path is `public/environments/cockpit/boeing_737-800_cockpit.glb` (`inspect-glb.mjs:5`). Prints JSON to stdout: `path, bytes, mib, sha256, asset, meshes, nodes, materials, textures, images, extensions, uniqueMeshTriangles, sceneTriangles, bounds{min,max}` (`inspect-glb.mjs:35-43`).

## Invariants
- The input must be binary glTF 2.0 (magic `0x46546c67`, version 2), otherwise it throws `GLB 2.0 bekleniyor` (`inspect-glb.mjs:7`). Git LFS pointer files fail here.
- World bounds use node TRS or matrix transforms from the default scene; only triangle-list primitives (mode 4 or undefined) are counted (`inspect-glb.mjs:12-15`, `:16-34`).
- Imports `@babylonjs/core` math from `web-editor/node_modules`, so run it after `npm ci` (`inspect-glb.mjs:3`).

## Side Effects
- Reads the GLB file only (`inspect-glb.mjs:6`). No file writes; output goes to stdout.

## Verification
- Run (from `web-editor/`): `node scripts/inspect-glb.mjs` (requires the real GLB in `public/environments/`).
