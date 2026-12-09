# AI Scene Generation for Workplace Studio

**From a photo or a sentence to an explorable, hotspot-annotated training scene**

CENG 407/408 · Interactive VR Simulation · AI scene-generation work package
Author: Mehmet Yiğit İnci · Last update: 8 December 2026 · Branch: `feature/ai-scene-generation-report`

---

## 1. Summary

Workplace Studio (our Unity desktop training app) needs 3D training environments with clickable equipment
hotspots. Building each room by hand takes days. This work package automates the first draft.

We went through three generations of the generator:

| Generation | Approach | Result | Verdict |
|---|---|---|---|
| **v1** (Nov 23) | Photo → monocular depth → 2.5D textured mesh (fully local) | Fast (20–115 s), but stretched geometry, holes, no back sides | Looks broken in Studio when you walk around |
| **v2** (Nov 24) | Photo/text → AI understanding → **parametric low-poly** models (fully local) | Clean, walkable, 5–28 hotspots per scene in ~15–30 s | Works end-to-end, but the supervisor found the look too simple |
| **v3** (Dec 7) | **Claude + Blender**, layered 7-step modelling → baked **medium-poly** GLB | Detailed, realistic rooms (bedroom: 361 objects, 63.8k triangles, 13 hotspots) | **Chosen direction** |

**Decision:** keep v2 as the fast local draft generator, and build the production look with v3: Claude models
reusable medium-poly objects and rooms *once* with Blender, we bake them into a library of GLBs, and an
instructor's request is assembled from that library into a Studio project. Running everything locally is no longer a
hard requirement.

The headline result is the bedroom/study scene. It was modelled object by object from a single phone photo
and opens in Workplace Studio with 11 camera zones and 13 hotspots:

![Bedroom: input photo vs. generated scene with hotspots](img/09_bedroom.jpg)

---

## 2. Context: what Studio expects

Workplace Studio loads a *training project*. Every generator in this report writes exactly this format, so Studio
needs no code changes:

- `project.json` (`formatVersion: 1`) contains:
  - a title and an `environmentId`
  - an `overview` camera (`position`, `target`, `fovDegrees`)
  - `editor.zones`: one camera pose per area
  - `editor.hotspots`: title, Turkish training text, 3D position and zone id
- `assets/<sha256>.glb` is a single self-contained glTF 2.0 binary. Studio verifies the file hash.
- Studio reads projects from `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\Projects\<id>\` at start-up and lists
  them under **Saved projects**.
- `ai-scene-generator/tools/check_project.py` is a Python copy of Studio's own validation rules
  (`GlbFiles.cs`, `TrainingValidation.cs`). A project that Studio would reject is never exported.

Coordinates: positions in `project.json` use the glTF frame (x right, y up, z towards the viewer). Blender scenes are
z-up, so `studio = (x, z, -y)`.

---

## 3. What we did, from the beginning

### 3.1 v1: Local photo → 2.5D depth mesh

The first pipeline ran completely offline on one laptop (RTX 3060 Laptop, 6 GB VRAM):

| Step | Model / tool | Notes |
|---|---|---|
| Depth | **Depth Anything V2 – Metric Indoor (Base)** via `transformers` | Per-pixel distance in metres. Gives room size, floor plane and object positions |
| 360° input | 18 perspective views → scale alignment → spherical merge | Camera height assumed to be 1.5 m |
| Mesh | Depth grid, edge-discontinuity filter, RANSAC floor alignment | Floor at y = 0, Y up |
| Hotspots | **Qwen2.5-VL 3B** through Ollama (`127.0.0.1:11434`) → 2D boxes → 3D position from depth | Writes the Turkish training descriptions |
| Export | Our own GLB writer: embedded JPEG, `KHR_materials_unlit`, no external URIs | Passes Studio's rules |
| UI | Gradio, local only (`http://127.0.0.1:7861`) | One-click `Baslat_Fotograftan_3D.cmd` |

The depth model and Qwen do not fit in 6 GB together. They are loaded one after the other and unloaded when done.

![v1 operating room: photo vs. 2.5D mesh](img/01_or_25d.jpg)
![v1 360° room: panorama vs. stitched depth shell](img/02_room360.jpg)

**Problem.** From the original camera position the result looks like the photo. As soon as you walk around in
Studio, the single-view geometry falls apart: surfaces stretch, holes appear, and objects have no back side.

| 2.5D living room in Studio | 2.5D 360° room in Studio |
|---|---|
| ![](img/h1_studio_25d_artifacts_a.jpg) | ![](img/h2_studio_25d_artifacts_b.jpg) |

