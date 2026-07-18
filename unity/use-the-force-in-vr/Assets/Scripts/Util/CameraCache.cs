using UnityEngine;

/// <summary>
/// Cached reference to the main camera.
///
/// Camera.main is already cached internally by Unity, but every call still crosses into
/// native code and re-validates the tag. The Force hot paths touch it once per frame per
/// component, so holding the reference here keeps that to a single managed null check.
/// The reference re-resolves automatically when the camera is destroyed (scene load).
/// </summary>
public static class CameraCache
{
    private static Camera _main;

    /// <summary>The tagged MainCamera, or null if the scene has none.</summary>
    public static Camera Main
    {
        get
        {
            // Unity's overloaded == also returns true for destroyed objects, so this
            // re-acquires after a scene load without any explicit invalidation hook.
            if (_main == null) _main = Camera.main;
            return _main;
        }
    }
}
