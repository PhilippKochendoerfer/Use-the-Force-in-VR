# Quest Trial — Setup Guide

Everything needed to run the study on a standalone Meta Quest headset (on-device, no PC).
Audited against the project state on 2026-07-18. Items marked `[x]` are already done in the repo.

> **Editor:** use **Unity 6000.5.3f1** only. Unity 6.3 cannot open this project — the manifest
> references `com.unity.modules.physicscore2d`, which only exists in 6.5.

---

## 0. Hardware constraint — pick the right headset

The study's **Eye** and **EyeAndHand** conditions require on-device eye tracking:

| Headset | Eye condition | Hand condition |
|---|---|---|
| **Quest Pro** | ✅ (`XR_EXT_eye_gaze_interaction` via Meta's OpenXR runtime) | ✅ |
| Quest 3 / 3S | ❌ no eye-tracking hardware | ✅ |
| Vive Focus Vision / Pico 4 Enterprise | ✅ (vendor OpenXR runtimes) | ✅ |

A Quest 3 can only run a hand-only subset of the study. The rest of this guide assumes **Quest Pro**.

Note: the Quest Pro eye tracker has a different sampling rate and latency than the Vive Pro Eye /
SRanipal used for PCVR sessions — see [§10 Research validity](#10-research-validity) before mixing data.

## 1. Install Android Build Support

Unity Hub → Installs → **6000.5.3f1** → ⚙ → *Add modules* →
**Android Build Support** including **OpenJDK** and **Android SDK & NDK Tools**.

Currently **not installed** (verified 2026-07-18) — nothing Android-related builds until this is done.

## 2. Player Settings (Android)

`Edit > Project Settings > Player > Android tab`:

- [x] **Minimum API Level: 32** — already set in `ProjectSettings.asset` (2026-07-18)
- [ ] **Scripting Backend: IL2CPP** (currently Mono default — Quest requires IL2CPP)
- [ ] **Target Architectures: ARM64 only** (currently ARMv7 — Quest requires ARM64)
- [ ] **Package Name**: still the URP template default
      (`com.UnityTechnologies.com.unity.template.urpblank`) — change to something owned, e.g.
      `de.uniulm.usetheforce`. It becomes part of the on-device data path (§8).
- [x] Graphics APIs: Vulkan first, GLES3 fallback — already correct, leave as is
- Target API Level: `Automatic (highest installed)` — fine, leave as is

## 3. XR Plug-in Management (Android tab)

`Edit > Project Settings > XR Plug-in Management`:

- [ ] Android tab → enable **OpenXR** (currently only the Windows/Standalone tab is configured)
- [ ] OpenXR → Android → **Enabled Interaction Profiles / Features**:
  - **Meta Quest Support** (feature group — also generates most manifest entries)
  - **Eye Gaze Interaction** (same feature the Standalone tab already uses — `EyeForceInput`
    consumes it via `deviceRotation`, no code change needed)
  - **Hand Tracking Subsystem** (from the XR Hands package — `HandForceInput` uses `XRHandSubsystem`)
  - Render Mode: **Multi-view**
  - Optional but recommended: Meta **foveated rendering** feature — the single biggest free GPU win on Quest
- [ ] Keep the Windows/Standalone tab untouched — PCVR setup stays as is

## 4. Permissions (eye + hand tracking are runtime permissions on Quest)

Manifest — the Meta Quest Support feature covers hand tracking; eye tracking usually needs a custom
template (`Assets/Plugins/Android/AndroidManifest.xml`, enable *Custom Main Manifest* in Player
Settings → Publishing Settings):

```xml
<uses-permission android:name="com.oculus.permission.EYE_TRACKING" />
<uses-permission android:name="com.oculus.permission.HAND_TRACKING" />
<uses-feature android:name="oculus.software.eye_tracking" android:required="true" />
<uses-feature android:name="oculus.software.handtracking" android:required="true" />
```

Runtime request (once at startup, before the study can start):

```csharp
#if UNITY_ANDROID
UnityEngine.Android.Permission.RequestUserPermission("com.oculus.permission.EYE_TRACKING");
UnityEngine.Android.Permission.RequestUserPermission("com.oculus.permission.HAND_TRACKING");
#endif
```

**Gate the study start on the permission being granted** — if it's denied, the eye device
enumerates with no valid data and `EyeForceInput` silently falls back / reports not tracking,
which would invalidate the Eye condition without an obvious error.

## 5. Quest quality tier

The current Android default tier (Balanced) is the wrong shape for a mobile tiled GPU:
HDR **on**, MSAA **off**, SSAO **on** — each of those should be the opposite on Quest.

- [ ] Duplicate `Assets/Settings/URP-Performant.asset` (+ its Renderer) → `URP-Quest`
- [ ] On `URP-Quest`: **MSAA 4×** (near-free on Quest and essential for VR clarity), HDR off
      (already off in Performant), no SSAO (Performant's renderer has none), Render Scale 1.0.
      Optional: hard shadows, distance ~15 m, if depth cues matter for the tasks.
- [ ] `Edit > Project Settings > Quality`: add a "Quest" level using `URP-Quest`, set it as the
      **Android** platform default (green checkmark). Leave the Standalone default (High Fidelity)
      untouched so PCVR sessions stay visually identical.

## 6. Asset imports (memory on device)

- [ ] `Assets/Audio/487414__...ambience-03.wav` (15 MB): Load Type **Streaming** — it currently
      decompresses fully into RAM
- [ ] Voice MP3s (30+ clips): Load Type **Compressed In Memory** (all are currently Decompress On Load)
- Textures: capped at 2048 with auto compression (→ ASTC on Android) — acceptable starting point;
  add Android-specific overrides only if on-device profiling shows memory pressure

## 7. Study flow on device — open design item

**The experimenter UI does not work on a headset.** `StudyUIController` is a screen-space HUD with
keyboard input (User ID field) — on Quest there is no monitor and no keyboard. Options, simplest first:

1. **Config file**: read participant ID / group / permutation from a JSON or text file in
   `persistentDataPath` at startup (pushed per participant via `adb push` before the session)
2. **adb launch extras**: pass them as intent extras and read via `UnityPlayerActivity`
3. **World-space UI**: port the study UI to a world-space panel operated in-headset

Also for device builds:

- [ ] `Force_VR.unity` → ForceManager: set `showDebugOverlay` and `showDebugGizmos` to **off**
      (IMGUI draws to a mirror surface that doesn't exist in-headset; cost is gated but nonzero)
- `MouseForceInput` is irrelevant on device — no change needed, it just reports not tracking

## 8. Build, install, retrieve data

One-time headset setup: enable **Developer Mode** via the Meta Horizon phone app, connect USB,
allow the ADB fingerprint prompt on-device.

```bash
# build: File > Build Profiles > Android > Build  →  use-the-force.apk
adb install -r use-the-force.apk
# launch: Quest menu → Library → Unknown Sources

# after the session — CSV retrieval (substitute your package name from §2):
adb shell ls  /sdcard/Android/data/<package.name>/files/
adb pull      /sdcard/Android/data/<package.name>/files/ ./quest-data/
```

Logging behavior on device (already handled in code):

- `StudyLogger` flushes after every trial — crash-safe as-is
- `RawDataLogger` (30 Hz frames CSV) buffers 64 KB and flushes on trial end **and on
  `OnApplicationPause`** — on Android the OS pauses-then-kills apps and `OnApplicationQuit` never
  fires, so headset removal / Guardian break / Home all bound data loss to zero
- `RawDataLogger.loggingEnabled` (Inspector toggle, default **on**) disables per-frame logging
  entirely if a pilot doesn't need it

## 9. On-device smoke test (first build)

- [ ] Both permission dialogs appear on first launch; accept both
- [ ] `EyeVisualizer` overlay: eye device enumerates and source is `deviceRot` (not `headFwd` fallback!)
- [ ] Hands tracked; cube controllable in Hand and Eye modes
- [ ] Complete one `DebugTask` trial; confirm both CSVs exist and `adb pull` works
- [ ] Frame rate: 72/90 Hz sustained — check with the OVR Metrics Tool overlay, or profile via
      Unity Profiler over USB (Development Build + Autoconnect)
- [ ] Only then: tune the quality tier (§5) against real measurements

## 10. Research validity

PCVR (Vive Pro Eye + Ultraleap) and Quest Pro differ in display resolution, anti-aliasing,
lighting (tier differences), eye-tracker sampling rate/latency, and hand-tracking quality.
If data is collected on both platforms, treat **platform as a factor** (or keep every
condition/participant within one platform) — otherwise the priming manipulation is confounded
with visual and tracking fidelity.