We wanted scenes to look like the team's hand-built nursing room, with clean, solid, walkable objects:

![Target look: hand-made nursing room in Studio](img/h3_target_look_nursing_room.jpg)

### 3.2 v2: Parametric low-poly (local AI understands, code models)

Instead of pasting the photo onto the depth map, we only **measure** the photo and rebuild the scene from clean
parametric models:

- Depth Anything gives the room size and object footprints. Qwen2.5-VL names and classifies the objects and writes
  the training text.
- Our own NumPy modelling library has about 35 object types in four themes: clinic, factory, cockpit and home.
  Examples are a CNC machine, a robot arm, a hospital bed, a yoke, a sofa and a bookshelf.
- **Text → scene:** with no photo at all, Qwen turns a Turkish or English sentence into a plan. A rule-based layout
  engine then places the objects: it computes coordinates, avoids collisions and pushes objects against walls.
  Counted objects such as "two robot arms" are always created. Optionally, SDXL-Turbo can generate a reference
  picture first.
- Every object gets a hotspot and a camera zone. Important sub-parts get their own hotspots, for example the
  emergency stop, the machine HMI, the robot gripper, the thrust levers and the PFD.

| Scene | Input | Hotspots | Zones | Time |
|---|---|---|---|---|
| Living room (AI) | Photo | 9 | 10 | 29 s |
| Airliner cockpit (AI) | Photo | 28 | 9 | 29 s |
| Operating room low-poly (AI) | 360° panorama | 8 | 9 | 77 s |
| Factory CNC cell (AI) | Text | 20 | 11 | 15 s |
| Astronaut training room | Text | 5 | 6 | 14 s |

![v2 living room](img/03_living_lowpoly.jpg)
![v2 cockpit](img/04_cockpit.jpg)
![v2 cockpit, main panel zone](img/04b_cockpit_zone_panel.jpg)
![v2 operating room from 360°](img/05_or_360_lowpoly.jpg)
![v2 factory from text](img/06_cnc_text.jpg)

> CNC prompt (EN): *"Inside a factory, a large CNC machining centre in the middle, two robot arms around it, an
> operator control panel and screen, a conveyor belt carrying parts. Pallet racks, a workbench and a fire
> extinguisher on the walls; pallets and a safety fence on the floor."*

![v2 space room from text](img/07_space_text.jpg)

> Space-room prompt (EN): *"I want a space-base room with an astronaut suit, and on a big table a few monitors and a
> pizza box."* This shows the limit of v2: objects outside the ~35 known types, such as the pizza box and the suit,
> become simple placeholders.

**Studio fixes made along the way.** Studio failed to open a project with a stack overflow, and the Saved projects
list stayed empty. Both were fixed in `WorkplaceStudio.Desktop.dll`; the original DLL is kept as a backup. Later we
found a second, unrelated reason for an empty list (see 3.4).

![Studio before the fix](img/h4_studio_saved_projects_bug.jpg)

**Feedback.** The pipeline works end-to-end, but our supervisor found the low-poly look too simple for a training
product. The target became **"medium-poly"**: real shapes, bevelled edges, materials and lighting, without the cost
of hand modelling.

### 3.3 v3: Claude + Blender, medium-poly (chosen)

We were inspired by a short demo by dodoships.ai of Claude driving Blender in disciplined layers. We changed who does
the modelling: **Claude writes Blender Python**, Blender 5.2 runs it headless, and every scene is built in the same
seven layers:

| # | Layer | What it means in our scripts |
|---|---|---|
| 1 | **Model** | bmesh primitives, extruded outlines (`slab`), draped cloth grids (`sheet`), swept tubes for cables and straps (`tube`); Bevel, Subdivision and Solidify modifiers |
| 2 | **Colour** | Palette sampled from the reference photo (sRGB → linear) |
| 3 | **Materials** | Procedural Principled BSDF: wood grain (Wave), parquet and planks (Brick), fabric weave (Noise + bump), lacquer, chrome, glass |
| 4 | **Light** | Area lights matched to the photo (ceiling LED panel plus fill), world light, AgX view transform |
| 5 | **Detail** | Sockets, cables, keyboard keys, guitar frets and strings, PC fans, papers, straps, slippers… |
| 6 | **Environment** | Cornices, skirting, window frames and sill, roman blind, radiator, a night city behind the window |
| 7 | **Camera** | The photo's viewpoint reproduced (15 mm, eye height 1.5 m), then Studio zones per object |

