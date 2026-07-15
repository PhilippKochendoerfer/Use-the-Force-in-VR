using System.Collections;
using UnityEngine;

/// <summary>
/// Trial succeeds once the target has stayed fully inside a shrinking-per-trial zone for
/// <see cref="requiredHoldSeconds"/> continuously; any exit resets the hold timer and counts
/// as a dropout. Tracks position RMSE both overall and while inside the zone.
/// </summary>
public class HoldPositionTask : TaskBase
{
    [SerializeField] private GameObject forceTargetPrefab;
    [SerializeField] private GameObject targetZonePrefab;

    [Header("Introductions")]
    [SerializeField] private AudioClip taskIntroClip;
    [SerializeField] private AudioClip practiceIntroClip;
    [SerializeField] private AudioClip trialIntroClip;
    [SerializeField] private AudioClip halfTimeCueClip;

    [SerializeField] private float zoneHeight = 1.5f;
    [SerializeField] private float practiceZoneScale = 1.5f;
    [Tooltip("Uniform scale of the target zone for each real trial.")]
    [SerializeField] private float[] zoneScalesPerTrial = { 1.25f, 1f, 0.75f };
    [Tooltip("Continuous in-zone hold time required to succeed (s).")]
    [SerializeField] private float requiredHoldSeconds = 10f;

    protected override int TrialCount => 3;
    protected override int PracticeTrialCount => 1;

    private GameObject _currentTarget;
    private GameObject _currentTargetZone;
    private Collider _currentTargetCollider;
    private Collider _currentZoneCollider;
    private TargetZone _zone;
    private ForceTarget _ft;

    // Per-trial tracking
    private float _initialDistanceToZone;
    private bool _wasInsideZone;
    private int _dropoutCount;
    private int _framesInside;
    private float _sumSquaredDist;
    private float _sumSquaredDistInZone;
    private Vector2 _idealPathStart;
    private Vector2 _idealPathEnd;
    private float _continuousHoldTimer;
    private bool _halfTimeCuePlayed;
    private float _distanceTraveled;
    private Vector3 _lastTargetPosition;

    protected override IEnumerator ShowTaskIntroduction()
    {
        yield return Robot.Instance.SayAndWait(taskIntroClip);
        yield return new WaitForSeconds(2f);
    }

    protected override IEnumerator ShowPracticeIntroduction()
    {
        yield return Robot.Instance.SayAndWait(practiceIntroClip);
    }

    protected override IEnumerator ShowTrialIntroduction()
    {
        yield return Robot.Instance.SayAndWait(trialIntroClip);
    }

    protected override void SetupTrial(int trialNumber)
    {
        _currentTarget = Instantiate(forceTargetPrefab, transform.position, forceTargetPrefab.transform.rotation);
        _currentTargetZone = Instantiate(targetZonePrefab, transform.position + Vector3.up * zoneHeight, Quaternion.identity);
        float scale = _isPracticeTrial ? practiceZoneScale : zoneScalesPerTrial[trialNumber];
        _currentTargetZone.transform.localScale = Vector3.one * scale;
        _zone = _currentTargetZone.GetComponentInChildren<TargetZone>();
        _currentZoneCollider = _zone.GetComponent<Collider>();
        _currentTargetCollider = _currentTarget.GetComponentInChildren<Collider>();
        _ft = _currentTarget.GetComponent<ForceTarget>();

        Vector3 cubeStart = _currentTargetCollider.bounds.center;
        _initialDistanceToZone = Vector3.Distance(cubeStart, _currentZoneCollider.bounds.ClosestPoint(cubeStart));
        _idealPathStart = new Vector2(cubeStart.x, cubeStart.y);
        _idealPathEnd   = new Vector2(_currentZoneCollider.bounds.center.x, _currentZoneCollider.bounds.center.y);

        _wasInsideZone = false;
        _dropoutCount = 0;
        _framesInside = 0;
        _sumSquaredDist = 0f;
        _sumSquaredDistInZone = 0f;
        _continuousHoldTimer = 0f;
        _halfTimeCuePlayed = false;
        _distanceTraveled = 0f;
        _lastTargetPosition = _currentTarget.transform.position;
    }

