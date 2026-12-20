# Cockpit model (Blender generator)

## Overview
`generate_cockpit.py` is a Blender (`bpy`) script that builds a modular Airbus H145 helicopter cockpit
from code: materials (optionally textured), static cabin parts, and 22 named interactive controls under
an `Interactive_Controls` empty, then saves a `.blend` and exports an FBX for Unity. The FBX and
`.blend` in this folder (`Helicopter_Cockpit_Modular.fbx`, `Helicopter_Cockpit_Modular.blend`) are its
outputs; `Assets/_Project/Scripts/Editor/CockpitSetupUtility.cs` loads the FBX.

## Interface
- Entry point: `build_h145_cockpit(textures_dir, blend_path, fbx_targets)`, run via CLI `blender -b -P generate_cockpit.py -- <textures_dir> <blend_file> <fbx_file> [<fbx_copy>]` (exits 2 if 3–4 arguments after `--` are not supplied; `generate_cockpit.py:151`, `:566-571`).
- Helpers: `get_or_create_mat`, `add_box`, `add_quad_display`, `add_cylinder`, `create_compound_mesh`, `unwrap_mesh` (`generate_cockpit.py:15-150`).
- Module state: `TEXTURES_DIR` (`generate_cockpit.py:13`, set by `build_h145_cockpit`).
- Output object names: root empty `Helicopter_Cockpit_Root` with children `Structure_Static` and `Interactive_Controls`; interactive controls `01_Cyclic_Captain` .. `22_Cyclic_CoPilot` under `Interactive_Controls` (`generate_cockpit.py:188-197`, `:336-529`). In Unity, `CockpitSetupUtility.cs:84` renames the FBX instance to `Helicopter_Cockpit_Modular`.

## Invariants
- Control object names must match `CockpitHotspotData.objectName` in `Assets/_Project/Scripts/Interaction/CockpitInspectionManager.cs` (for example `20_Collective_CoPilot`, `21_YawPedals_CoPilot`, `22_Cyclic_CoPilot` at `generate_cockpit.py:508`, `:518`, `:529`).
- FBX export uses `axis_forward='-Z'`, `axis_up='Y'`, `bake_space_transform=True`, `embed_textures=True`, selection only (`generate_cockpit.py:551-561`).
- Textures are optional: a material falls back to its base colour when its file is missing (`generate_cockpit.py:35-38`).
- All input and output paths are supplied on the command line after `--` (no hard-coded paths).

## Side Effects
- WRITE: `generate_cockpit.py:157-158` | deletes every object in the open Blender scene | the current Blender session (in memory)
- WRITE: `generate_cockpit.py:538` | `bpy.ops.wm.save_as_mainfile` | `<blend_file>` (`args[1]`)
- WRITE: `generate_cockpit.py:550` | `bpy.ops.export_scene.fbx` | `<fbx_file>` (`args[2]`)
- WRITE: `generate_cockpit.py:562-563` | `shutil.copyfile` of that FBX | `<fbx_copy>` (`args[3]`, when provided)
- Reads: texture PNGs from `<textures_dir>` (`args[0]`, `generate_cockpit.py:13`, `:36-38`).
- Logging: `print` to the Blender console (and usage errors to `stderr`).
- No network, process, registry or settings writes.

## Verification
- No automated test. Run in Blender (pass the repo paths after `--`): `blender --background --python Assets/Models/Cockpit/generate_cockpit.py -- Assets/_Project/Art/Textures/Cockpit Assets/Models/Cockpit/Helicopter_Cockpit_Modular.blend Assets/Models/Cockpit/Helicopter_Cockpit_Modular.fbx Assets/_Project/Art/Models/Cockpit/Helicopter_Cockpit_Modular.fbx`, then check the FBX in Unity through `Simulation/Replace Placeholder With Modular Cockpit`.
