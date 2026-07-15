using UnityEngine;

/// <summary>
/// Activates the Force via an external BCI (Brain-Computer Interface) trigger.
///
/// The BCI system calls SetActive(true/false) directly.
/// Proximity is ignored — BCI decides entirely when the Force is on.
///
/// Attach to: same GameObject as ForceTarget.
/// Hook up from your BCI pipeline: GetComponent<BciForceActivator>().SetActive(true).
/// </summary>
[AddComponentMenu("Force/BCI Force Activator")]
public class BciForceActivator : MonoBehaviour, IForceActivator
{
    public bool  IsActive { get; private set; }

    /// <summary>
    /// Progress is binary for BCI: 0 when inactive, 1 when active.
    /// Override with a confidence value from the BCI classifier if available.
    /// </summary>
    public float Progress => IsActive ? 1f : 0f;

    /// <summary>Called by the BCI pipeline to toggle the Force on or off.</summary>
    public void SetActive(bool active) => IsActive = active;

    // IForceActivator — BCI ignores proximity, activation is purely external
    public void UpdateActivation(float proximity) { }

    public void Reset() => IsActive = false;
}
