using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class StudyUIController : MonoBehaviour
{
    [SerializeField] private StudyManager _studyManager;

    private TextField _userIdField;
    private EnumField _primingGroupField;
    private EnumField _permutationField;
    private EnumField _startBlockField;
    private IntegerField _startTaskField;
    private Button _startButton;
    private Button _nextButton;

    private Label _blockLabel;
    private Label _taskLabel;
    private Label _trialLabel;
    private VisualElement _conditionRow;
    private Label _conditionLabel;

    private void Start()
    {
        var root = GetComponent<UIDocument>().rootVisualElement;

        _userIdField     = root.Q<TextField>("UserID");
        _primingGroupField = root.Q<EnumField>("PrimingGroup");
        _permutationField  = root.Q<EnumField>("Permutation");
        _startBlockField   = root.Q<EnumField>("StartBlock");
        _startTaskField    = root.Q<IntegerField>("StartTask");
        _startButton     = root.Q<Button>("Start");
        _nextButton      = root.Q<Button>("Next");

        _blockLabel    = root.Q<Label>("Block");
        _taskLabel     = root.Q<Label>("Task");
        _trialLabel    = root.Q<Label>("Trial");
        _conditionRow  = root.Q<VisualElement>("ConditionRow");
        _conditionLabel = root.Q<Label>("Condition");

        _userIdField.RegisterValueChangedCallback(_ => UpdateButtons());
        _startButton.clicked += OnStartClicked;
        _nextButton.clicked  += OnNextClicked;
        _studyManager.OnStudyFinished  += UpdateButtons;
        _studyManager.OnWaitingForNext += UpdateButtons;
        StudyStatus.Instance.OnChanged += RefreshStatus;

        UpdateButtons();
        RefreshStatus();
    }

    private void OnDisable()
    {
        _startButton.clicked -= OnStartClicked;
        _nextButton.clicked  -= OnNextClicked;
        _studyManager.OnStudyFinished  -= UpdateButtons;
        _studyManager.OnWaitingForNext -= UpdateButtons;
        StudyStatus.Instance.OnChanged -= RefreshStatus;
    }

    private void OnStartClicked()
    {
        _studyManager.StartStudy(
            (PrimingGroup)_primingGroupField.value,
            (Permutation)_permutationField.value,
            _userIdField.value,
            (StartBlock)_startBlockField.value,
            Mathf.Max(0, _startTaskField.value)
        );
        UpdateButtons();
    }

    private void OnNextClicked()
    {
        _studyManager.ProceedToNext();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool hasUserId = !string.IsNullOrWhiteSpace(_userIdField.value);
        bool isRunning = _studyManager.IsRunning;
        bool isWaiting = _studyManager.IsWaitingForNext;

        _startButton.SetEnabled(hasUserId && !isRunning);
        _nextButton.SetEnabled(isWaiting);
    }

    private void RefreshStatus()
    {
        _blockLabel.text = StudyStatus.Instance.Block > 0
            ? $"Block {StudyStatus.Instance.Block} / {StudyStatus.Instance.TotalBlocks}"
            : "";

        _taskLabel.text = StudyStatus.Instance.TaskName;

        if (string.IsNullOrEmpty(StudyStatus.Instance.TaskName))
            _trialLabel.text = "";
        else if (StudyStatus.Instance.IsPractice)
            _trialLabel.text = $"Practice {StudyStatus.Instance.Trial + 1}";
        else
            _trialLabel.text = $"Trial {StudyStatus.Instance.Trial + 1}";

        bool showCondition = StudyStatus.Instance.ShowCondition && StudyStatus.Instance.Block > 0;
        _conditionRow.style.display = showCondition ? DisplayStyle.Flex : DisplayStyle.None;

        if (showCondition)
            _conditionLabel.text = $"{StudyStatus.Instance.InteractionMode}  |  Group {StudyStatus.Instance.PrimingGroup}";
    }
}
