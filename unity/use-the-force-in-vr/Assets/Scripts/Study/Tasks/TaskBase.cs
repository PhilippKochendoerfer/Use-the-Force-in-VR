using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Abstract base for a study task: an optional block of practice trials followed by
/// <see cref="TrialCount"/> scored trials. Drives the per-trial loop (setup → wait for
/// <see cref="IsTrialComplete"/> → success/failure callback → log → cleanup), accumulates
/// hand-tracking metrics each frame, and builds/logs a <see cref="TrialResult"/> per real trial.
/// Subclasses implement the abstract hooks to define what a trial looks like.
/// </summary>
public abstract class TaskBase : MonoBehaviour
{
    protected bool _isComplete = false;
    protected bool _isSuccessful = false;
    protected bool _isPracticeTrial = false;
    protected float _activationTime = -1f;
    protected int?  _grabCount;
    protected int?  _failedActivationCount;
    protected float _sumSquaredDistIdeal;
    protected int   _framesTotal;
    protected float _leftHandTrackedSeconds;
    protected float _rightHandTrackedSeconds;
    protected float _leftHandActiveSeconds;
    protected float _rightHandActiveSeconds;

    protected abstract int TrialCount { get; }
    protected virtual int PracticeTrialCount => 0;

    public string instructionText;

    [SerializeField] protected float trialDurationSeconds = float.MaxValue;

    protected float _trialStartTime;
    protected float _trialEndTime;
    private DateTime _trialStartDateTime;
    private StudyCondition _studyCondition;

    protected bool IsTimeout() => Time.time - _trialStartTime >= trialDurationSeconds;

    /// <summary>Returns true when <paramref name="inner"/> is fully contained within <paramref name="outer"/>.</summary>
    protected static bool IsFullyInside(Bounds inner, Bounds outer) =>
        outer.Contains(inner.min) && outer.Contains(inner.max);

