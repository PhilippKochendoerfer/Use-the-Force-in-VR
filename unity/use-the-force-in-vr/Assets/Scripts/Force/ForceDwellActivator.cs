using UnityEngine;

/// <summary>
/// Activates the Force after the user aims at the object for a set duration.
///
/// - Progress fills while proximity > dwellThreshold.
/// - Decays when the user looks away.
/// - Once fully charged, IsActive = true until the user looks away completely.
///
/// Attach to: same GameObject as ForceTarget.
/// </summary>
[AddComponentMenu("Force/Force Dwell Activator")]
public class ForceDwellActivator : MonoBehaviour, IForceActivator
{
    [Tooltip("Seconds of continuous aim required before progress starts filling. Prevents accidental activation from brief hovers.")]
    [SerializeField] private float preDelay = 0.2f;

    [Tooltip("Seconds of continuous aim required to activate the Force (after preDelay).")]
    [SerializeField] private float dwellDuration = 1.5f;

    [Tooltip("Minimum proximity to accumulate dwell progress. Tune together with ForceTarget's ring radius/falloff, which determine proximity.")]
    [SerializeField] private float dwellThreshold = 0.1f;

    [Tooltip("How fast progress decays per second when aim drops below threshold.")]
    [SerializeField] private float decaySpeed = 1.5f;

    public bool  IsActive             { get; private set; }
    public float Progress             { get; private set; }
    /// <summary>Charge attempts that reached Progress > 0 but decayed back to 0 without activating.</summary>
    public int   FailedActivationCount { get; private set; }

    private float _preDelayAccum;
    private bool  _chargingWithoutActivation;

    public void UpdateActivation(float proximity)
    {
        if (proximity > dwellThreshold)
        {
            // dead zone: must stay in range for preDelay before progress starts
            if (_preDelayAccum < preDelay)
            {
                _preDelayAccum += Time.deltaTime;
                return;
            }

            Progress += Time.deltaTime / dwellDuration;
            if (Progress >= 1f)
            {
                Progress = 1f;
                IsActive = true;
                _chargingWithoutActivation = false;
            }
            else if (!IsActive)
            {
                _chargingWithoutActivation = true;
            }
        }
        else
        {
            Progress -= Time.deltaTime * decaySpeed;
            Progress  = Mathf.Clamp01(Progress);

            if (Progress <= 0f)
            {
                _preDelayAccum = 0f; // only reset pre-delay when fully deactivated
                if (_chargingWithoutActivation) FailedActivationCount++;
                IsActive = false;
                _chargingWithoutActivation = false;
            }
        }
    }

    public void Reset()
    {
        Progress       = 0f;
        IsActive       = false;
        _preDelayAccum = 0f;
    }
}