**Baking for real-time.** Studio renders with glTFast, so procedural Blender shaders cannot be exported as they are.
`blender/bake.py` handles this:

1. Merges each furniture group into one mesh and smart-UV-unwraps it.
2. With Cycles (OptiX), bakes three atlases per group:
   - **diffuse colour**
   - **ambient occlusion**, using a 0.45 m distance so a closed room is not read as fully occluded
   - **tangent-space normals**
3. Multiplies AO into the colour.
4. Writes JPEG textures and exports a GLB with tangents. Emissive parts, such as the screens, the night window and
   the LEDs, stay unbaked so their images export as they are.

Every GLB is then:

- rendered again "as a runtime sees it" with `verify_glb.py`
- checked with the Khronos **glTF-Validator** (0 errors)
- turned into a Studio project with `to_studio.py`, which writes the zones and hotspots and runs `check_project.py`

#### Living room (medium-poly), from the same photo as v2

![v3 living room vs. photo](img/08_living_medium.jpg)

| Sofa zone (as Studio frames it) | Blender render before baking |
|---|---|
| ![](img/08b_living_medium_zone_sofa.jpg) | ![](img/11_living_blender_render.jpg) |

GLB 9.3 MB · 12 zones · 15 hotspots (sofa, cushions, armchair, coffee table and its lower shelf, bookcase, TV, TV
unit, shelf unit, floor lamp, easel TV, plant, window and curtains, side table, wall anchor).

#### Bedroom / study (medium-poly), from a phone photo

The first pass followed the photo's layout but was too plain:

![Bedroom first pass](img/10a_bedroom_first_pass.jpg)

The feedback was *"I expected much more detail"*. So the room was rebuilt by going through the photo object by object
and applying all seven layers to each object:

- **Desk area:**
  - desk with a drawer pedestal and a grey clutter bin
  - two monitors with real screen images (photo grid and code editor)
  - RGB-backlit keyboard with individual keys, mouse, phone, bottle, thermos
- **PC:** tower with a glass side and three RGB fans with blades, on a walnut side table with turned legs
- **Office chair:** five-star base, mesh back, and a green jacket draped as a wrinkled cloth sheet with sleeves
- **Guitar corner:**
  - offset double-cutaway guitar outline with pickguard, pickups, knobs, 21 frets, 6 strings, headstock and tuners
  - A-frame stand
  - amplifier with grille and knobs, and its cable on the floor
  - motorbike helmet and a green bag
- **Storage:**
  - navy wardrobe with a weathered light-blue door, leather strap, paper stack and red lattice file holder
  - bookcase with the photo's contents: keyboard, bottle, cable coil, cone, purple snack bags, folders
- **Bed:** birch bed with a drawer and a rumpled turquoise sheet hanging over the edge
- **Floor:** abstract rug, long oak planks, plastic bag, laptop, backpack, slippers
- **Room:**
  - PVC window with handle, sill and night city
  - roman blind with a scalloped valance
  - panel radiator with valve and pipes
  - sockets, light switch, cornice, LED ring ceiling light

![Bedroom final Blender render](img/10_bedroom_blender_render.jpg)

| Desk zone | Chair zone | Guitar zone |
|---|---|---|
| ![](img/09b_bedroom_zone_desk.jpg) | ![](img/09c_bedroom_zone_chair.jpg) | ![](img/09d_bedroom_zone_guitar.jpg) |

| Metric | Value |
|---|---|
| Objects (before baking) | 361 |
| Triangles | 63,848 |
| Baked materials in GLB | 26 |
| GLB size | 7.2 MB |
| glTF-Validator | 0 errors, 14 warnings |
| Build / bake time | ~1 min / ~1.5 min (RTX 3060 Laptop) |
| Studio content | 11 zones, 13 hotspots |

Hotspots (Turkish in the app → English):

| # | In app | English | Training note (summary) |
|---|---|---|---|
| 1 | Çalışma Masası | Desk | Top of screen at eye level, keyboard at elbow height |
| 2 | Monitörler | Monitors | Night mode in the evening to reduce blue light |
| 3 | Çekmeceler | Drawers | Cables and chargers are collected here |
| 4 | Masaüstü Bilgisayar | Desktop PC | Leave ≥ 10 cm free behind it for airflow |
| 5 | Ofis Koltuğu | Office chair | A jacket on the backrest unbalances it; use a hanger |
| 6 | Elektro Gitar ve Amfi | Guitar and amp | The cable must not cross the walkway (trip hazard) |
| 7 | Kitaplık | Bookcase | Fix to the wall; heavy items on low shelves |
| 8 | Dolap | Wardrobe | Push the file box back from the edge |
| 9 | Dosya Kutusu | File holder | Keep it away from the front edge |
| 10 | Yatak | Bed | Keep the head end away from the cold window |
| 11 | Pencere ve Stor Perde | Window and blind | Close it at night to reduce heat loss |
| 12 | Kalorifer Peteği | Radiator | Do not block it or dry laundry on it |
| 13 | Tavan Lambası | Ceiling light | General lighting of the room |

