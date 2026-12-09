# Nursing Skills Room

An additional local environment for introductory nursing equipment practice.
The operating room and cockpit are separate catalogue entries.

## Use

Open **Nursing Skills Room** on the Environments screen. Right-click for
WASD walking, Shift for faster walking, Esc to release the cursor. While
walking, aim at equipment and press **E** to inspect it. With the cursor
released, click the equipment, a numbered hotspot or an item under
**Equipment** in Scene Explorer. The right-hand Inspector shows the hotspot
details and its **Training** button. Device controls are available in
training or a running exam. Editor mode shows every pin for placement and
editing.

In Editor, select a hotspot and choose **Video source**. Choose a local
file or paste a YouTube video link, then select **Save hotspot** and **Save**.
The local video travels with the saved project folder. In Preview, click the
equipment or its numbered hotspot to show the attached video. The square
video starts muted when visible. Click the local video or use **Enlarge
video** to play it in the larger view. The local player has **Play/Pause**,
ten-second skip buttons and a timeline below the video. YouTube embeds use Microsoft Edge
WebView2 in the Windows application and require an internet connection.

- Patient monitor: power toggle, locally drawn illustrative waveforms and
  values, an alarm demo that makes one value abnormal and flash red, and
  alarm silencing.
- Infusion pump: power, a door that swings smoothly outward on its hinge (the rig picks
  the swing that moves the door away from the pump body), loading the infusion
  set, a practice rate in 25 mL/h steps and start/pause demo. Starting
  requires power, a closed door, a loaded set and a rate; opening the door
  or changing the rate requires a stopped demo.
- Bed: backrest 0–60° in 15° increments, smoothly moving side rail.
  In the training room, click either arrow on the wired handset at the
  footboard or use the buttons in the right-hand panel. Click the movable
  side rail (or aim at it while walking and press E) to lower it; click it
  again to raise it.
- Bed brake, height and privacy curtain: red brake pedals at the four wheels,
  two small bed-height keys (▲ ▼) under the backrest arrows on the handset, a
  lifting frame (three 8 cm steps, the column extends) and a pleated curtain
  on a U-shaped ceiling track around the foot and both sides. Both rooms show
  them (`BedDetail`); they are controls only in the bed training room. There
  the bed starts unprepared (brake released, lowest, curtain open, backrest 0°),
  and changing the backrest or height with the brake released is refused and
  counted. Click a pedal, a height key, or the curtain or its track (or aim and
  press E while walking); the right-hand panel has the same controls. The
  curtain does not block walking. Room beds stay parked with the brake locked.
- Nurse call: place and acknowledge a call; indicator changes colour.
- Oxygen flowmeter (hotspot 5) at the green O2 wall outlet beside the bed head:
  a ball-type flowmeter with a printed 0–15 L/min scale, a green knob with − and
  + keys, a holder below the outlet and a nasal cannula coiled on a hook. In the
  room it is plugged in with the flow off.
- Hand-rub dispenser (hotspot 6) at the wash station near the entrance, with a
  second dispenser on the wall beside the bed head (decoration only).
- Waste containers (hotspot 6) beside the nursing workstation: black general waste, red
  medical waste and a yellow sharps container on a stand. Colours are
  illustrative; local policy always applies.
- Blood pressure unit (hotspot 8) on the headwall above the monitor side: a
  screen drawn at runtime (`EquipmentDisplay`, kind `bp`), a green START key,
  a hose and a cuff in a wall basket.
- The four newer devices are built at runtime by `ProceduralEquipment` (the room
  GLB only had plain placeholder boxes, which are hidden). They are display-only
  in the room; their controls (`DeviceControl`) exist only in their training rooms.
- Each device can be reset. These are practice controls, not medication
  programming or a clinical procedure. No dose/fluid delivery is simulated.

The room has a physical floor/walls and walking uses a 1.65 m eye height,
1.5 m/s movement and a ×2 Shift boost. The geometry remains at metre scale.

## Individual equipment training

