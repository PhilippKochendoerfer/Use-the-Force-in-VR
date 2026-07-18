using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;

/// <summary>
/// Provides a Force ray cast from the estimated shoulder position through the tracked hand palm.
///
/// Uses the XR Hands subsystem (Ultraleap / OpenXR Hand Tracking) directly —
/// no Transform reference needed.
///
/// TryGetPose returns poses in XROrigin session space; we transform to world space
/// via the XROrigin transform before computing the ray.
///
/// Attach to: [ForceSystem] (uses Camera.main and XRHandSubsystem internally, no specific GO needed).
/// </summary>
[AddComponentMenu("Force/Hand Force Input")]
public class HandForceInput : MonoBehaviour, IForceInputProvider
{
    [SerializeField] private Handedness handedness    = Handedness.Right;
    [SerializeField] private XROrigin   xrOrigin;
    [SerializeField] private float      shoulderWidth = 0.2f;  // lateral distance from head centre to shoulder
    [SerializeField] private float      shoulderDrop  = 0.18f; // downward offset from head to shoulder

    public Handedness Handedness        => handedness;
    public bool       IsTracking        { get; private set; }
    public bool       HasPalmPosition   { get; private set; }
    public bool       IsProvidingRay    { get; set; }
    public Vector3    WorldPalmPosition { get; private set; }

    private XRHandSubsystem _subsystem;
    private Ray             _ray;
    private float           _nextOriginRetry;

    // Throttle the scene-wide XROrigin search so a missing reference costs one lookup
    // every few seconds instead of one every frame.
    private const float OriginRetryInterval = 2f;

    static readonly List<XRHandSubsystem> s_Reuse = new List<XRHandSubsystem>();

    // ── IForceInputProvider ───────────────────────────────────────────────────
    public bool TryGetRay(out Ray ray)
    {
        ray = _ray;
        return IsTracking;
    }

    // ── lifecycle ─────────────────────────────────────────────────────────────
    void OnEnable()
    {
        AcquireSubsystem();
    }

    void OnDisable()
    {
        IsTracking      = false;
        HasPalmPosition = false;
        IsProvidingRay  = false;
    }

    void Update()
    {
        HasPalmPosition = false;

        if (_subsystem == null || !_subsystem.running)
        {
            AcquireSubsystem();
            IsTracking = false;
            return;
        }

        XRHand hand = handedness == Handedness.Right
            ? _subsystem.rightHand
            : _subsystem.leftHand;

        if (!hand.isTracked)
        {
            IsTracking = false;
            return;
        }

        XRHandJoint palmJoint = hand.GetJoint(XRHandJointID.Palm);
        if (!palmJoint.TryGetPose(out Pose palmPose))
        {
            IsTracking = false;
            return;
        }

        Camera cam = CameraCache.Main;
        if (cam == null)
        {
            IsTracking = false;
            return;
        }

        if (xrOrigin == null && Time.unscaledTime >= _nextOriginRetry)
        {
            // FindAnyObjectByType: ordering is irrelevant (scene has one XROrigin) and it
            // skips the instance-ID sort that FindFirstObjectByType does.
            xrOrigin = FindAnyObjectByType<XROrigin>();
            _nextOriginRetry = Time.unscaledTime + OriginRetryInterval;
        }

        // TryGetPose returns poses in XROrigin session space — transform to world space
        Vector3 worldPalm = xrOrigin != null
            ? xrOrigin.transform.TransformPoint(palmPose.position)
            : palmPose.position;

        WorldPalmPosition = worldPalm;
        HasPalmPosition   = true;

        float   lateralSign = handedness == Handedness.Right ? 1f : -1f;
        Vector3 origin      = cam.transform.position
                            + cam.transform.right * (lateralSign * shoulderWidth)
                            + Vector3.down * shoulderDrop;
        Vector3 direction = (worldPalm - origin).normalized;

        _ray       = new Ray(origin, direction);
        IsTracking = true;
    }

    // ── helpers ───────────────────────────────────────────────────────────────
    void AcquireSubsystem()
    {
        SubsystemManager.GetSubsystems(s_Reuse);
        _subsystem = s_Reuse.Count > 0 ? s_Reuse[0] : null;
    }

    // ── editor gizmos ─────────────────────────────────────────────────────────
    void OnDrawGizmos()
    {
        if (!Application.isPlaying || !IsTracking) return;
        Gizmos.color = Color.green;
        Gizmos.DrawRay(_ray.origin, _ray.direction * 4f);
    }
}
