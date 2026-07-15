using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Runs a single block: the scripted training sequence (once, before the first task of the block)
/// followed by each configured <see cref="TaskBase"/> in order. Training and task transitions are
/// narrated by the <see cref="Robot"/> via audio clips and mirrored on <see cref="HoloDisplay"/>.
/// </summary>
public class BlockRunner : MonoBehaviour
{
    [SerializeField] private TaskBase[] _tasks;

    [Header("Training")]
    [Tooltip("Prefab with a ForceTarget component to spawn during training.")]
    [SerializeField] private GameObject _trainingTargetPrefab;

    [Header("Training Zones")]
    [SerializeField] private GameObject _trainingZonePrefab;

    [Tooltip("Distance from the object's start position to place each directional zone marker.")]
    [SerializeField] private float _trainingZoneDistance = 0.3f;

    [Tooltip("Local scale applied to the spawned zone. Detection radius = scale * 0.5.")]
    [SerializeField] private float _trainingZoneScale = 0.15f;

    [Tooltip("Seconds the success color stays visible before the zone is destroyed.")]
    [SerializeField] private float _zoneSuccessPause = 0.6f;

    [Header("Training Audio")]
    [SerializeField] private AudioClip _trainingIntroductionAudio;
    [SerializeField] private AudioClip _trainingGoodAudio;
    [SerializeField] private AudioClip _trainingInstructionUpAudio;
    [SerializeField] private AudioClip _trainingInstructionLeftAudio;
    [SerializeField] private AudioClip _trainingInstructionRightAudio;
    [SerializeField] private AudioClip _trainingInstructionFreeAudio;

    [Header("Interaction Mode Instructions")]
    [SerializeField] private AudioClip _handInstructionAudio;
    [SerializeField] private AudioClip _eyeInstructionAudio;
    [SerializeField] private AudioClip _eyeAndHandInstructionAudio;

    [Header("HoloDisplay – Mode")]
    [SerializeField] private string _handModeText;
    [SerializeField] private string _eyeModeText;
    [SerializeField] private string _eyeAndHandModeText;

    [Header("HoloDisplay – Direction")]
    [SerializeField] private string _trainingUpText;
    [SerializeField] private string _trainingLeftText;
    [SerializeField] private string _trainingRightText;
    [SerializeField] private string _trainingFreeText;

    [Header("Session")]
    [SerializeField] private AudioClip _welcomeAudio;
    [SerializeField] private AudioClip _thankYouAudio;

    [Header("Task Transitions")]
    [SerializeField] private AudioClip _firstTaskIntroAudio;
    [SerializeField] private AudioClip _nextTaskAudio;

    public IEnumerator RunBlock(StudyCondition condition, InteractionMode mode, int startTaskIndex = 0)
    {
        yield return SayIfNotNull(_welcomeAudio);
        yield return new WaitForSeconds(1f);

        if (startTaskIndex == 0)
        {
            StudyStatus.NotifyTask("Training");
            ForceManager.Instance.UseFreeModeMode();
            DateTime trainingStart = DateTime.Now;
            yield return RunTraining(mode);
            if (StudyLogger.Instance != null) StudyLogger.Instance.LogTrial(new TrialResult
            {
                TaskName         = "Training",
                TrialNumber      = 1,
                IsSuccessful     = true,
                StartTime        = trainingStart,
                DurationSeconds  = (float)(DateTime.Now - trainingStart).TotalSeconds,
                InteractionMode  = mode,
                PrimingCondition = condition.primingCondition,
            });
            ForceManager.Instance.UseFreeModeMode();
        }

        int firstTask = startTaskIndex > 0 ? startTaskIndex - 1 : 0;
        for (int i = firstTask; i < _tasks.Length; i++)
        {
            AudioClip transition = i == 0 ? _firstTaskIntroAudio : _nextTaskAudio;
            yield return Robot.Instance.SayAndWait(transition);
            yield return new WaitForSeconds(1f);
            yield return _tasks[i].RunTask(condition);
        }

        yield return SayIfNotNull(_thankYouAudio);
    }

