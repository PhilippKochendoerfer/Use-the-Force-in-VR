using System.Collections;
using UnityEngine;

public class DebugManager : MonoBehaviour
{
    public PrimingGroup debugPrimingGroup = PrimingGroup.A;
    public InteractionMode debugInteractionMode = InteractionMode.Mouse;

    [SerializeField] private TaskBase _task;

    static readonly System.Collections.Generic.Dictionary<PrimingGroup, PrimingCondition> primingMap = new()
    {
        { PrimingGroup.A, PrimingCondition.Classical_Framed },
        { PrimingGroup.B, PrimingCondition.BCI_Framed },
    };

    [ContextMenu("Start Debug")]
    public void StartDebug()
    {
        PrimingCondition priming = primingMap[debugPrimingGroup];
        StudyLogger.Instance.Initialize("DEBUG", $"Group{debugPrimingGroup}_{debugInteractionMode}", Permutation.P1);
        Debug.Log($"Starting debug: PrimingGroup={debugPrimingGroup}, InteractionMode={debugInteractionMode}");
        ForceManager.Instance.SetInput(debugInteractionMode);
        StartCoroutine(_task.RunTask(new StudyCondition
        {
            interactionMode = debugInteractionMode,
            primingCondition = priming,
        }));
    }

    [ContextMenu("Stop Debug")]
    public void StopDebug()
    {
        Debug.Log("Stopping debug...");
        _task.StopTask();
    }
}
