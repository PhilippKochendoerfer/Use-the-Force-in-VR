using UnityEngine;

public class StudyStatus : MonoBehaviour
{
    public static StudyStatus Instance { get; private set; }

    public int Block { get; private set; }
    public int TotalBlocks { get; private set; }
    public string TaskName { get; private set; }
    public int Trial { get; private set; }
    public bool IsPractice { get; private set; }
    public InteractionMode InteractionMode { get; private set; }
    public PrimingGroup PrimingGroup { get; private set; }
    public bool ShowCondition { get; private set; }

    public event System.Action OnChanged;

    void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
    }

    public static void NotifyStartBlock(int block, int totalBlocks, InteractionMode mode, PrimingGroup primingGroup)
    {
        if (Instance != null) Instance.StartBlock(block, totalBlocks, mode, primingGroup);
    }
    public static void NotifyTask(string taskName)  { if (Instance != null) Instance.SetTask(taskName); }
    public static void NotifyTrial(int trial, bool isPractice) { if (Instance != null) Instance.SetTrial(trial, isPractice); }
    public static void NotifyBetweenBlocks()        { if (Instance != null) Instance.SetBetweenBlocks(); }

    public void StartBlock(int block, int totalBlocks, InteractionMode mode, PrimingGroup primingGroup)
    {
        Block = block;
        TotalBlocks = totalBlocks;
        InteractionMode = mode;
        PrimingGroup = primingGroup;
        ShowCondition = true;
        TaskName = "";
        Trial = 0;
        IsPractice = false;
        OnChanged?.Invoke();
    }

    public void SetTask(string taskName)
    {
        TaskName = taskName;
        Trial = 0;
        IsPractice = false;
        OnChanged?.Invoke();
    }

    public void SetTrial(int trial, bool isPractice)
    {
        Trial = trial;
        IsPractice = isPractice;
        OnChanged?.Invoke();
    }

    public void SetBetweenBlocks()
    {
        ShowCondition = false;
        TaskName = "";
        Trial = 0;
        IsPractice = false;
        OnChanged?.Invoke();
    }
}
