using UnityEngine;

public class DebugTask : TaskBase
{
    [SerializeField] private GameObject forceTargetPrefab;

    private GameObject _currentTarget;

    protected override int TrialCount => 1;

    protected override void SetupTrial(int trialNumber)
    {
        _currentTarget = Instantiate(forceTargetPrefab, transform.position + Vector3.forward, Quaternion.identity);
    }

    protected override void CleanupTrial()
    {
        Debug.Log("Cleaning up trial...");
        if (_currentTarget != null)
        {
            Destroy(_currentTarget);
            _currentTarget = null;
        }
    }

    protected override bool IsTrialComplete() => _isComplete;

    [ContextMenu("Complete Trial Successfully")]
    private void CompleteTrialSuccessfully()
    {
        _isSuccessful = true;
        _isComplete = true;
        Debug.Log("Debug trial marked as successful.");
    }

    [ContextMenu("Complete Trial Unsuccessfully")]
    private void CompleteTrialUnsuccessfully()
    {
        _isSuccessful = false;
        _isComplete = true;
        Debug.Log("Debug trial marked as unsuccessful.");
    }
}