### 3.4 Engineering notes

- **Empty "Saved projects" list, root cause.** The Claude desktop app is an MSIX package. Its child processes'
  writes to `%LOCALAPPDATA%` are silently redirected to
  `…\Packages\Claude_…\LocalCache\Local\…`, so Studio never saw the projects.
  - We proved it with a temporary IL probe (Mono.Cecil) that printed `EXISTS=no` inside Studio. The probe was then
    removed and the original DLL restored.
  - Fix: `projeleri_studioya_kopyala.cmd` copies the projects to the real folder with robocopy. It has to be started
    through `explorer.exe` so that it runs outside the package.
  - This only affects projects written by tools started from the Claude app. Projects written from a normal terminal
    are not affected.
  - Commit `cdc736c` (a `ScrollView` min-height tweak) was made before the real cause was known. It is harmless and
    can be reverted.
- **Black AO in closed rooms.** The first bake made the whole room grey because every point "sees" walls. Fixed by
  limiting the AO distance to 0.45 m (contact shadows only).
- **Tangent warnings.** Fixed with `export_tangents=True`. Normal maps are saved as JPEG to keep GLBs under 10 MB.
- **Hotspot pins in this report** come from `blender/report_shots.py`:
  1. it renders each Studio project from its own `overview` or zone camera
  2. it projects every hotspot with `world_to_camera_view`
  3. `tools/draw_pins.py` draws the numbered pins

  So the images show exactly what the project file contains.

### 3.5 Web studio: Sahne Atölyesi (Dec 2026)

The Gradio page was replaced by a custom web app, `ai-scene-generator/web` (details in `web/README.md`).

1. The trainer drops a photo and writes a request in Turkish.
2. On the **server**, the AI director (Google Gemini by default, or Claude; chosen in Settings) reads the photo
   and the request. It returns:
   - a title
   - an English context line and the objects to focus on, both passed to the local hotspot detector
   - a colour palette
   - one short "inner voice" line per build stage
3. The local GPU pipeline builds the low-poly scene.
4. The director rewrites the detected hotspot texts as short Turkish training notes.
5. `check_project` validates the project again before it is copied to Studio.

The browser follows the job over Server-Sent Events. Then it plays the finished GLB in the **seven layers** of the
pipeline: form, colour, material, light, detail, atmosphere, camera.

- Each layer is a shader patch on the scene's own glTF materials, so archived scenes replay the same way.
- The look is a painterly, expressionist style made from original assets only:
  - Kuwahara oil-sketch post-process with ink contours
  - flow-field brush-stroke backdrop
  - Web Audio sounds synthesised in the browser
- The API keys never reach the browser or the source code:
  - they are entered in the Settings panel and stored DPAPI-encrypted outside the project folder, or read from an
    environment variable or a git-ignored `web/.env.local`
  - with no key, the site still works and uses local narration
- Director models: `gemini-3.8-flash` (default, free tier), `gemini-4-carbon` (Google's strongest model;
  no free tier, needs API billing; a "quota exceeded" answer falls back to Flash), or `claude-opus-5-5`. Both providers
  get the same prompts and JSON schemas, which also makes a side-by-side comparison possible.

| Compose (photo + request) | Perception (live server log) |
|---|---|
| ![](img/12_web_compose.jpg) | ![](img/13_web_perception.jpg) |
| **Stage I: form** (clay rises behind a burning cut line) | **Stage IV: light** (textures in, key light sweeping) |
| ![](img/14_web_stage_form.jpg) | ![](img/15_web_stage_light.jpg) |
| **Done: medium-poly bedroom** with pins and dossier | **Done: a new photo job** (47.6 s on the local GPU) |
| ![](img/16_web_done_bedroom.jpg) | ![](img/17_web_done_photo_job.jpg) |

