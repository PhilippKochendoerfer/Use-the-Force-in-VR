/// <summary>
/// Decides when the Force is "unlocked" and can move an object.
/// Implement this for Dwell Time or BCI triggers.
/// Put the implementing MonoBehaviour on the same GO as ForceTarget.
/// </summary>
public interface IForceActivator
{
    /// <summary>True once the activation condition is fulfilled.</summary>
    bool IsActive { get; }

    /// <summary>0–1 progress toward activation (used for UI feedback).</summary>
    float Progress { get; }

    /// <summary>
    /// Called every frame by ForceTarget with the current proximity (0–1).
    /// Proximity = 0 means the ray missed or is below threshold.
    /// </summary>
    void UpdateActivation(float proximity);

    /// <summary>Resets internal state (e.g. when switching objects).</summary>
    void Reset();
}