    /// <summary>
    /// Scripted training curriculum for one block: two directional rounds each for up, left, and
    /// right (so the participant learns to isolate each movement axis), followed by a free-control
    /// test with both a left and a right target active simultaneously. A single training target is
    /// spawned once and respawned at the start position between rounds.
    /// </summary>
    IEnumerator RunTraining(InteractionMode mode)
    {
        switch (mode)
        {
            case InteractionMode.Hand:       ForceManager.Instance.UseHand();       break;
            case InteractionMode.EyeAndHand: ForceManager.Instance.UseEyeAndHand(); break;
            default:                         ForceManager.Instance.UseEye();        break;
        }

        AudioClip modeInstruction = mode switch
        {
            InteractionMode.Hand       => _handInstructionAudio,
            InteractionMode.EyeAndHand => _eyeAndHandInstructionAudio,
            _                          => _eyeInstructionAudio,
        };

        string modeText = mode switch
        {
            InteractionMode.Hand       => _handModeText,
            InteractionMode.EyeAndHand => _eyeAndHandModeText,
            _                          => _eyeModeText,
        };

        Vector3 startPos = transform.position;
        var (obj, target) = SpawnTrainingTarget(forceOff: true);

        yield return SayIfNotNull(_trainingIntroductionAudio);

        yield return SayIfNotNull(_trainingInstructionUpAudio);
        yield return SayIfNotNull(modeInstruction);
        HoloDisplay.Show($"{modeText}\n{_trainingUpText}");
        yield return RunDirectionalRound(target, MovementMode.TrainingUpOnly, startPos);
        (obj, target) = RespawnTrainingTarget(obj);
        yield return SayIfNotNull(_trainingGoodAudio);
        yield return RunDirectionalRound(target, MovementMode.TrainingUpOnly, startPos);
        (obj, target) = RespawnTrainingTarget(obj);
        HoloDisplay.Hide();

        yield return SayIfNotNull(_trainingInstructionLeftAudio);
        yield return SayIfNotNull(modeInstruction);
        HoloDisplay.Show($"{modeText}\n{_trainingLeftText}");
        yield return RunDirectionalRound(target, MovementMode.TrainingLeftOnly, startPos);
        (obj, target) = RespawnTrainingTarget(obj);
        yield return SayIfNotNull(_trainingGoodAudio);
        yield return RunDirectionalRound(target, MovementMode.TrainingLeftOnly, startPos);
        (obj, target) = RespawnTrainingTarget(obj);
        HoloDisplay.Hide();

        yield return SayIfNotNull(_trainingInstructionRightAudio);
        yield return SayIfNotNull(modeInstruction);
        HoloDisplay.Show($"{modeText}\n{_trainingRightText}");
        yield return RunDirectionalRound(target, MovementMode.TrainingRightOnly, startPos);
        (obj, target) = RespawnTrainingTarget(obj);
        yield return SayIfNotNull(_trainingGoodAudio);
        yield return RunDirectionalRound(target, MovementMode.TrainingRightOnly, startPos);
        (obj, target) = RespawnTrainingTarget(obj);
        HoloDisplay.Hide();


        yield return SayIfNotNull(_trainingInstructionFreeAudio);
        yield return SayIfNotNull(modeInstruction);
        HoloDisplay.Show($"{modeText}\n{_trainingFreeText}");
        yield return RunFreeControlTest(target, startPos);
        HoloDisplay.Hide();
        Destroy(obj);
    }

    /// <summary>
    /// One training round: spawns a single zone marker offset from the start position along
    /// <paramref name="direction"/>'s axis, and waits until the target's collider touches it.
    /// Movement itself is free (<see cref="ForceManager.UseFreeModeMode"/>) — only the zone's
    /// position varies per direction, guiding the participant to steer that way without
    /// restricting the actual movement axis.
    /// </summary>
    IEnumerator RunDirectionalRound(ForceTarget target, MovementMode direction, Vector3 startPos)
    {
        ForceManager.Instance.UseFreeModeMode();
        target.enabled = true;

        Vector3    axis           = TrainingAxis(direction);
        GameObject zone           = SpawnZoneMarker(startPos + axis * _trainingZoneDistance + Vector3.up * 0.25f);
        TargetZone tz             = zone.GetComponentInChildren<TargetZone>();
        Collider   zoneCollider   = zone.GetComponentInChildren<Collider>();
        Collider   targetCollider = target.GetComponentInChildren<Collider>();

        yield return WaitForZoneTouch(targetCollider, zoneCollider, tz);
        yield return new WaitForSeconds(_zoneSuccessPause);
        Destroy(zone);
    }

