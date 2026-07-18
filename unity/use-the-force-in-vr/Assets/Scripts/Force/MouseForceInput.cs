using UnityEngine;

/// <summary>
/// Provides a Force ray cast from the Main Camera through the current mouse position.
///
/// Useful as a desktop fallback when no HMD is available.
/// The ray is always considered tracked while the component is active.
///
/// Attach to: [ForceSystem] alongside ForceManager.
/// </summary>
[AddComponentMenu("Force/Mouse Force Input")]
public class MouseForceInput : MonoBehaviour, IForceInputProvider
{
    public bool IsTracking { get; private set; }

    private Ray _ray;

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
        Camera cam = CameraCache.Main;
        if (cam == null)
        {
            IsTracking = false;
            return;
        }

        // Normalize to [0,1] viewport space — robust against DPI scaling and VR resolution mismatches.
        Vector2 vp = new(Input.mousePosition.x / Screen.width, Input.mousePosition.y / Screen.height);

        // Ignore when mouse is outside the Game View
        if (vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f)
        {
            IsTracking = false;
            return;
        }

        _ray       = cam.ViewportPointToRay(vp);
        IsTracking = true;
    }

    // ── gizmos ────────────────────────────────────────────────────────────────
    void OnDrawGizmos()
    {
        if (!Application.isPlaying || !IsTracking) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawRay(_ray.origin, _ray.direction * 5f);
    }
}
