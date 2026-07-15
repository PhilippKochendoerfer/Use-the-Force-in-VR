using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum InteractionCondition { Classical, BCI }
public enum PrimingCondition { Neutral, BCI_Framed, Classical_Framed }

public struct StudyCondition
{
    public InteractionMode interactionMode;
    public PrimingCondition primingCondition;
}

public enum PrimingGroup
{
    A, // non-BCI (Classical_Framed)
    B, // BCI (BCI_Framed)
}

public enum Permutation { P1, P2, P3, P4, P5, P6 }

public enum StartBlock { B1 = 0, B2 = 1, B3 = 2 }

/// <summary>
/// Top-level orchestrator for a study session: resolves a participant's priming/permutation
/// assignment into a concrete block sequence, drives it via <see cref="BlockRunner"/>,
/// and pauses between blocks until the experimenter clicks "Next" in <see cref="StudyUIController"/>.
/// </summary>
[RequireComponent(typeof(BlockRunner))]
public class StudyManager : MonoBehaviour
{
    private BlockRunner _blockRunner;
    private Coroutine _studyCoroutine;
    private bool _proceedRequested;

    public bool IsRunning => _studyCoroutine != null;
    public bool IsWaitingForNext { get; private set; }
    public event System.Action OnStudyFinished;
    public event System.Action OnWaitingForNext;

    static readonly Dictionary<PrimingGroup, PrimingCondition> primingMap = new()
    {
        { PrimingGroup.A, PrimingCondition.Classical_Framed },
        { PrimingGroup.B, PrimingCondition.BCI_Framed },
    };

    // Counterbalances block order across participants — see the Permutation table in README.md.
    static readonly Dictionary<Permutation, InteractionMode[]> permutationMap = new()
    {
        { Permutation.P1, new[] { InteractionMode.Hand, InteractionMode.Eye, InteractionMode.EyeAndHand } },
        { Permutation.P2, new[] { InteractionMode.Hand, InteractionMode.EyeAndHand, InteractionMode.Eye } },
        { Permutation.P3, new[] { InteractionMode.Eye, InteractionMode.Hand, InteractionMode.EyeAndHand } },
        { Permutation.P4, new[] { InteractionMode.Eye, InteractionMode.EyeAndHand, InteractionMode.Hand } },
        { Permutation.P5, new[] { InteractionMode.EyeAndHand, InteractionMode.Hand, InteractionMode.Eye } },
        { Permutation.P6, new[] { InteractionMode.EyeAndHand, InteractionMode.Eye, InteractionMode.Hand } },
    };

    private void Awake()
    {
        _blockRunner = GetComponent<BlockRunner>();
    }

    public void StartStudy(PrimingGroup primingGroup, Permutation permutation, string participantId, StartBlock startBlock = StartBlock.B1, int startTaskIndex = 0)
    {
        if (_studyCoroutine != null) return;
        _studyCoroutine = StartCoroutine(RunStudyAndNotify(primingGroup, permutation, participantId, startBlock, startTaskIndex));
    }

    public void ProceedToNext()
    {
        if (!IsWaitingForNext) return;
        IsWaitingForNext = false;
        _proceedRequested = true;
    }

    private IEnumerator RunStudyAndNotify(PrimingGroup primingGroup, Permutation permutation, string participantId, StartBlock startBlock, int startTaskIndex)
    {
        yield return RunStudy(primingGroup, permutation, participantId, startBlock, startTaskIndex);
        _studyCoroutine = null;
        OnStudyFinished?.Invoke();
    }

    /// <summary>
    /// Runs the three blocks for <paramref name="permutation"/> in order, starting at
    /// <paramref name="startBlock"/>/<paramref name="startTaskIndex"/> so a crashed session can be
    /// resumed mid-study instead of restarting from Block 1. Blocks past the first also wait for
    /// <see cref="ProceedToNext"/> (the UI "Next" button) before continuing.
    /// </summary>
    IEnumerator RunStudy(PrimingGroup primingGroup, Permutation permutation, string participantId, StartBlock startBlock, int startTaskIndex)
    {
        PrimingCondition priming = primingMap[primingGroup];
        InteractionMode[] modes = permutationMap[permutation];
        int startIndex = (int)startBlock;

        StudyLogger.Instance.Initialize(participantId, $"{priming}_{permutation}", permutation);
        if (RawDataLogger.Instance != null) RawDataLogger.Instance.Initialize(participantId, $"{priming}_{permutation}");
        Debug.Log($"Running study: Priming={priming}, Permutation={permutation}, StartBlock={startBlock}");

        for (int i = startIndex; i < modes.Length; i++)
        {
            StudyCondition condition = new()
            {
                interactionMode = modes[i],
                primingCondition = priming,
            };
            StudyStatus.NotifyStartBlock(i + 1, modes.Length, modes[i], primingGroup);
            int taskStart = (i == startIndex) ? startTaskIndex : 0;
            yield return _blockRunner.RunBlock(condition, modes[i], taskStart);

            if (i < modes.Length - 1)
            {
                StudyStatus.NotifyBetweenBlocks();
                _proceedRequested = false;
                IsWaitingForNext = true;
                OnWaitingForNext?.Invoke();
                yield return new WaitUntil(() => _proceedRequested);
            }
        }
    }
}
