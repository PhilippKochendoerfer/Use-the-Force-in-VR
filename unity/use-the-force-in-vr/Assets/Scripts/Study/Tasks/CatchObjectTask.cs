using System.Collections;
using UnityEngine;

/// <summary>
/// Task C – Catch Object.
///
/// A ForceTarget cube is launched on an arc toward the player, direction and speed set per
/// trial by trialSpeeds/practiceSpeeds (sign selects left/right spawn side). Speed decreases
/// as the player charges the Force (see IsTrialComplete's brakeFactor). The player must
/// intercept and hold it for requiredHoldSeconds.
/// On any collision (wall / floor) or early release the cube respawns.
/// The trial ends on success or timeout.
/// </summary>
public class CatchObjectTask : TaskBase
{
    [SerializeField] private GameObject forceTargetPrefab;

    [Header("Introductions")]
    [SerializeField] private AudioClip taskIntroClip;
    [SerializeField] private AudioClip practiceIntroClip;
    [SerializeField] private AudioClip trialIntroClip;

    [Header("Layout")]
    [Tooltip("Horizontal spawn distance from this transform (metres). Spawn side depends on the current trial's speed sign — see trialSpeeds.")]
    [SerializeField] private float spawnDistance = 4f;

    [Tooltip("Height above this transform at which the cube travels.")]
    [SerializeField] private float spawnHeight = 1.5f;

    [Header("Speed")]
    [Tooltip("Speed for each real trial (m/s). Negative = left, positive = right. Array length drives trial count.")]
    [SerializeField] private float[] trialSpeeds = { 1.5f, -1.5f, 2.0f, -2.0f };

    [Tooltip("Speed for each practice trial (m/s). Negative = left, positive = right. Array length drives practice trial count.")]
    [SerializeField] private float[] practiceSpeeds = { 1.0f, -1.0f };

    [Tooltip("How long the cube must be held to count as a successful catch (s).")]
    [SerializeField] private float requiredHoldSeconds = 1f;

    [Tooltip("How much activation progress slows the cube before catching. 0 = no effect, 1 = stops completely at full charge.")]
    [SerializeField] private float brakingStrength = 0.5f;

    [Tooltip("Upward velocity added at spawn to create an arc (m/s).")]
    [SerializeField] private float launchUpSpeed = 0.8f;

    [Tooltip("Angular velocity (rad/s) around the forward axis applied at spawn for tumble spin.")]
    [SerializeField] private float spinImpulse = 3f;

    [Header("Spawn Cue")]
    [SerializeField] private AudioClip spawnCueClip;
    [SerializeField] private float spawnCueDelay = 0.5f;
    [SerializeField] private float spawnCueDistanceOffset = 1f;
    [SerializeField] private float spawnCueVolume = 0.5f;

    [Header("Feedback")]
    [SerializeField] private float successPauseSeconds = 1f;
    [SerializeField] private float failPauseSeconds = 1.5f;
    [SerializeField] private float respawnDelaySeconds = 1.5f;
    [SerializeField] private Material successMaterial;
    [SerializeField] private Material failMaterial;
    [SerializeField] private Material missMaterial;

    protected override int TrialCount        => trialSpeeds.Length;
    protected override int PracticeTrialCount => practiceSpeeds.Length;

    private WaitForSeconds _waitSuccess;
    private WaitForSeconds _waitFail;

    private GameObject _currentTarget;
    private Rigidbody _rb;
    private ForceTarget _ft;
    private float _holdTimer;
    private float _currentSpeed;
    private float _arcGravity;
    private int _missCount;
    private int _totalGrabCount;
    private float _respawnTimer;
    private bool _fallen;
    private float _lastSpawnTime;

    void Awake()
    {
        _waitSuccess = new WaitForSeconds(successPauseSeconds);
        _waitFail    = new WaitForSeconds(failPauseSeconds);
    }

    protected override IEnumerator ShowTaskIntroduction()
    {
        yield return Robot.Instance.SayAndWait(taskIntroClip);
        yield return new WaitForSeconds(2f);
    }

    protected override IEnumerator ShowPracticeIntroduction()
    {
        yield return Robot.Instance.SayAndWait(practiceIntroClip);
        yield return new WaitForSeconds(2f);
    }

    protected override IEnumerator ShowTrialIntroduction()
    {
        yield return Robot.Instance.SayAndWait(trialIntroClip);
        yield return new WaitForSeconds(2f);
    }

    protected override void SetupTrial(int trialNumber)
    {
        _currentSpeed = _isPracticeTrial ? practiceSpeeds[trialNumber] : trialSpeeds[trialNumber];
        _missCount       = 0;
        _totalGrabCount  = 0;
        StartCoroutine(SpawnCubeWithCue());
    }

    private IEnumerator SpawnCubeWithCue()
    {
        if (spawnCueClip != null)
        {
            Vector3 cuePos = transform.position
                + Vector3.left * ((spawnDistance + spawnCueDistanceOffset) * Mathf.Sign(_currentSpeed))
                + Vector3.up   * spawnHeight;
            AudioSource.PlayClipAtPoint(spawnCueClip, cuePos, spawnCueVolume);
        }
        yield return new WaitForSeconds(spawnCueDelay);
        SpawnCube();
    }