    protected override void CleanupTrial()
    {
        if (_currentTarget != null) { Destroy(_currentTarget); _currentTarget = null; }
        if (_currentTargetZone != null) { Destroy(_currentTargetZone); _currentTargetZone = null; }
        _ft = null;
    }

    /// <summary>
    /// Per-frame trial evaluation. Accumulates squared-distance-to-zone-center for RMSE (both
    /// overall and in-zone-only), advances a continuous hold timer that resets to zero on any exit
    /// from the zone (so brief excursions cost the full hold, not just the time spent outside),
    /// fires a halfway audio cue once, and counts every inside→outside transition as a dropout.
    /// </summary>
    protected override bool IsTrialComplete()
    {
        Bounds zoneBounds = _currentZoneCollider.bounds;
        Bounds targetBounds = _currentTargetCollider.bounds;
        Vector3 cubeCenter = targetBounds.center;
        Vector3 zoneCenter = zoneBounds.center;
        bool insideZone = IsFullyInside(targetBounds, zoneBounds);

        float dist = Vector3.Distance(cubeCenter, zoneCenter);
        _sumSquaredDist += dist * dist;
        _framesTotal++;
        if (insideZone)
        {
            _framesInside++;
            _sumSquaredDistInZone += dist * dist;
        }
        float idealDist = DistanceToSegment(new Vector2(cubeCenter.x, cubeCenter.y), _idealPathStart, _idealPathEnd);
        _sumSquaredDistIdeal += idealDist * idealDist;

        if (_ft != null && _ft.IsControlled)
            _distanceTraveled += Vector3.Distance(cubeCenter, _lastTargetPosition);
        _lastTargetPosition = cubeCenter;

        // Continuous hold timer: advance inside zone, reset on exit
        if (insideZone)
        {
            _continuousHoldTimer += Time.deltaTime;

            if (!_halfTimeCuePlayed && _continuousHoldTimer >= requiredHoldSeconds / 2f)
            {
                _halfTimeCuePlayed = true;
                if (halfTimeCueClip != null) Robot.Instance.Say(halfTimeCueClip);
            }

            if (_continuousHoldTimer >= requiredHoldSeconds)
            {
                _isSuccessful = true;
                return true;
            }
        }
        else
        {
            _continuousHoldTimer = 0f;
        }

        // Drive zone visuals on entry/exit transitions
        if (insideZone != _wasInsideZone)
        {
            if (insideZone) _zone.ShowActive();
            else            _zone.ShowDefault();
        }

        // Inside → outside transition counts as a dropout
        if (_wasInsideZone && !insideZone)
        {
            _halfTimeCuePlayed = false;
            _distanceTraveled = 0f;
            _lastTargetPosition = cubeCenter;
            _dropoutCount++;
        }
        _wasInsideZone = insideZone;

        if (IsTimeout())
        {
            _isSuccessful = false;
            return true;
        }
        return false;
    }

    protected override IEnumerator OnSuccessfulTrial()
    {
        _zone.ShowSuccess();
        yield return new WaitForSeconds(1f);
    }

    protected override IEnumerator OnUnsuccessfulTrial()
    {
        _zone.ShowFail();
        yield return new WaitForSeconds(1f);
    }

    protected override void PopulateTrialResult(TrialResult result)
    {
        if (_ft != null && _ft.FirstActivationTime >= 0f)
            _activationTime = _ft.FirstActivationTime;
        if (_ft != null)
        {
            _grabCount             = _ft.ActivationCount;
            _failedActivationCount = _ft.FailedActivationCount;
        }
        result.DropoutCount = _dropoutCount;
        result.TimeInZonePercent = _framesTotal > 0
            ? (float)_framesInside / _framesTotal * 100f
            : 0f;
        result.RmsePositionMeters = _framesTotal > 0
            ? Mathf.Sqrt(_sumSquaredDist / _framesTotal)
            : 0f;
        result.RmsePositionInZoneMeters = _framesInside > 0
            ? Mathf.Sqrt(_sumSquaredDistInZone / _framesInside)
            : (float?)null;
        result.TotalDistanceTraveled = _distanceTraveled;
        result.ZoneScale = _currentTargetZone.transform.localScale.x;
        result.ZonePositionY = _currentTargetZone.transform.position.y;
        result.InitialDistanceToZoneMeters = _initialDistanceToZone;
    }
}