    /// <summary>
    /// Final training step: spawns a left and a right zone marker simultaneously (free movement,
    /// no axis restriction) and waits until the target has touched both, in either order.
    /// </summary>
    IEnumerator RunFreeControlTest(ForceTarget target, Vector3 startPos)
    {
        ForceManager.Instance.UseFreeModeMode();
        target.enabled = true;

        Collider targetCollider = target.GetComponentInChildren<Collider>();

        GameObject goLeft  = SpawnZoneMarker(startPos + (Vector3.up + Vector3.left).normalized  * _trainingZoneDistance + Vector3.up * 0.25f);
        GameObject goRight = SpawnZoneMarker(startPos + (Vector3.up + Vector3.right).normalized * _trainingZoneDistance + Vector3.up * 0.25f);
        TargetZone tzLeft  = goLeft.GetComponentInChildren<TargetZone>();
        TargetZone tzRight = goRight.GetComponentInChildren<TargetZone>();
        Collider   colLeft  = goLeft.GetComponentInChildren<Collider>();
        Collider   colRight = goRight.GetComponentInChildren<Collider>();
        if (tzLeft  != null) tzLeft.ShowDefault();
        if (tzRight != null) tzRight.ShowDefault();

        yield return null; // wait one frame for collider bounds to initialize

        bool leftDone = false, rightDone = false;

        while (!leftDone || !rightDone)
        {
            Bounds tb = targetCollider.bounds;

            if (!leftDone && colLeft != null && tb.Intersects(colLeft.bounds))
            {
                leftDone = true;
                if (tzLeft != null) tzLeft.ShowSuccess();
            }

            if (!rightDone && colRight != null && tb.Intersects(colRight.bounds))
            {
                rightDone = true;
                if (tzRight != null) tzRight.ShowSuccess();
            }

            yield return null;
        }

        yield return new WaitForSeconds(_zoneSuccessPause);
        Destroy(goLeft);
        Destroy(goRight);
    }

    (GameObject obj, ForceTarget target) SpawnTrainingTarget(bool forceOff)
    {
        GameObject  obj    = Instantiate(_trainingTargetPrefab, transform.position,
                                         _trainingTargetPrefab.transform.rotation);
        ForceTarget target = obj.GetComponent<ForceTarget>();
        if (forceOff) target.enabled = false;
        return (obj, target);
    }

    (GameObject, ForceTarget) RespawnTrainingTarget(GameObject old)
    {
        Destroy(old);
        return SpawnTrainingTarget(forceOff: true);
    }

    IEnumerator WaitForZoneTouch(Collider targetCollider, Collider zoneCollider, TargetZone zone)
    {
        if (zone != null) zone.ShowDefault();
        while (zoneCollider == null || !targetCollider.bounds.Intersects(zoneCollider.bounds))
            yield return null;
        if (zone != null) zone.ShowSuccess();
    }

    GameObject SpawnZoneMarker(Vector3 position)
    {
        var go = Instantiate(_trainingZonePrefab, position, Quaternion.identity);
        go.transform.localScale = Vector3.one * _trainingZoneScale;
        return go;
    }

    static Vector3 TrainingAxis(MovementMode direction) => direction switch
    {
        MovementMode.TrainingLeftOnly  => Vector3.left,
        MovementMode.TrainingRightOnly => Vector3.right,
        _                              => Vector3.up,
    };

    static IEnumerator SayIfNotNull(AudioClip clip)
    {
        if (clip != null) yield return Robot.Instance.SayAndWait(clip);
    }
}