    private void SpawnCube()
    {
        if (_currentTarget != null)
        {
            _totalGrabCount += _ft?.ActivationCount ?? 0;
            Destroy(_currentTarget);
            _currentTarget = null;
        }

        _holdTimer     = 0f;
        _respawnTimer  = -1f;
        _fallen        = false;

        Vector3 spawnPos = transform.position
            + Vector3.left * (spawnDistance * Mathf.Sign(_currentSpeed))
            + Vector3.up   * spawnHeight;

        _currentTarget = Instantiate(forceTargetPrefab, spawnPos, forceTargetPrefab.transform.rotation);
        _lastSpawnTime = Time.time;


        _ft = _currentTarget.GetComponent<ForceTarget>();
        _ft.keepGravityDisabled = true;

        // Scales gravity by horizontal speed / spawnDistance so the launch arc's shape (how much
        // it rises and falls before reaching the player) stays consistent across trial speeds,
        // instead of faster targets producing a flatter arc and slower ones a floatier one.
        _arcGravity = launchUpSpeed * Mathf.Abs(_currentSpeed) / spawnDistance;

        _rb = _currentTarget.GetComponent<Rigidbody>();
        _rb.useGravity      = false;
        _rb.linearVelocity        = new Vector3(_currentSpeed, launchUpSpeed, 0f);
        _rb.angularVelocity = Vector3.forward * (-spinImpulse * Mathf.Sign(_currentSpeed));

        CollisionNotifier notifier = _currentTarget.AddComponent<CollisionNotifier>();
        notifier.CollisionEntered += OnTargetCollision;
    }

    void FixedUpdate()
    {
        if (_fallen || _respawnTimer >= 0f || _rb == null || _ft == null || _ft.IsControlled) return;
        _rb.linearVelocity += Vector3.down * (_arcGravity * Time.fixedDeltaTime);
    }

    private void OnTargetCollision(Collision _)
    {
        if (_isSuccessful) return;
        if (_respawnTimer >= 0f) return;
        RegisterMiss();
    }

    private void RegisterMiss()
    {
        _missCount++;
        SetTargetMaterials(missMaterial);
        _ft.keepGravityDisabled = false;
        _holdTimer = 0f;
        _respawnTimer = respawnDelaySeconds;
    }

    protected override bool IsTrialComplete()
    {
        if (_respawnTimer >= 0f)
        {
            _respawnTimer -= Time.deltaTime;
            if (_respawnTimer <= 0f) { _respawnTimer = -1f; StartCoroutine(SpawnCubeWithCue()); }
            return false;
        }

        if (_ft == null) return false;

        if (!_ft.IsControlled && !_fallen && _ft.ActivatorProgress > 0f)
        {
            float brakeFactor = 1f - _ft.ActivatorProgress * brakingStrength;
            _rb.linearVelocity = new Vector3(_currentSpeed * brakeFactor, _rb.linearVelocity.y, _rb.linearVelocity.z);
        }

        if (_ft.IsControlled)
        {
            _holdTimer += Time.deltaTime;
            if (_holdTimer >= requiredHoldSeconds)
            {
                _isSuccessful = true;
                return true;
            }
        }
        else if (_holdTimer > 0f)
        {
            // Released before hold complete — force gravity on permanently so ForceTarget
            // cannot re-disable it via floatWhenActive, preventing accidental success
            _fallen = true;
            _ft.keepGravityDisabled = true;
            _rb.useGravity = true;
            _holdTimer = 0f;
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
        SetTargetMaterials(successMaterial);
        yield return _waitSuccess;
    }

    protected override IEnumerator OnUnsuccessfulTrial()
    {
        SetTargetMaterials(failMaterial);
        yield return _waitFail;
    }

    private void SetTargetMaterials(Material mat)
    {
        if (_currentTarget == null || mat == null) return;
        Renderer r = _currentTarget.GetComponentInChildren<Renderer>();
        if (r == null) return;
        Material[] mats = r.materials;
        for (int i = 0; i < mats.Length; i++)
            mats[i] = mat;
        r.materials = mats;
    }

    protected override void PopulateTrialResult(TrialResult result)
    {
        result.CubeSpeedMetersPerSecond = _currentSpeed;
        result.MissCount = _missCount;
        if (_ft != null && _ft.FirstActivationTime >= 0f)
        {
            _activationTime = _ft.FirstActivationTime;
            if (_isSuccessful)
                result.CatchDistanceMeters = (_ft.FirstActivationTime - _lastSpawnTime) * Mathf.Abs(_currentSpeed);
        }
        _grabCount = _totalGrabCount + (_ft?.ActivationCount ?? 0);
    }

    protected override void CleanupTrial()
    {
        if (_currentTarget != null)
        {
            Destroy(_currentTarget);
            _currentTarget = null;
        }
        _ft = null;
    }
}