    /// <summary>Shortest distance from point <paramref name="p"/> to segment <paramref name="a"/>–<paramref name="b"/>.</summary>
    protected static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float sqLen = ab.sqrMagnitude;
        if (sqLen < 1e-10f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / sqLen);
        return Vector2.Distance(p, a + t * ab);
    }

    public void StopTask()
    {
        StopAllCoroutines();
        Debug.Log($"{GetType().Name} stopped.");
    }

    /// <summary>
    /// Runs the full task: introduction → practice trials (if any, not logged) → trial
    /// introduction → the real, logged trials. Per-trial accumulators (<see cref="_activationTime"/>,
    /// <see cref="_grabCount"/>, hand-tracking seconds, etc.) are reset at the start of each real
    /// trial; practice trials reuse the same <see cref="RunTrial"/> path but are excluded from logging.
    /// </summary>
    public IEnumerator RunTask(StudyCondition condition)
    {
        Debug.Log($"Starting {GetType().Name}...");
        _studyCondition = condition;
        StudyStatus.NotifyTask(GetType().Name.Replace("Task", ""));
        yield return ShowTaskIntroduction();

        if (PracticeTrialCount > 0)
        {
            yield return ShowPracticeIntroduction();
            _isPracticeTrial = true;
            HoloDisplay.Show(instructionText);
            for (int trial = 0; trial < PracticeTrialCount; trial++)
            {
                StudyStatus.NotifyTrial(trial, isPractice: true);
                _isComplete = false;
                _isSuccessful = false;
                _trialStartTime = Time.time;
                _trialStartDateTime = DateTime.Now;
                SetupTrial(trial);
                yield return RunTrial(trial);
                Debug.Log($"Practice trial {trial} completed with success: {_isSuccessful}");
            }
            HoloDisplay.Hide();
            _isPracticeTrial = false;
        }

        yield return ShowTrialIntroduction();

        HoloDisplay.Show(instructionText);
        for (int trial = 0; trial < TrialCount; trial++)
        {
            StudyStatus.NotifyTrial(trial, isPractice: false);
            _isComplete = false;
            _isSuccessful = false;
            _activationTime = -1f;
            _grabCount = null;
            _failedActivationCount = null;
            _sumSquaredDistIdeal = 0f;
            _framesTotal = 0;
            _leftHandTrackedSeconds  = 0f;
            _rightHandTrackedSeconds = 0f;
            _leftHandActiveSeconds   = 0f;
            _rightHandActiveSeconds  = 0f;
            _trialStartTime = Time.time;
            _trialStartDateTime = DateTime.Now;
            SetupTrial(trial);
            yield return RunTrial(trial);
            Debug.Log($"Trial {trial} completed with success: {_isSuccessful}");
        }
        HoloDisplay.Hide();
        Debug.Log($"All {GetType().Name} trials completed!");
    }

    private IEnumerator RunTrial(int trialNumber)
    {
        if (!_isPracticeTrial && StudyLogger.Instance != null)
            RawDataLogger.Instance?.StartTrial(GetType().Name.Replace("Task", ""),
                                               StudyLogger.Instance.NextGlobalTrialIndex,
                                               _studyCondition.interactionMode);
        while (!IsTrialComplete())
        {
            AccumulateHandTime(Time.deltaTime);
            yield return null;
        }
        _trialEndTime = Time.time;
        if (_isSuccessful)
        {
            Debug.Log($"Trial {trialNumber} successful!");
            yield return OnSuccessfulTrial();
        }
        else
        {
            Debug.Log($"Trial {trialNumber} unsuccessful.");
            yield return OnUnsuccessfulTrial();
        }
        RawDataLogger.Instance?.StopTrial();
        LogTrial(trialNumber);
        CleanupTrial();
    }

    private void LogTrial(int trialNumber)
    {
        if (_isPracticeTrial) return;
        if (StudyLogger.Instance == null) return;

        var result = new TrialResult
        {
            TaskName = GetType().Name.Replace("Task", ""),
            TrialNumber = trialNumber + 1,
            IsSuccessful = _isSuccessful,
            StartTime = _trialStartDateTime,
            DurationSeconds = _trialEndTime - _trialStartTime,
            InteractionMode = _studyCondition.interactionMode,
            PrimingCondition = _studyCondition.primingCondition,
        };

        PopulateTrialResult(result);
        if (_activationTime >= 0f)
        {
            result.FirstActivationTimeSeconds = _activationTime - _trialStartTime;
            result.TaskCompletionTimeSeconds  = _trialEndTime  - _activationTime;
        }
        result.GrabCount               = _grabCount;
        result.FailedActivationCount   = _failedActivationCount;
        result.RmseIdealPathMeters     = _framesTotal > 0
            ? Mathf.Sqrt(_sumSquaredDistIdeal / _framesTotal)
            : (float?)null;
        result.LeftHandTrackedSeconds  = _leftHandTrackedSeconds;
        result.RightHandTrackedSeconds = _rightHandTrackedSeconds;
        result.LeftHandActiveSeconds   = _leftHandActiveSeconds;
        result.RightHandActiveSeconds  = _rightHandActiveSeconds;
        StudyLogger.Instance.LogTrial(result);
    }

    /// <summary>
    /// Adds <paramref name="dt"/> to this trial's hand-tracking totals. "Tracked" means the hand is
    /// merely visible to the sensor; "active" (below) means it is additionally the hand currently
    /// steering the Force target — the two are logged separately to distinguish idle presence from
    /// actual engagement.
    /// </summary>
    private void AccumulateHandTime(float dt)
    {
        if (_isPracticeTrial || ForceManager.Instance == null) return;

        var left  = ForceManager.Instance.LeftHand;
        var right = ForceManager.Instance.RightHand;

        if (left  != null && left.IsTracking)  _leftHandTrackedSeconds  += dt;
        if (right != null && right.IsTracking) _rightHandTrackedSeconds += dt;

        var targets = ForceManager.Instance.Targets;
        if (targets.Count > 0)
        {
            var target = targets[0];
            // "Engaged" = charging or driving the Force, not just aiming at it.
            bool forceEngaged = target.ActivatorProgress > 0f || target.IsControlled;
            if (forceEngaged)
            {
                if (left  != null && left.IsProvidingRay)  _leftHandActiveSeconds  += dt;
                if (right != null && right.IsProvidingRay) _rightHandActiveSeconds += dt;
            }
        }
    }

    /// <summary>
    /// Override to add task-specific fields to the trial result before it is logged.
    /// </summary>
    protected virtual void PopulateTrialResult(TrialResult result) { }

    protected virtual IEnumerator ShowTaskIntroduction() { yield break; }
    protected virtual IEnumerator ShowPracticeIntroduction() { yield break; }
    protected virtual IEnumerator ShowTrialIntroduction() { yield break; }

    protected abstract void SetupTrial(int trialNumber);
    protected virtual IEnumerator OnSuccessfulTrial() { yield break; }
    protected virtual IEnumerator OnUnsuccessfulTrial() { yield break; }

    protected abstract void CleanupTrial();
    protected abstract bool IsTrialComplete();
}
