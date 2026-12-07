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
- Infusion pump: power, smoothly opening/closing door, loading the infusion
  set, a practice rate in 25 mL/h steps and start/pause demo. Starting
  requires power, a closed door, a loaded set and a rate; opening the door
  or changing the rate requires a stopped demo.
- Bed: backrest 0–60° in 15° increments, smoothly moving side rail.
  In the training room, click either arrow on the wired handset at the
  footboard or use the buttons in the right-hand panel.
- Nurse call: place and acknowledge a call; indicator changes colour.
- Each device can be reset. These are practice controls, not medication
  programming or a clinical procedure. No dose/fluid delivery is simulated.

The room has a physical floor/walls and walking uses a 1.65 m eye height,
1.5 m/s movement and a ×2 Shift boost. The geometry remains at metre scale.

## Individual equipment training

For individual practice, open an equipment hotspot in Preview and select
**Training** in the right-hand panel. A separate room with a floor and
walls shows only the selected device and its working controls. For the bed, click the physical
handset arrows or use the controls on the right. The pump is operated on the device itself
(see the table below). **Back to environment**
returns to the previous room view. Practice actions belong to this session;
the device state in the room is preserved.

The monitor, pump and nurse-call rooms also show a **Practice task** above
the controls. Its steps are ticked off as the learner works, refused actions
are counted as mistakes, and **Restart task** / **Practise again** resets the
device and the task.

| Device | Practice task | Direct use in the room |
| --- | --- | --- |
| Infusion pump | Start the pump safely: switch on, open the door, load the set, close the door, set 100 mL/h, start. Starting at another rate counts as a mistake. | Click the pump door to open or close it. Drag the infusion set from its tray (right of the pump) into the open pump; dropping it on a closed pump is refused. Drag it back out with the door open to remove it. The top-right keypad key carries a red power symbol and switches the pump on or off. Use the ▲ / ▼ keys on the keypad for the rate, the green key to start and the blue key to pause. The right-hand panel keeps only the door and reset. |
| Patient monitor | Start the alarm demo, choose which value triggered the alarm (heart rate, SpO2 or respiration), silence it, then reset to normal values. The abnormal value rotates on each demo. | Touch the screen to silence an active alarm. |
| Nurse call | Select **Start practice call**. The patient calls after 2–5 s and the light flashes. Answer it; the response time is shown. | Click the call unit to answer an active call. |

### Sounds

Equipment sounds are synthesised locally by `EquipmentAudio` (no audio
files) and kept quiet and short:

| Device | Sounds |
| --- | --- |
| Bed | Soft click on each handset or panel button, low motor hum only while the backrest or rail moves. |
| Infusion pump | Power on/off chirp, key beeps for the rate, latch sounds for the door and set, start/pause beeps, a very quiet motor tick every 2.5 s while running. |
| Patient monitor | Power chirp; during the alarm demo three gentle rising tones every 4 s until silenced; a confirm tone when silenced. |
| Nurse call | A two-tone chime every 6 s while the call is active; a confirm tone when answered. |

Any refused action (for example starting the pump with the door open) plays
a short low "not allowed" tone.

`PumpKey` draws the red power, ▲ ▼ ▶ ❚❚ symbols on the model's plain keys at runtime
and presses them in briefly; `InfusionSet` builds the set and its tray from
primitives, follows `SetLoaded` and only shows the model's own infusion line
while a set is loaded. Both act through the same `EquipmentSession` actions.

Task logic lives in Core (`EquipmentPracticeGuide`) and only observes
`EquipmentSession.Performed` and `Rejected` events, so a later XR adapter
or the quiz-style exam can reuse it. All values are illustrative practice
values, not clinical thresholds or medication programming.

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

- Stable ID (`monitor-01`, `pump-01`, `bed-01`, `call-01`).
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
