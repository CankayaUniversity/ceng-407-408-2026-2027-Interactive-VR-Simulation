# Cockpit model (Blender generator)

## Overview
`generate_cockpit.py` is a Blender (`bpy`) script that builds a modular Airbus H145 helicopter cockpit
from code: materials (optionally textured), static cabin parts, and 22 named interactive controls under
an `Interactive_Controls` empty, then saves a `.blend` and exports an FBX for Unity. The FBX and
`.blend` in this folder (`Helicopter_Cockpit_Modular.fbx`, `Helicopter_Cockpit_Modular.blend`) are its
outputs; `Assets/_Project/Scripts/Editor/CockpitSetupUtility.cs` loads the FBX.

## Interface
- Entry point: `build_h145_cockpit()`, run when the file is executed as `__main__` inside Blender (`generate_cockpit.py:146`, `:560-561`).
- Helpers: `get_or_create_mat`, `add_box`, `add_quad_display`, `add_cylinder`, `create_compound_mesh`, `unwrap_mesh` (`generate_cockpit.py:10-145`).
- Constant: `TEXTURES_DIR` (`generate_cockpit.py:8`).
- Output object names: root empty `Helicopter_Cockpit_Root` with children `Structure_Static` and `Interactive_Controls`; interactive controls `01_Cyclic_Captain` .. `22_Cyclic_CoPilot` under `Interactive_Controls` (`generate_cockpit.py:181-190`, `:329-522`). In Unity, `CockpitSetupUtility.cs:84` renames the FBX instance to `Helicopter_Cockpit_Modular`.

## Invariants
- Control object names must match `CockpitHotspotData.objectName` in `Assets/_Project/Scripts/Interaction/CockpitInspectionManager.cs` (for example `20_Collective_CoPilot`, `21_YawPedals_CoPilot`, `22_Cyclic_CoPilot` at `generate_cockpit.py:501`, `:511`, `:522`).
- FBX export uses `axis_forward='-Z'`, `axis_up='Y'`, `bake_space_transform=True`, `embed_textures=True`, selection only (`generate_cockpit.py:544-556`).
- Textures are optional: a material falls back to its base colour when its file is missing (`generate_cockpit.py:30-33`).
- All input and output paths are hard-coded to `E:\Ders\Simulation\...`, another copy of the project, not this repository (`E:\Ders\Bitirme\interactive-vr-simulation`) (`generate_cockpit.py:8`, `:531`, `:536-537`).

## Side Effects
- WRITE: `generate_cockpit.py:150-151` | deletes every object in the open Blender scene | the current Blender session (in memory)
- WRITE: `generate_cockpit.py:532` | `bpy.ops.wm.save_as_mainfile` | `E:\Ders\Simulation\Assets\Models\Cockpit\Helicopter_Cockpit_Modular.blend`
- WRITE: `generate_cockpit.py:544` | `bpy.ops.export_scene.fbx` | `E:\Ders\Simulation\Assets\Models\Cockpit\Helicopter_Cockpit_Modular.fbx`
- WRITE: `generate_cockpit.py:557` | `shutil.copyfile` of that FBX | `E:\Ders\Simulation\Assets\_Project\Art\Models\Cockpit\Helicopter_Cockpit_Modular.fbx`
- Reads: texture PNGs from `E:\Ders\Simulation\Assets\_Project\Art\Textures\Cockpit\` (`generate_cockpit.py:8`, `:31-33`).
- Because of the hard-coded paths, running the script does not update the copies in this repository (`Assets/Models/Cockpit/` and `Assets/_Project/Art/Models/Cockpit/`). Copy the outputs by hand, or change the paths first.
- Logging: `print` to the Blender console.
- No network, process, registry or settings writes.

## Verification
- No automated test. Run in Blender (record only): `blender --background --python Assets/Models/Cockpit/generate_cockpit.py`, then check the FBX in Unity through `Simulation/Replace Placeholder With Modular Cockpit`.
