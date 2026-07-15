using System.Collections;
using UnityEngine;

/// <summary>
/// Trial succeeds once the target has come to rest fully inside the target zone (on the table)
/// for <see cref="requiredRestOnTableSeconds"/>. "At rest" is inferred from Rigidbody velocity
/// rather than a physical rest detector. Path efficiency is scored against an ideal two-segment
/// route that detours around the table's near edge instead of a straight line, since the target
/// must be lifted over the table to reach the zone.
/// </summary>
public class PlaceObjectTask : TaskBase
{
    [SerializeField] private GameObject forceTargetPrefab;
    [SerializeField] private GameObject targetZonePrefab;

    [Header("Introductions")]
    [SerializeField] private AudioClip taskIntroClip;
    [SerializeField] private AudioClip practiceIntroClip;
    [SerializeField] private AudioClip trialIntroClip;

    private GameObject _currentTarget;
    private GameObject _currentTargetZone;

    private Collider _currentTargetCollider;
    private Collider _currentZoneCollider;

    [SerializeField]  private  int[] _distances = { 2, -2, 4, -4 };
    protected override int TrialCount => _distances.Length;

    [SerializeField] private int[] practiceDistance = { 3, -3 };

    protected override int PracticeTrialCount => practiceDistance.Length;

    private TargetZone _zone;
    private Rigidbody _currentTargetRb;
    private ForceTarget _ft;
    private bool _wasInsideZone;
    private float _maxHeight;
    private Vector2 _idealA, _idealC, _idealB;
    private int _currentDistance;
    private float _dwellTimer;

    [SerializeField] private float requiredRestOnTableSeconds = 0.5f;
    [SerializeField] private float onTableVelocityThreshold = 0.01f;

    [Header("Path Efficiency")]
    [Tooltip("Height of the table obstacle's top edge relative to this transform's Y (m).")]
    [SerializeField] private float tableEdgeHeight = 0.9f;
    [Tooltip("X offset of the table's near edge (right side) relative to this transform (m). Half of table width.")]
    [SerializeField] private float tableEdgeX = 0.75f;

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
        _dwellTimer = 0f;
        int distance = _isPracticeTrial ? practiceDistance[trialNumber] : _distances[trialNumber];
        _currentDistance = distance;
        Debug.Log($"Placing target at distance: {distance}");
        _currentTarget = Instantiate(forceTargetPrefab, transform.position + Vector3.up + Vector3.left * distance / 2, forceTargetPrefab.transform.rotation);
        _currentTargetZone = Instantiate(targetZonePrefab, transform.position + Vector3.right * distance / 2 + new Vector3(0, -0.08f, 0), Quaternion.identity);
        _zone = _currentTargetZone.GetComponentInChildren<TargetZone>();
        _currentZoneCollider = _zone.GetComponent<Collider>();
        _currentTargetCollider = _currentTarget.GetComponentInChildren<Collider>();
        _currentTargetRb = _currentTarget.GetComponent<Rigidbody>();
        _ft = _currentTarget.GetComponent<ForceTarget>();
        _wasInsideZone = false;
        _maxHeight = _currentTargetCollider.bounds.center.y;

        // Ideal path polyline (world XY): spawn → table right-top corner → zone center
        _idealA = new Vector2(transform.position.x - _currentDistance / 2f, transform.position.y + 1f);
        _idealC = new Vector2(transform.position.x + tableEdgeX, transform.position.y + tableEdgeHeight);
        _idealB = new Vector2(transform.position.x + _currentDistance / 2f, transform.position.y);
    }

    protected override void CleanupTrial()
    {
        Debug.Log("Cleaning up trial...");
        if (_currentTarget != null)
        {
            Destroy(_currentTarget);
            _currentTarget = null;
            _currentTargetRb = null;
            _ft = null;
        }
        if (_currentTargetZone != null)
        {
            Destroy(_currentTargetZone);
            _currentTargetZone = null;
        }
    }

    protected override bool IsTrialComplete()
    {
        Bounds zoneBounds = _currentZoneCollider.bounds;
        Bounds targetBounds = _currentTargetCollider.bounds;
        Vector3 cubeCenter = targetBounds.center;
        _maxHeight = Mathf.Max(_maxHeight, cubeCenter.y);
        Vector2 cubeXY = new(cubeCenter.x, cubeCenter.y);
        // Ideal path is spawn → table corner → zone (two segments), not a straight line,
        // since the target has to clear the table edge; distance is to whichever segment is closer.
        float idealDist = Mathf.Min(DistanceToSegment(cubeXY, _idealA, _idealC),
                                    DistanceToSegment(cubeXY, _idealC, _idealB));
        _sumSquaredDistIdeal += idealDist * idealDist;
        _framesTotal++;
        bool insideZone = IsFullyInside(targetBounds, zoneBounds);

        // No dedicated "resting" state exists — infer it from near-zero Rigidbody velocity.
        bool onTable = _currentTargetRb.linearVelocity.magnitude < onTableVelocityThreshold;

        if (insideZone != _wasInsideZone)
        {
            if (insideZone) _zone.ShowActive();
            else _zone.ShowDefault();
            _wasInsideZone = insideZone;
        }

        if (insideZone && onTable)
        {
            _dwellTimer += Time.deltaTime;
            if (_dwellTimer >= requiredRestOnTableSeconds)
            {
                _isSuccessful = true;
                return true;
            }
        }
        else
        {
            _dwellTimer = 0f;
        }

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

    protected override void PopulateTrialResult(TrialResult result)
    {
        _grabCount = _ft.ActivationCount;
        _failedActivationCount = _ft.FailedActivationCount;
        result.MaxHeightMeters = _maxHeight;
        result.DistanceToTargetZone = _currentDistance;
        result.TotalDistanceTraveled = _ft.ActiveDistanceTraveled;
        if (_ft.FirstActivationTime >= 0f)
            _activationTime = _ft.FirstActivationTime;

        if (_isSuccessful)
        {
            Vector3 delta = _currentTargetCollider.bounds.center - _currentZoneCollider.bounds.center;
            result.PlacementErrorHorizontalMeters = new Vector2(delta.x, delta.z).magnitude;
        }
    }

    protected override IEnumerator OnUnsuccessfulTrial()
    {
        _zone.ShowFail();
        yield return new WaitForSeconds(1f);
    }
}