Measured on the test machine: photo → validated Studio project in 47.6 s (Depth Anything V2 + Qwen2.5-VL 3B +
low-poly). The reveal adds about 26 s at 1× (it can be skipped or played at 2×). The director calls were tested
with stubbed Claude and Gemini clients:
- the analysis feeds the detector's context, which then found a "power socket" hotspot
- the hotspot rewrite passed `check_project`
- refusals fall back to local text
- Gemini: a quota error on Carbon retries on Flash; a model that rejects the thinking level is retried without it
- a fake Gemini key was sent to Google for real and rejected, and was not saved

A live director run still needs a key on the machine.

**Atelier mode (Claude Code + Blender, no API key).** A second production mode runs the v3 method from the web
page. The server starts the Claude Code CLI headless with the trainer's own subscription login (no API key; the
`ANTHROPIC_*` variables are removed from its environment) and a strict tool allow-list: it may only read files,
write inside its job folder and run `python atelier.py`. Claude writes the scene as seven layer functions on the
shared Blender kit. After every layer, headless Blender renders it and the browser shows that real render at once,
with Claude's one-line "inner voice" for the layer. The server then bakes the GLB, writes and validates the Studio
project, and replays it in 3D. The whole chain (layer renders, events, bake, `check_project`, Studio export, browser
replay) was tested with a scripted stand-in for Claude Code: a small test scene went from photo to Studio project in
38 s. First real run (Dec 9, arena photo that the fast local pipeline had turned into an empty room with boxes): Claude Code built a stone amphitheatre with tiers, barred gates, torches, swords, shields, helmets, chains and spike traps in 12.3 min (47 steps, two layers redone after checking its own render), wrote 12 hotspots with 18 sub-points, and the bake took about 13 min more (GLB 37 MB). Two bake fixes followed: a scene-wide texel budget (28 Mpx of colour maps, at most 2048 px per object, normal maps at half size, 24 AO samples) and skipping volume-only objects (a dust volume had been baked into an opaque box that z-fought with the sand). The arena then baked in 99 s into a 10.4 MB GLB with a clean floor. The project passed `check_project` and was exported to Studio. Needs a one-time `claude` → `/login` (Claude subscription) on the machine.

---

## 4. Comparison of the three approaches

| | v1 2.5D depth | v2 Parametric low-poly | v3 Claude + Blender medium-poly |
|---|---|---|---|
| Visual quality | Photo-like from one spot, broken elsewhere | Clean but toy-like | Realistic shapes, materials, baked light |
| Walkable in Studio | ✗ | ✓ | ✓ |
| Time per scene | 20–115 s | 15–80 s | Minutes to model a new room; seconds to reuse library objects |
| Runs offline | ✓ (local GPU) | ✓ | Modelling uses Claude (online); runtime and Studio are offline |
| Unknown objects | Captured as pixels | Become boxes | Modelled on request, then reused |
| Hotspots | Qwen, 2–9 | Qwen + rules, 5–28 | Authored per object, 13–15, with sub-parts |
| GLB size | ~8 MB | 0.1–0.7 MB | 7–9 MB |

---

## 5. Final decision and target architecture

1. **Medium-poly asset library (offline, once).** Claude + Blender model reusable objects and room shells with the
   seven-layer process. Examples: beds, desks, chairs, hospital beds, monitors, machines and cockpit parts. Each is
   baked to a GLB with known size, pivot and default hotspots. The shared kits already exist:
   - `living_room.py`: materials and furniture builders
   - `bedroom_detail.py`: shaped outlines, cloth, cables, image screens
2. **Scene planning (per request).** The instructor gives a photo or a sentence.
   - The **depth model and the VLM** (Depth Anything V2, Qwen2.5-VL) are still used for understanding: the room size,
     the object list and the rough positions.
   - A planner (Claude API, or the local Qwen as a fallback) maps the object list to library assets and writes the
     layout and the training text.
3. **Assembly and export.** Blender places the library GLBs, bakes the room shell, and `to_studio.py` writes
   `project.json` with zones and hotspots. `check_project.py` validates the project before it reaches Studio.
4. **Fallback.** The v2 local pipeline stays available as a fully offline "quick draft" mode.

Why: the supervisor's main concern was visual quality. Modelling quality comes from careful, layered modelling, not
from a bigger vision model. Doing that modelling once per object and reusing it keeps each request fast and cheap.

---

## 6. How to set up and run the system

### Prerequisites

