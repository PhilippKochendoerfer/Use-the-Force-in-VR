using UnityEngine;

/// <summary>
/// Provides a ray (origin + direction) for the Force system.
/// Implement this for Eye or Hand input sources.
/// </summary>
public interface IForceInputProvider
{
    /// <summary>True when the hardware is actively tracked.</summary>
    bool IsTracking { get; }

    /// <summary>
    /// Returns false if the source is unavailable this frame.
    /// ray is always written (default if false).
    /// </summary>
    bool TryGetRay(out Ray ray);
}