For individual practice, open an equipment hotspot in Preview and select
**Training** in the right-hand panel. A separate room with a floor and
walls shows only the selected device and its working controls. The bed room is walkable like the
main room: right-click to capture the mouse, walk with WASD (Shift for faster) around the bed in
the middle, aim the centre dot at a handset arrow and press **E** (or left-click) to press it; Esc
releases the cursor. The floor and walls are solid. With the cursor free, you can also click the
physical handset arrows or use the controls on the right. The pump is operated on the device itself
(see the table below). **Back to environment**
returns to the room view from before any automatic hotspot close-up. Practice actions belong to this session;
the device state in the room is preserved.

Every training room also shows a **Practice task** above
the controls. Its steps are ticked off as the learner works, refused actions
are counted as mistakes, and **Restart task** / **Practise again** resets the
device and the task.

In waste sorting, Piko responds to the first wrong bin for any item. Piko
explains where the item belongs and why, and highlights the correct bin. In
other training rooms, Piko shows a hint after two consecutive mistakes. Piko
reads each hint aloud once. Dismissing it or leaving training stops the speech.

Piko's voice is the natural Kokoro voice "af_heart", run offline by
sherpa-onnx (both Apache 2.0) from the `PikoVoice` folder of the Windows build.
- A new sentence takes a moment the first time. Each spoken sentence is then
  kept in `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\PikoVoice`, so a
  repeated hint plays at once.
- If those files are missing (or Kokoro fails), Piko uses the installed
  Windows English voice. This also applies in the Unity editor.
- The files are not in the repository: run `desktop-tools/Get-PikoVoice.ps1`
  (about 365 MB, needs Python 3 to unpack) before building. The build ships the
  full-quality model when it is there, otherwise the smaller int8 one.
- To hear a sentence, run
  `PikoVoiceHost.exe --wav out.wav "Text"` from the build folder.

