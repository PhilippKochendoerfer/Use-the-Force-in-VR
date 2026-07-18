using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Debug visualizer for eye gaze tracking via XR InputDevices.
///
/// Gaze source priority:
///   1. deviceRotation  – gaze direction from the ET device pose (world/tracking space)
///   2. fixation point  – convergence point in head-local space → transformed to world
///   3. fallback        – camera forward (editor / no ET)
///
/// Requires:
///   - Quest Pro:  Oculus XR Plugin Settings > Eye Tracking Support = Required/Supported
///                 AND Android manifest permission com.oculus.permission.EYE_TRACKING
///   - OpenXR:     Project Settings > XR > OpenXR Features > "Eye Gaze Interaction" enabled
/// </summary>
[AddComponentMenu("Debug/Eye Visualizer")]
public class EyeVisualizer : MonoBehaviour
{
    [SerializeField] private float     rayLength   = 10f;
    [SerializeField] private LayerMask hitMask     = ~0;
    [SerializeField] private bool      showOverlay = true;

    private string     _etSource  = "none";
    private string     _etDevice  = "–";
    private int        _etCount;
    private Vector3    _origin;
    private Vector3    _dir;
    private bool       _hasHit;
    private RaycastHit _hit;
    private GameObject _marker;

    static readonly List<InputDevice> s_Reuse = new List<InputDevice>();

    void Start()
    {
        _marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _marker.name = "[GazeHit]";
        _marker.transform.localScale = Vector3.one * 0.04f;
        Destroy(_marker.GetComponent<SphereCollider>());
        _marker.GetComponent<Renderer>().material.color = Color.red;
        _marker.SetActive(false);
    }

    void OnDestroy() { if (_marker) Destroy(_marker); }

    void Update()
    {
        ResolveGaze();
        _hasHit = Physics.Raycast(_origin, _dir, out _hit, rayLength, hitMask);
        _marker.SetActive(_hasHit);
        if (_hasHit) _marker.transform.position = _hit.point;
    }

    void ResolveGaze()
    {
        var cam = CameraCache.Main;

        InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking, s_Reuse);
        _etCount = s_Reuse.Count;

        foreach (var d in s_Reuse)
        {
            _etDevice = d.name;

            // --- Option A: device rotation (gaze orientation in tracking/world space) ---
            if (d.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion gazeRot) &&
                gazeRot != Quaternion.identity && cam != null)
            {
                _origin   = cam.transform.position;
                _dir      = gazeRot * Vector3.forward;
                _etSource = "deviceRot";
                return;
            }

            // --- Option B: fixation point (head-local space → world space) ---
            if (d.TryGetFeatureValue(CommonUsages.eyesData, out Eyes eyes) &&
                eyes.TryGetFixationPoint(out Vector3 fixationLocal) &&
                cam != null)
            {
                var worldFixation = cam.transform.TransformPoint(fixationLocal); // local → world
                _origin   = cam.transform.position;
                _dir      = (worldFixation - _origin).normalized;
                _etSource = "fixation";
                return;
            }
        }

        // --- Fallback: head-forward ---
        _etSource = "headFwd";
        if (cam != null) { _origin = cam.transform.position; _dir = cam.transform.forward; }
    }

    void OnDrawGizmos()
    {
        if (!Application.isPlaying) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(_origin, _hasHit ? _hit.point : _origin + _dir * rayLength);
        if (_hasHit) { Gizmos.color = Color.red; Gizmos.DrawSphere(_hit.point, 0.02f); }
    }

    void OnGUI()
    {
        if (!showOverlay) return;

        string status = $"ET devices found: {_etCount}  [{_etDevice}]\n"
                      + $"Source: {_etSource}\n"
                      + (_hasHit ? $"Hit: {_hit.collider.name}  ({_hit.distance:F2} m)" : "No hit");

        GUI.Box(new Rect(10, 10, 300, 62), status);
    }
}
