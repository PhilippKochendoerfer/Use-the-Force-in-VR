# Use the Force in VR

![Use the Force in VR](images/hero.jpg)

A Unity-based VR project studying gaze- and hand-driven object manipulation ("Force"), with a between-subjects BCI framing/priming manipulation. Group B participants wore a real EEG headset for psychological framing during the session, but no BCI signal actually drives the Force in this project — activation is gaze/hand dwell-based, with a ready-made hook (`BciForceActivator`) for wiring in a real BCI classifier later. Part of a Master's thesis at the University of Ulm.

## System Requirements

- **Unity Version**: Unity 6 (6000.5.3f1)
- **Platforms**: Windows (PCVR — primary). Standalone Quest builds are planned but not yet configured — see [QUEST_TRIAL.md](QUEST_TRIAL.md)
- **IDEs**: Visual Studio 2022 / VS Code

## Quick Start

1. Install **Unity 6 (6000.5.3f1)**
2. Open Unity Hub and select `unity/use-the-force-in-vr/`
3. Wait for packages to install
4. Open `Assets/Scenes/Force_VR.unity`
5. Verify XR settings: `Edit > Project Settings > XR Plugin Management`

## SteamVR / HTC Vive Setup

1. Install **SteamVR** from Steam
2. Open the project in Unity
3. Press **Play** in the editor or build and run

The project uses OpenXR, which automatically detects SteamVR as the XR runtime.

## Eye Tracking Setup (Vive Pro Eye)

### Vive Console & SRanipal

Eye tracking on the Vive Pro Eye requires two components:

- **Vive Console** – the HTC device management app (similar to SteamVR Home for Vive hardware). It handles firmware updates, device pairing, and serves as the host process for eye tracking features.
- **SRanipal** – HTC's eye and facial tracking runtime (`SRanipalService.exe`). It runs in the background, receives raw eye data from the headset, and exposes it to applications via an SDK/API. SteamVR and Unity apps read gaze data through this service.

Both must be running before launching a session with eye tracking.

### Eye Tracking Calibration

The calibration executable is located inside the SteamVR VIVEDriver package:

```
C:\Program Files (x86)\Steam\steamapps\common\VIVEDriver\App\SRanipal\eye_calibration\
```

Run the `.exe` inside that folder while the headset is connected and SRanipal is active. Follow the on-screen instructions in the headset to complete the per-user calibration. Calibration must be repeated for each user.

### Disable Vive Hand Tracking (Registry)

The Vive Pro Eye includes a built-in hand tracking module that **conflicts with Ultraleap** (Leap Motion) hand tracking. Both drivers try to register as the XR hand tracking provider, causing unreliable or duplicate input. To disable the Vive's hand tracking:

1. Open **Registry Editor** (`Win + R` → `regedit`)
2. Navigate to:
   ```
   HKEY_LOCAL_MACHINE\SOFTWARE\Khronos\OpenXR\1\ApiLayers\Implicit
   ```
3. Find the entry with the value name:
   ```
   ViveOpenXRHandTracking\ViveOpenXRHandTracking.json
   ```
4. Set its DWORD value to `1` (= disabled; `0` = enabled — this is the OpenXR API layer convention)
5. Restart SteamVR

This leaves Ultraleap as the sole hand tracking provider while keeping eye tracking fully functional.

## Hand Tracking

The project uses **Ultraleap Tracking** for precise hand gesture recognition and finger-level interaction. Hand tracking data is processed in real-time to enable natural hand-based interaction within the VR environment. Compatible with devices like the **Motion Leap 2** with **Hyperion** tracking software.

![Hand tracking in VR](images/hand_tracking.jpg)

## Quest / Standalone Builds (planned)

The input stack (OpenXR + XR Hands) is device-agnostic, so an on-device Quest build is feasible, but the Android side of the project is not configured yet. The **Eye** and **EyeAndHand** conditions require a headset with on-device eye tracking (**Quest Pro** — a Quest 3 can only run the Hand condition). The Android Minimum API Level is already set to 32; all remaining steps — Android build support, XR loader, permissions, a Quest quality tier, and how to run a study session without the desktop experimenter UI — are documented in **[QUEST_TRIAL.md](QUEST_TRIAL.md)**.