The standard bed, patient monitor and blood pressure tasks start with
*Clean your hands*. A hand-rub stand is on the learner's left in these rooms.
Click it or use
**Use the hand-rub stand** in the task card. Using the device before cleaning
hands counts once as a mistake ("Clean your hands with hand rub before touching
the equipment."), and the task cannot be completed without the hand-rub step.

Wall-mounted devices (oxygen, hand rub, blood pressure) are shown on a section of
wall at their real mounting height; the waste containers stand on the floor.

| Device | Practice task | Direct use in the room |
| --- | --- | --- |
| Bed | Prepare the bed for a procedure: lock the brake, close the curtain, raise the bed to its highest position, set the backrest to 30°, lower the bed fully, open the curtain. Adjusting with the brake released, or opening the curtain before the bed is low again, counts as a mistake. | Click a red brake pedal, the bed-height ▲ ▼ keys and the backrest arrows on the handset, the side rail, and the curtain or its ceiling track. |
| Infusion pump | Start the pump safely: switch on, open the door, load the set, close the door, set 100 mL/h, start. Starting at another rate counts as a mistake. | Click the pump door to open or close it. Drag the infusion set from its tray (right of the pump) into the open pump; dropping it on a closed pump is refused. Drag it back out with the door open to remove it. The top-right keypad key carries a red power symbol and switches the pump on or off. Use the ▲ / ▼ keys on the keypad for the rate, the green key to start and the blue key to pause. The right-hand panel keeps only the door and reset. |
| Patient monitor | Start the alarm demo, choose which value triggered the alarm (heart rate, SpO2 or respiration), silence it, then reset to normal values. The abnormal value rotates on each demo. | Touch the screen to silence an active alarm. |
| Nurse call | Select **Start practice call**. The patient calls after 2–5 s and the light flashes. Answer it; the response time is shown. | Click the call unit to answer an active call. |
| Oxygen flowmeter | Start oxygen at 2 L/min: plug the flowmeter into the outlet, connect the nasal cannula, set 2 L/min, read the ball. Opening the flow before the cannula is connected, or reading at the wrong flow, counts as a mistake. Removing the flowmeter with gas flowing is refused. | Click the flowmeter in its holder to plug it in, the coiled cannula to connect it, − / + (or the knob) to change the flow, and the clear tube to read the centre of the ball. A soft hiss plays while gas flows. |
| Waste containers | Sort 6 or 7 different items drawn from 24. Each new attempt includes all three practice categories and changes the selection. A wrong container is refused and counted. | The camera shows the tray and all three containers from the front. Drag the item onto a container or click a container. Its lid opens. |
| Blood pressure unit | Wrap the cuff on the training arm, press START, choose the range of the reading (low / normal / high), remove the cuff. The reading rotates between three illustrative cases. | Click the cuff in the basket (it wraps around the arm), the green START key (the screen shows MEASURING, then SYS/DIA/pulse; the cuff swells and deflates), and the cuff on the arm to remove it. |

The examples use the [WHO health-care waste categories](https://www.who.int/news-room/fact-sheets/detail/health-care-waste/) and its [training examples](https://cdn.who.int/media/docs/default-source/wash-documents/wash-in-hcf/training-modules-in-health-care-waste-management/module-1--definitions-sources-and-characteristics-of-hc-waste.pdf#page=10). The room's instructions retain the local-policy reminder.

### Sounds

Equipment sounds are synthesised locally by `EquipmentAudio` (no audio
files) and kept quiet and short:

| Device | Sounds |
| --- | --- |
| Bed | Soft click on each handset or panel button, low motor hum only while the backrest, rail or bed frame moves, a clunk for the brake pedal and a soft slide for the curtain. |
| Infusion pump | Power on/off chirp, key beeps for the rate, latch sounds for the door and set, start/pause beeps, a very quiet motor tick every 2.5 s while running. |
| Patient monitor | Power chirp; during the alarm demo three gentle rising tones every 4 s until silenced; a confirm tone when silenced. |
| Nurse call | A two-tone chime every 6 s while the call is active; a confirm tone when answered. |
| Oxygen flowmeter | A latch click when plugged in, knob ticks, and a soft gas hiss (louder at higher flow) while oxygen flows in the training room. |
| Hand rub | A short gel squelch for each dose, at the dispenser or the training stand. |
| Waste containers | A lid thump for each item put in. |
| Blood pressure unit | A Velcro rasp for the cuff; a measurement cycle: beep, pump, slow deflation with valve ticks, final beep. |

Any refused action (for example starting the pump with the door open) plays
a short low "not allowed" tone.

`PumpKey` draws the red power, ▲ ▼ ▶ ❚❚ symbols on the model's plain keys at runtime
and presses them in briefly; `InfusionSet` builds the set and its tray from
smooth runtime meshes, follows `SetLoaded` and only shows the model's own infusion line
while a set is loaded. Both act through the same `EquipmentSession` actions.

### Visual detail

The pump model is low-poly, so `PumpDetail` refines it at runtime in both the room and the
training room, without renaming parts: rounded key caps, a dark membrane panel with a framed
screen, a green start and blue pause key, a dark line channel and a clear door window through
which a loaded set is visible. The infusion set (cassette with clips, clear tubing, drip
chamber with fluid, spike cover, roller clamp, Luer connector) and its tray with holder are
made by `ProceduralMesh` (rounded boxes, turned parts, curved tubes). Lit and clear materials
are copies of the model's glTF shader (`DetailMaterials`). The build keeps the shader's
transparent variant through `Resources/ClearPlasticVariant.mat`, which `DesktopBuild` creates or
refreshes; without it the player strips the variant and clear parts render opaque.

Training rooms are lit like a real room: lit walls, a tiled floor, soft shadows from the key
light (`DesktopPipeline`: 8 m shadow distance, two cascades, soft shadows) and sky/floor
ambient light. The pump and monitor stand on a trolley table, with the room floor lowered
beneath it. The main room's lighting is restored on **Back to environment**.

Task logic lives in Core (`EquipmentPracticeGuide`) and only observes
`EquipmentSession.Performed` and `Rejected` events, so a later XR adapter
or the quiz-style exam can reuse it. All values are illustrative practice
values, not clinical thresholds or medication programming.

## Editing practice tasks (instructors)

In any training room, select **Edit task** at the top of the practice task
card. The editor works the same way for every device; the steps and settings
on offer depend on the device:

| Device | Steps on offer (settings in brackets) |
| --- | --- |
| Bed | Clean hands, lock/release brake, close/open curtain, bed height (Lowest, Level 1, Level 2, Highest), backrest (0–90° in 15° steps), lower/raise side rail |
| Infusion pump | Switch on/off, open/close door, load/remove set, set the rate (25–500 mL/h), start, pause |
| Patient monitor | Clean hands, check it is on, start alarm demo, name the alarm value, silence, reset, switch off |
| Nurse call | Wait for the call, answer the call (time limit 5, 10, 15, 20 or 30 s) |
| Oxygen flowmeter | Plug in, connect cannula, set the flow (1–15 L/min), read the flow, flow off, disconnect cannula, remove flowmeter |
| Hand rub | Take a dose, moment question (one of the five moments, each a different question) |
| Waste containers | Sort items (a random round of 6–7 items, or a fixed count from 1 to 7) |
| Blood pressure | Clean hands, wrap the cuff, take a reading, name the range, remove the cuff |

Without a saved task each device keeps its standard guide. A saved task is
followed by `CustomPracticeGuide` (bed: `BedPracticeGuide`): steps are ticked
off in order once the device is in the state they ask for, when their action
happens (starting the alarm, reading the flow, answering the call), when their
question is answered, or at the hand-rub stand. The device's rules still apply
with the task's own settings: starting the pump at another rate than the task
set, reading another flow, opening the flow before the cannula (when the task
connects one) or answering a call after its time limit count as mistakes. Adding
a hand-hygiene step to a room without a stand puts the stand in the room.

The editor lists the steps the learner follows:

- Drag a step by its dotted handle, or use ▲ ▼, to change the order. × removes a step.
- Change what a step does with its drop-down. **+ Add a step** appends one (up to 12).
- Steps with a setting show it as chips (an angle, a rate, a flow, a time limit,
  a question or a number of items); one click chooses it.
- Each step shows the sentence the learner will read. Amber notes point out
  steps that are already done when they are reached, a bed moved before the
  brake is locked, or a task without hand hygiene; they do not block saving.
- **Save task** writes the project (`equipment[].task`, a list of
  `{ action, value }`) and restarts the task. **Restore standard task** brings
  back the original steps, which are saved as "no custom task".

For the bed, opening the curtain or releasing the brake while a completed step still
needs it closed/locked (and the current step does not ask to undo it) counts as
a mistake, as does using the bed while a hand-hygiene step is current. The
**Custom** chip on the card shows that an instructor changed the task. The bed's
backrest now reaches 90° everywhere (scenarios and exams included).

## Device library (instructors)

In **Editor** mode, **Add device** (Scene Explorer) or **Add a device from the
library** (Inspector) opens the device library. It has a card for each of the
eight interactive devices:

| Card | Look comes from | Placed on |
|---|---|---|
| Adjustable patient bed | nursing room model (`NR_Bed`) | floor |
| Patient monitor | nursing room model (`NR_Monitor`) | floor/table or wall |
| Infusion pump | nursing room model (`NR_Pump`) | floor/table or wall |
| Nurse call | nursing room model (`NR_NurseCall`) | wall |
| Oxygen flowmeter | built in code | wall |
| Waste containers | built in code | floor |
| Blood pressure monitor | built in code | wall |

After you choose a card, a see-through copy follows the mouse. It turns blue
where the device can go and red where it cannot, such as a bed on a wall, a
sloped surface or another device. A wall device faces out from its wall.
Q/E or the mouse wheel turns a floor device in 15° steps, and Esc cancels.
While the mouse is captured (right-click), the copy follows the crosshair, so
you can walk to the spot. Click to place the device.

The new device gets an equipment ID (`pump-02`, …), a saved view taken from
your current eye, and a hotspot on top of the device. In Preview its
**Training** button opens the same training room, practice task and task
editor as the room's own device of that kind, and it works independently of
that device.

Click a library device in the editor, or pick it in the Equipment list, to see
**Move…**, **Turn left/right 15°** and **Remove device…**. Removing it also
removes its hotspot, its own saved view and any lessons that use it. The
room's own devices are part of the model and stay where they are. Use
**Save** to keep the changes.

In the project file a library device is stored like this:

```json
{ "id": "pump-02", "title": "Infusion pump 2", "kind": "pump", "library": "pump",
  "nodeName": "LIB_pump-02", "screenNode": "NR_Pump_Display", "motionNode": "NR_Pump_Door",
  "placement": { "position": [x, y, z], "yawDegrees": 45, "mount": "floor" } }
```

- `position` is the anchor in model coordinates, like hotspot positions. The
  anchor is the middle of the device's base for `floor` and the middle of its
  back for `wall`.
- Validation checks that the entry matches its library card and that the
  device is allowed on that mount.
- Library devices also work in rooms other than the nursing room. The bed,
  monitor, pump and nurse call are loaded from the nursing room model that
  ships with the application.

## Guided bed training

In Preview, select **Training ▾ → Adjust the bed backrest**. The patient
asks to sit up. Follow Piko's handset marker and use the arrows to reach
the displayed target. Each attempt starts at 0°. A matching backrest
action completes the lesson. Use **Finish training** to return to practice.
To leave early while walking, press Esc and choose **Leave training**.

In **Editor → Training**, hover over **Add default training** and choose
**Adjust the bed backrest** from the side menu. This creates a copy and
opens its settings. You can change the name, patient request, bed and
target angle. Choose **Apply training** to apply edits and **Save** to
keep the project. Select an existing training to edit it or choose
**Delete training…** and confirm.

## Bed exam

In **Editor → Exam**, hover over **Add default exam** and choose a template.
Choose **Apply exam** after editing the copy. To remove it, select the exam,
choose **Delete exam…** and confirm. **Save** keeps your changes.

In **Preview**, select **Exam ▾** next to **Training** and choose an exam.
Each attempt starts at the overview with the selected bed at 0°. Read the
patient's request and target, locate the handset, and adjust the bed.
Press **Esc** to release the cursor and choose **Finish exam**. The result
compares the submitted angle with the target. You can correct the adjustment
as often as needed before submitting. Results are shown for the current attempt.

## Equipment and lesson data

`TrainingProject.equipment` is an optional list in the portable project JSON.
Old projects without it open with an empty list. Each definition contains:

- Stable ID (`monitor-01`, `pump-01`, `bed-01`, `call-01`, `oxygen-01`,
  `waste-01`, `bp-01`). Kinds: `monitor`, `pump`, `bed`, `call`, `oxygen`,
  `waste`, `bp`. The device library also offers the `hygiene` kind.
- Projects saved before the four newer devices were added keep their own
  equipment list; open the room from the catalogue again to get hotspots 5–8.
- Kind, title, root node and named display/moving/indicator parts.

`EquipmentSession` in Core owns device state and validates commands. Its
`Performed` event provides equipment ID, action, before/after snapshots and
an ordered sequence number. The guided lesson evaluates these events against
the selected bed and target angle from the project's `bedTrainings` list.
Exams use the separate `bedExams` list. Opening an older project that used
one list for both menus copies its trainings into independently editable exams.

`EquipmentRig` binds model parts to that session and animates presentation.
`DesktopEquipmentUI` handles desktop selection and controls. Displays draw
locally into textures. No network, AI service or browser runtime is added.

Hotspots may include `targetNode` + `targetPosition`, a node-local source-space
anchor. Those points follow moving parts. Existing points without a local
anchor continue to use their original model-root position. New editor points
capture both positions; missing/ambiguous node names fall back to root space.
Required equipment nodes fail loading clearly if renamed or missing.

**Saving** preserves room geometry, views, hotspots, equipment bindings and
lesson definitions. Practice state and learner progress last for the session.

## Extend

1. Keep `NR_...` node names unique and stable in Blender.
2. For another device of a supported kind, add an equipment definition with
   a new stable ID and its node names. Update the source template/catalogue.
3. For a new kind/action, add its validation and state rules in Core, then
   add its presentation binding and controls in Runtime.
4. Attach lesson sequencing to `EquipmentSession.Performed`, keeping scoring
   and lesson content separate from physical device state.

Source geometry and licences: [SOURCES.md](../desktop-content/nursing-room/SOURCES.md).

Checks and remaining verification: [14 November validation](NURSING_ROOM_VALIDATION_2026_11_14.md).
