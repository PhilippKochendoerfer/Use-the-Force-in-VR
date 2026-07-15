using System.Collections;
using UnityEngine;

public enum TalkAnimations
{
    Talking,
    Showing,
    ThumbUp,
}

public class Robot : MonoBehaviour
{
    public static Robot Instance { get; private set; }

    private Animator _animator;

    private AudioSource _audioSource;

    public AudioClip helloClip;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void Start()
    {
        _animator = GetComponent<Animator>();
        _audioSource = GetComponentInChildren<AudioSource>();
    }

    public void Say(AudioClip clip, TalkAnimations animation = TalkAnimations.Talking)
    {
        _audioSource.clip = clip;
        _audioSource.Play();
        StartCoroutine(PlayAnimation(animation, clip.length));
    }

    public IEnumerator SayAndWait(AudioClip clip, TalkAnimations animation = TalkAnimations.Talking)
    {
        Say(clip, animation);
        yield return new WaitForSeconds(clip.length);
    }

    IEnumerator PlayAnimation(TalkAnimations animation, float duration = 1f)
    {
        _animator.SetBool("IsTalking", true);
        _animator.SetTrigger(animation.ToString());

        yield return new WaitForSeconds(duration);

        _animator.SetBool("IsTalking", false);
    }

    
    [ContextMenu("Debug Say")]

    public void DebugSay()
    {
        Say(helloClip, TalkAnimations.Talking);
    }

    [ContextMenu("Debug Say Wait")]

    public void DebugSayWait()
    {
        StartCoroutine(SayAndWait(helloClip, TalkAnimations.Talking));
    }

    [ContextMenu("Debug Show")]
    public void DebugShow()
    {
        Say(helloClip, TalkAnimations.Showing);
    }

    [ContextMenu("Debug Thumb Up")]
    public void DebugThumbUp()
    {
        Say(helloClip, TalkAnimations.ThumbUp);
    }
}