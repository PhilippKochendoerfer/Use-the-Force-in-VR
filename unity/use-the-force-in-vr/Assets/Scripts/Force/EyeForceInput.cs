using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Provides a Force ray from the XR eye-gaze device.
///
/// Gaze source priority:
///   1. deviceRotation  – gaze orientation in world/tracking space
///   2. fixation point  – head-local convergence point → world
///   3. editor/camera-forward fallback (useEditorFallback, default on) – returns true
///   4. not tracking    – returns false
///
/// Attach to: [ForceSystem] (uses Camera.main internally, no specific GO needed).
/// </summary>
[AddComponentMenu("Force/Eye Force Input")]
public class EyeForceInput : MonoBehaviour, IForceInputProvider
{
    [Tooltip("Fall back to camera-forward when no ET device is found. Useful for editor testing.")]
    [SerializeField] private bool useEditorFallback = true;

    [Tooltip("Eye openness below this is treated as closed (only used when the device reports openness data).")]
    [SerializeField, Range(0f, 1f)] private float blinkThreshold = 0.5f;

    [Tooltip("Seconds without a valid gaze signal before tracking is dropped. Short blinks stay under this.")]
    [SerializeField] private float eyeCloseDropDelay = 0.15f;

    [Tooltip("How fast the smoothed gaze direction follows the raw signal. Lower = more smoothing.")]
    [SerializeField] private float smoothingSpeed = 8f;

    public bool IsTracking { get; private set; }

    private Ray _ray;
    private Vector3 _smoothedDir;
    private float _eyeClosedTime;

    static readonly List<InputDevice> s_Reuse = new List<InputDevice>();

    // ── IForceInputProvider ───────────────────────────────────────────────────
    public bool TryGetRay(out Ray ray)
    {
        ray = _ray;
        return IsTracking;
    }

    // ── lifecycle ─────────────────────────────────────────────────────────────
    void OnDisable() => IsTracking = false;

    void Update()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            IsTracking = false;
            return;
        }

        IsTracking = ResolveGaze(cam);
    }

    // ── private ───────────────────────────────────────────────────────────────
    bool ResolveGaze(Camera cam)
    {
        InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking, s_Reuse);

        foreach (var d in s_Reuse)
        {
            bool hasEyes = d.TryGetFeatureValue(CommonUsages.eyesData, out Eyes eyes);

            // If openness data is available and eyes are closed, count as no signal
            if (hasEyes && TryGetOpenAmount(eyes, out float open) && open < blinkThreshold)
            {
                _eyeClosedTime += Time.deltaTime;
                return _eyeClosedTime < eyeCloseDropDelay;
            }

            // Option A: device rotation (world-space gaze direction)
            if (d.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion gazeRot)
                && gazeRot != Quaternion.identity)
            {
                _eyeClosedTime = 0f;
                ApplySmoothing(gazeRot * Vector3.forward, cam.transform.position);
                return true;
            }

            // Option B: fixation point (head-local → world)
            if (hasEyes && eyes.TryGetFixationPoint(out Vector3 fixLocal))
            {
                _eyeClosedTime = 0f;
                Vector3 worldFix = cam.transform.TransformPoint(fixLocal);
                ApplySmoothing((worldFix - cam.transform.position).normalized, cam.transform.position);
                return true;
            }

            // Device found but no valid gaze data — eyes likely closed
            _eyeClosedTime += Time.deltaTime;
            return _eyeClosedTime < eyeCloseDropDelay;
        }

        // Editor fallback: camera forward so the system works without ET hardware
        if (useEditorFallback)
        {
            ApplySmoothing(cam.transform.forward, cam.transform.position);
            return true;
        }

        return false;
    }

    static bool TryGetOpenAmount(Eyes eyes, out float open)
    {
        bool hasLeft  = eyes.TryGetLeftEyeOpenAmount(out float left);
        bool hasRight = eyes.TryGetRightEyeOpenAmount(out float right);
        open = (hasLeft && hasRight) ? (left + right) * 0.5f : (hasLeft ? left : right);
        return hasLeft || hasRight;
    }

    void ApplySmoothing(Vector3 targetDir, Vector3 origin)
    {
        _smoothedDir = _smoothedDir == Vector3.zero
            ? targetDir
            : Vector3.Slerp(_smoothedDir, targetDir, smoothingSpeed * Time.deltaTime);
        _ray = new Ray(origin, _smoothedDir);
    }

    // ── gizmos ────────────────────────────────────────────────────────────────
    void OnDrawGizmos()
    {
        if (!Application.isPlaying || !IsTracking) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawRay(_ray.origin, _ray.direction * 3f);
    }
}