## Map / Environment

The VR scene uses a modular environment built from the **3D Free Modular Kit** asset (a free Unity Asset Store package).

- **Prefab**: `Assets/Prefabs/_Level.prefab`
- **Asset source**: [3D Free Modular Kit (Unity Asset Store)](https://assetstore.unity.com/packages/3d/environments/3d-free-modular-kit-85732) — version 2.5 (Apr 8, 2026) at time of writing
- The map is loaded into `BCI_VR.unity` as the main playspace

> The project previously used the paid **Space Base Pack** asset; it has since been replaced with the free Modular Kit above. The hero image and task screenshots elsewhere in this README were captured with the previous environment and haven't been updated yet — the code and UI they show are still accurate, only the background map differs.

**Note:** the Modular Kit's asset files are not included in this repository — the Standard Unity Asset Store EULA doesn't permit redistributing them. To restore the map:

1. Get the asset from the [Asset Store link above](https://assetstore.unity.com/packages/3d/environments/3d-free-modular-kit-85732) (version 2.5) and add it to your Unity account / My Assets.
2. In the Unity Editor, open the **Package Manager** → **My Assets**, find **3D Free Modular Kit**, and **Import** it into the project (into `Assets/`).
3. The imported package includes render-pipeline-specific `.unitypackage` files — since this project uses URP, run **`3D Free Modular Kit - URP.unitypackage`** from the imported folder to import the URP-converted materials/shaders (do not use the HDRP one).

## Robot

An animated robot character used as a virtual interaction partner.

- **Model source**: https://www.cgtrader.com/free-3d-models/character/sci-fi-character/robot-42c449a4-de8a-4e9b-8bd6-1668abc756bb
- **Scripts**: `Robot.cs` (audio + animation), `RobotLookAtPlayer.cs` (face player)

## Force System (BCI-driven Object Manipulation)

The Force system allows users to move physics objects in VR using gaze or hand pointing, activated by dwell time or an external BCI trigger.

### Architecture

The system is interface-driven and composable:

- **`IForceInputProvider`** – input source (gaze ray or hand ray)
- **`IForceActivator`** – activation logic (dwell timer or BCI trigger)
- **`ForceManager`** – singleton (`ForceManager.Instance`) that orchestrates input providers and distributes ray data to registered targets
- **`ForceTarget`** – physics object that responds to force; uses a ring-shaped strength profile and planar movement constraint

### Input Providers

| Component | Description |
|---|---|
| `EyeForceInput` | Gaze ray from eye-tracking device (falls back to camera forward in editor) |
| `HandForceInput` | Ray from tracked hand palm via XR Hands / Ultraleap |
| `MouseForceInput` | Ray from mouse cursor — desktop fallback when no HMD is available. **Requires OpenXR to be disabled** in Project Settings → XR Plug-in Management → PC tab, otherwise the XR camera projection corrupts the ray calculation. |

### Activation Strategies

| Component | Description |
|---|---|
| `ForceDwellActivator` | Activates after user aims at object for a configurable dwell duration (default 1.5 s); decays when looking away |
| `BciForceActivator` | Activated externally by a BCI classifier pipeline via `SetActive(true/false)` |

### Scene Setup

1. Add a `ForceManager` to a GameObject in the scene.
2. Attach either `EyeForceInput` or `HandForceInput` (or both) to the same GameObject.
3. Add `ForceTarget` to any Rigidbody object you want to be movable (or use the `ForceTarget` prefab from `Assets/Prefabs/`).
4. Add a `ForceDwellActivator` or `BciForceActivator` to the same GameObject as `ForceTarget`.

`ForceTarget` components register and unregister themselves with `ForceManager.Instance` automatically via `OnEnable`/`OnDisable` — no manual Inspector assignment required.

### Debug

`ForceManager` renders an on-screen overlay showing the active input source and tracking status. `ForceTarget` draws ring gizmos in the Scene view to visualize the force profile radius. `HandForceInput` draws its ray as a Scene-view gizmo (editor-only, via `OnDrawGizmos`), visible while the game is running.

`DebugManager` (`Scripts/Debug/`) provides a quick runtime testing workflow: configure `PrimingGroup` and `InteractionMode` in the Inspector, then use the **Start Debug** / **Stop Debug** buttons (or Context Menu) to run a single task without going through the full study flow.

### Implementing a BCI Interface

This project does not ship with a BCI hardware integration — the `BciForceActivator` (see [Activation Strategies](#activation-strategies)) is a ready-made hook, but nothing currently drives it. In this project's design, the BCI signal is used purely as an **activation trigger (on/off)**, not for steering: the movement direction still comes from the `EyeForceInput` / `HandForceInput` ray, exactly as with `ForceDwellActivator`. Only the activation decision (does the Force engage or not) is replaced by a BCI classification.

The recommended pipeline for an EEG-based implementation (e.g. with an **OpenBCI** headset) is:

```
OpenBCI (headset)
   │
   ▼
BrainFlow (Python)                    — unified acquisition SDK, streams raw EEG from the board
   │
   ▼
MNE + scikit-learn / pyRiemann        — filtering/epoching, feature extraction, classification
(Filter, CSP, Features, Classifier)
   │
   ▼
pylsl (Lab Streaming Layer)           — publishes the binary activation decision as an LSL stream
   │
   ▼
LSL4Unity                             — Unity package that subscribes to the LSL stream
   │
   ▼
Unity → BciForceActivator.SetActive()
```

**1. `BciForceActivator` (Unity side — already implemented)**

`Assets/Scripts/Force/BciForceActivator.cs` implements `IForceActivator`. Attach it to the same GameObject as `ForceTarget` instead of `ForceDwellActivator`. It exposes:

```csharp
GetComponent<BciForceActivator>().SetActive(true);  // engage the Force
GetComponent<BciForceActivator>().SetActive(false); // release it
```

Everything else in the Force system (ray input, ring strength, movement) works unchanged — only the activation source changes.

**2. Python classification logic (not included — needs to be implemented)**

Run outside Unity, as a separate Python process:

1. **Acquisition** — [BrainFlow](https://brainflow.org/) streams raw EEG from the OpenBCI board through one unified API (works across OpenBCI's Cyton/Ganglion and many other boards).
2. **Preprocessing** — [`mne`](https://mne.tools/) for filtering, artifact handling, and epoching into fixed-length windows.
3. **Feature extraction + classification** — CSP (Common Spatial Patterns) features with either [`scikit-learn`](https://scikit-learn.org/) or [`pyRiemann`](https://pyriemann.readthedocs.io/) (Riemannian-geometry classifiers), suited to motor-imagery or SSVEP paradigms.
4. **Streaming out** — [`pylsl`](https://github.com/labstreaminglayer/liblsl-Python) publishes the classifier's thresholded on/off decision as an LSL outlet, once per classification window.

**3. Connection to Unity — [LSL4Unity](https://github.com/labstreaminglayer/LSL4Unity)**

LSL4Unity is an existing open-source Unity package that subscribes to an LSL stream and exposes incoming samples as C# values/events — no custom networking code needed. Add it to the project, point an LSL inlet component at the stream name published by `pylsl`, and forward each incoming sample to `BciForceActivator.SetActive(...)`:

```csharp
// Unity side — sketch of a receiver bridging an LSL4Unity inlet to BciForceActivator
public class BciLslReceiver : MonoBehaviour
{
    [SerializeField] private BciForceActivator activator;

    // Called by the LSL4Unity inlet component when a new sample arrives.
    public void OnLslSample(float[] sample)
    {
        activator.SetActive(sample[0] > 0.5f);
    }
}
```

Keep the Unity side to a thin receiver that only calls `SetActive` — all acquisition and classification logic stays in the Python process.

## Study Framework

The study framework orchestrates the experiment: it manages conditions, runs task trials, and logs results to CSV.

### Architecture

```
StudyUIController        (experimenter UI — start, next block, live status)
└── StudyManager
    └── BlockRunner      (training + task sequence per block)
        └── TaskBase     (abstract trial loop)
            ├── CatchObjectTask
            ├── HoldPositionTask
            ├── PlaceObjectTask
            └── DebugTask
                └── TrialResult → StudyLogger (CSV output)
```

### Study Conditions

The study uses a mixed design:

- **Priming group** (between-subjects): assigned once per participant.
  - Group A → `Classical_Framed` priming
  - Group B → `BCI_Framed` priming — participants in this group wore an actual BCI headset during the session (see [BCI Hardware](#bci-hardware) below)
- **Interaction mode** (within-subjects): each participant completes all three modes across three blocks.
  - `Hand`, `Eye`, `EyeAndHand`
- **Permutation** (P1–P6): counterbalances the block order across participants.

| Permutation | Block 1 | Block 2 | Block 3 |
|---|---|---|---|
| P1 | Hand | Eye | EyeAndHand |
| P2 | Hand | EyeAndHand | Eye |
| P3 | Eye | Hand | EyeAndHand |
| P4 | Eye | EyeAndHand | Hand |
| P5 | EyeAndHand | Hand | Eye |
| P6 | EyeAndHand | Eye | Hand |

`StartBlock` (B1/B2/B3) and `startTaskIndex` allow resuming mid-study after a crash.

### BCI Hardware

To make the `BCI_Framed` priming condition credible, participants in Group B didn't just hear about a BCI — they wore one. We used the **[Open ExG Headphones](https://openbci.com/community/open-exg-headphones-for-bci-earables-research/)**, an open-source biopotential earable platform built around OpenBCI hardware (Knierim, Puhl, Ivucic & Röddiger, ["OpenBCI + 3D-Printed Headphones = Open ExG Headphones – An Open-Source Research Platform for Biopotential Earable Applications"](https://dl.acm.org/doi/10.1145/3544549.3585875), *CHI EA '23*).

![Open ExG Headphones](images/BCI.jpg)

**What it is:** a set of 3D-printed, headphone-shaped earables, so it looks (and can be worn) like a normal pair of headphones rather than a lab EEG cap. The goal behind the original project was to close two gaps in BCI/earables research: giving researchers *practical, wearable* recording tools, and making the hardware *comfortable enough that people would actually wear it* outside a lab.

**What it measures:** a multimodal biosignal set — EEG (brain activity), EMG (facial muscle activity), ECG (heart activity), and EOG (eye activity). The open-source design supports up to 21 selectable electrode positions (following the standard 10-20 EEG system and the around-the-ear cEEGrid convention), but this study only wired and used 8 electrode measurement points, matching the 8 channels of the Cyton board. Electrode contact is made through a mix of spring-buffered metal pins and flat contact plates, visible in the earcups and headband in the photo above.

**Amplifier:** OpenBCI Cyton — the board actually used for this study. The broader open-source headphone design is also compatible with OpenBCI's Ganglion and Cyton+Daisy boards.

**In this study:** the headset was worn throughout the session by `BCI_Framed`-group participants to physically reinforce the framing — it was not connected to the Force system; nothing in this repository reads data from it. If you want to actually drive `BciForceActivator` from a headset like this, see [Implementing a BCI Interface](#implementing-a-bci-interface) above, which documents a compatible OpenBCI → BrainFlow → classification → Unity pipeline.

Build files, electrode schematics, and assembly instructions for the headset itself are on GitHub: [MKnierim/openbci-headphones](https://github.com/MKnierim/openbci-headphones).

### Study UI

`StudyUIController` provides a Unity UI Toolkit overlay for the experimenter (rendered as a screen-space HUD). It exposes:

- **User ID** — participant identifier written into log file names
- **Priming Group** — A or B (between-subjects assignment)
- **Permutation** — P1–P6 (block order)
- **Start Block / Start Task** — crash-recovery fields to resume mid-study
- **Start** button — enabled only when a User ID is entered and no study is running
- **Next** button — enabled between blocks; advances to the next block when clicked
- A **live status display** showing current block, task name, trial number, interaction mode, and priming group — updated in real time via `StudyStatus`

### Task Components

| Component | Description |
|---|---|
| `TaskBase` | Abstract MonoBehaviour with a coroutine-based trial loop. Subclasses implement `SetupTrial`, `IsTrialComplete`, `CleanupTrial`, and optionally `OnSuccessfulTrial` / `OnUnsuccessfulTrial` / `PopulateTrialResult`. Handles timing and calls `StudyLogger` automatically. |
| `TargetZone` | Visual zone marker; swaps material to `successMaterial` or `failMaterial` after trial outcome. |
| `DebugTask` | Single-trial task for testing the pipeline without a full block. Complete the trial via **Context Menu → Complete Trial Successfully / Unsuccessfully** in the Inspector. |

The three participant-facing tasks:

#### CatchObjectTask

A `ForceTarget` cube is launched on an arc toward the player. Direction and speed are set per trial by `trialSpeeds` (default `{1.5, -1.5, 2.0, -2.0}` m/s, 4 real trials) and `practiceSpeeds` (`{1.0, -1.0}`, 2 practice trials) — the sign of the speed picks the spawn side (left/right). The player must intercept the cube and hold it under control for `requiredHoldSeconds`; the cube's horizontal speed decreases the longer the player charges the Force (a braking effect), making the catch easier once engaged. Colliding with a wall/floor, or releasing the cube early, respawns it on the same arc. The trial ends on a successful hold or on timeout.

![CatchObjectTask](images/task_catch.jpg)

#### HoldPositionTask

A stationary `ForceTarget` cube must be steered into a target zone and held fully inside it for `requiredHoldSeconds` (default 10 s) **continuously** — any exit resets the hold timer to zero and counts as a dropout, so brief overshoots are penalized more than a single sustained hold. The zone shrinks across the 3 real trials (`zoneScalesPerTrial = {1.25, 1, 0.75}`), making precise control progressively more demanding. A half-time audio cue plays once the hold has been maintained for half of `requiredHoldSeconds`.

![HoldPositionTask](images/task_hold.jpg)

#### PlaceObjectTask

The cube spawns to one side of a table obstacle and must be lifted over its edge and placed to rest on a target platform on the other side. A trial succeeds once the cube is fully inside the zone **and** at rest (inferred from a near-zero Rigidbody velocity) for `requiredRestOnTableSeconds`. Spawn distance varies per trial (`{2, -2, 4, -4}` m for real trials, `{3, -3}` m for practice; sign again picks the side), and path efficiency is scored against an ideal two-segment route that detours around the table's near edge rather than a straight line, since the cube physically has to clear the table to reach the zone.

![PlaceObjectTask](images/task_place.jpg)

### Trial Logging

`StudyLogger` is a persistent singleton. Call `StudyLogger.Instance.Initialize(participantId, condition, permutation)` once before the study begins (e.g. from a start screen). It writes a semicolon-delimited CSV to `Application.persistentDataPath` named `<participantId>_<condition>_<timestamp>.csv`.

CSV columns:

```
timestamp ; participant_id ; global_trial ; task ; trial ;
success ; duration_s ; interaction_mode ; priming_condition ; permutation ;
grab_count ; failed_activation_count ; distance_to_target_zone ; total_distance_traveled ;
first_activation_time_s ; task_completion_time_s ; placement_error_horizontal_m ;
time_in_zone_pct ; rmse_position_m ; rmse_position_in_zone_m ; dropout_count ;
cube_speed_m_s ; miss_count ; catch_distance_m ; zone_scale ; zone_position_y ;
initial_distance_to_zone_m ; max_height_m ; rmse_ideal_path_m ;
hand_left_tracked_s ; hand_right_tracked_s ; hand_left_active_s ; hand_right_active_s
```

Task-specific columns are written as the literal string `NULL` when not applicable to the task that produced the row (see `TrialResult.cs` for per-field descriptions and which tasks populate them).

### Raw Frame Logging

Alongside the per-trial CSV, `RawDataLogger` records continuous tracking data at ~30 Hz to a separate `<participantId>_<condition>_<timestamp>_frames.csv` (same directory): head position, per-hand palm positions and rays, eye ray, plane intersections, Force-system state (pivot, displacements, steering vector), and target position/velocity. Recording runs only between `StartTrial()`/`StopTrial()`, which `TaskBase` calls automatically for real (non-practice) trials.

Raw logging is **on by default** and can be disabled via the `loggingEnabled` toggle on the `RawDataLogger` component (or the `LoggingEnabled` property at runtime) when a session doesn't need frame-level data. Writes are buffered and flushed on trial end, application pause, and quit, so no data is lost on crashes or (on standalone headsets) when the app is paused and killed by the OS.

`analysis/visualize_raw.py` replays a frames CSV as an interactive 3D scene (scrub/play through head, rays, and cube trajectories; filter by trial or task).

### Adding a New Task

1. Create a class extending `TaskBase`.
2. Implement the required abstract methods: `TrialCount`, `SetupTrial`, `IsTrialComplete`, `CleanupTrial`.
3. Override `PopulateTrialResult` to fill task-specific fields on `TrialResult` (or extend `TrialResult` and add a matching column to `StudyLogger`).
4. Start the task via `task.RunTask(studyCondition)`.

## Project Structure

```
Assets/
├── Animation/           # Animator controllers
├── Audio/                # Dialog and sound clips
├── Barking_Dog/          # 3D Free Modular Kit environment (not redistributed, see Map / Environment above)
├── Materials/            # Shaders and materials
├── Models/               # 3D models and textures
├── Prefabs/              # Reusable prefabs (ForceTarget, _Level, etc.)
├── Samples/              # XR Hands visualizer sample
├── Scenes/               # Unity scenes (Force_VR.unity, Debug.unity)
├── Scripts/
│   ├── Force/           # Force system (ForceManager, ForceTarget, input providers, activators)
│   ├── Study/           # Study framework (StudyManager, BlockRunner, task definitions)
│   ├── Robot/           # Robot character (Robot, RobotLookAtPlayer)
│   ├── Debug/           # Debug utilities (DebugManager)
│   ├── Editor/          # Custom Inspector scripts (DebugManagerEditor)
│   ├── UI/              # Small UI behaviours (Flicker)
│   └── EyeVisualizer.cs # Debug overlay for eye-gaze ray and hit info
├── Settings/             # Render pipeline and project settings
├── Textures/             # HDR skyboxes and other textures
├── UI/                   # UI Toolkit documents (StudyUI.uxml)
├── UI Toolkit/           # UI Toolkit theme/panel settings
├── XR/                   # XR configurations and input
└── XRI/                  # XR Interaction Toolkit assets
```

## Key Technologies

- **Render Pipeline**: Universal Render Pipeline (URP) v17.5.0
- **XR Support**: OpenXR 1.17.1, XR Management 4.5.4
- **Hand Tracking**: Ultraleap Tracking for finger-level hand gesture recognition

---

## Credits

**Authors**:
- Philipp Kochendörfer
- Pascal Jansen

**Institution**: University of Ulm - Institute of Media Informatics  
**Year**: 2026

**Textures**:
- [HDR Space Sphere Maps](https://www.spacespheremaps.com/) — License: Creative Commons BY 4.0

**Sound Effects**:
- [Spaceship Cockpit Ambience 03](https://freesound.org/s/487414/) by Tim_Verberne — License: Creative Commons 0
- [Portal_Spawn](https://freesound.org/people/BaggoNotes/sounds/720110/) by BaggoNotes — License: Creative Commons 0

**Voice / Dialog**:
- The Robot's spoken instruction and feedback lines (`Assets/Audio/*.mp3`) were generated with [ElevenLabs](https://elevenlabs.io) on a free-tier account. Per ElevenLabs' terms, free-tier generations carry no commercial-use rights and require attribution when published — this project uses them for non-commercial academic research only.