- **Windows 11.**
- **Python 3.12.** The local pipeline expects an NVIDIA GPU with CUDA 12.4 (developed on an RTX 3060 Laptop, 6 GB).
- **Blender 5.2.** Baking uses Cycles with OptiX; CPU works but is slower.
- **Node.js** (optional), for the glTF tools: `npm i -g gltf-validator @gltf-transform/cli`.
- **Workplace Studio Windows build.**
- **Optional:** Ollama with `qwen2.5vl:3b` for the local v1/v2 pipeline, and Blender MCP (`uvx blender-mcp`) for
  interactive work with Claude Code.

### A. Local photo/text pipeline (v1/v2)

```powershell
cd ai-scene-generator
python -m venv .venv
.venv\Scripts\pip install torch torchvision --index-url https://download.pytorch.org/whl/cu124
.venv\Scripts\pip install -r requirements.txt
.venv\Scripts\python.exe cli.py samples\oda_360.png --title "Oda"   # or: Baslat_Fotograftan_3D.cmd (web UI)
```

See `ai-scene-generator/README_TR.md` for all options.

### B. Medium-poly pipeline (v3)

Run these from `ai-scene-generator`. `B` is the path to `blender.exe`.

```powershell
$B = "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
& $B -b --python blender\bedroom.py -- blender\out                       # 1-7: model, materials, light, camera, preview PNG
& $B -b blender\out\bedroom.blend --python blender\bake.py -- blender\out\bedroom.glb   # bake + GLB export
& $B -b --python blender\verify_glb.py -- blender\out\bedroom.glb blender\out\check.png -0.15 -1.95 1.5 0 1.5 0.95 15
$env:NODE_PATH = (npm root -g)                                           # gltf-validator is a library, no CLI
node -e "require('gltf-validator').validateBytes(require('fs').readFileSync(process.argv[1])).then(r=>console.log(r.issues.numErrors,'errors'))" blender\out\bedroom.glb   # expect 0
.venv\Scripts\python.exe blender\to_studio.py bedroom                    # project.json + assets + check_project
```

Use `living_room` instead of `bedroom` for the living room. Restart Studio and the project appears under
**Saved projects**.

> If the commands are run from a tool inside the Claude desktop app (MSIX), copy the project from the package's
> `LocalCache` to the real `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\Projects` folder, as described in 3.4.

### C. Report snapshots

```powershell
& $B -b --python blender\report_shots.py -- <project_dir> <out_prefix> area-1 area-3
.venv\Scripts\python.exe tools\draw_pins.py <out_prefix>
```

### D. Web studio (Sahne Atölyesi)

```powershell
cd ai-scene-generator
.venv\Scripts\pip install -r requirements.txt      # adds fastapi, uvicorn, python-multipart, anthropic, google-genai
Baslat_Sahne_Atolyesi.cmd                           # or: .venv\Scripts\python.exe -m web.server  -> http://127.0.0.1:7862
```

Then open **Ayarlar** (gear icon) and paste a Gemini key from https://aistudio.google.com/apikey, or pick Claude
and paste a key from https://console.anthropic.com/settings/keys. Without a key the studio uses local narration.

### Files added in this branch

```
ai-scene-generator/
  blender/
    living_room.py     shared kit (helpers, materials, furniture) + medium-poly living room
    bedroom_detail.py  detail kit: slab outlines, cloth sheets, tubes, image screens
    bedroom.py         medium-poly bedroom/study (7 layers)
    bake.py            Cycles bake (colour, AO, normal) -> GLB
    verify_glb.py      runtime-style render of a GLB
    to_studio.py       Studio project writer (zones, hotspots, validation)
    report_shots.py    renders project cameras + hotspot screen positions
  tools/draw_pins.py   draws numbered hotspot pins on snapshots
  web/                 Sahne Atölyesi web studio (FastAPI server, Gemini/Claude director, three.js 7-stage reveal)
  Baslat_Sahne_Atolyesi.cmd  starts the web studio on 127.0.0.1:7862
docs/ai-scene-generation/
  REPORT.md            this report
  img/                 snapshots used above
```

Generated `.blend` and `.glb` files are not committed. The scripts rebuild them in about 3 minutes.

---

## 7. Next steps

1. Turn the two rooms into a **library**: split them into per-object GLBs with metadata (size, pivot, default
   hotspots).
2. **Planner:** photo or text → object list (depth + VLM) → Claude API chooses assets and the layout → `to_studio.py`.
3. More rooms for the course scenarios: nursing ward, operating room, factory cell and cockpit, all in medium-poly.
4. Studio: an in-app "create from photo" button, and refreshing the project list without a restart.
5. Fine-tuning (QLoRA) of the local VLM on instructor-corrected hotspots, as planned in the earlier report.
