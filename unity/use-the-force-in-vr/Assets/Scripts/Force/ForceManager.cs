using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

/// <summary>
/// Central coordinator for the Force system.
///
/// Finds EyeForceInput, HandForceInput, and MouseForceInput components automatically
/// on the same GameObject (no manual wiring needed).
///
/// Scene setup:
///   1. Create [ForceSystem] GameObject.
///   2. Add ForceManager + EyeForceInput + HandForceInput (Right) [+ HandForceInput (Left)] [+ MouseForceInput].
///   3. Pick InputMode (Eye / Hand / Mouse).
///
/// ForceTargets register/unregister themselves automatically via OnEnable/OnDisable.
///
/// Both hands: add two HandForceInput components (Handedness = Left / Right).
///   → ForceManager uses whichever hand is currently tracked.
/// Mouse: desktop fallback when no HMD is available.
/// </summary>
[AddComponentMenu("Force/Force Manager")]

public enum InteractionMode { Eye, Hand, Mouse, EyeAndHand }

/// <summary>
/// Controls how ForceTargets interpret input and apply movement.
/// Free              – normal mode: objects move toward the ray hit point on their plane.
/// TrainingUpOnly    – only the upward component of the steering direction drives movement.
/// TrainingLeftOnly  – only the leftward component drives movement.
/// TrainingRightOnly – only the rightward component drives movement.
/// </summary>
public enum MovementMode { Free, TrainingUpOnly, TrainingLeftOnly, TrainingRightOnly }

public class ForceManager : MonoBehaviour
{


    public static ForceManager Instance { get; private set; }



    [Header("Input")]
    [SerializeField] private InteractionMode inputMode = InteractionMode.Eye;

    [Header("Force Mode")]
    [Tooltip("Free = normal interaction. TrainingUpOnly = objects only move upward when triggered.")]
    [SerializeField] private MovementMode forceMode = MovementMode.Free;

    [Header("Debug")]
    public bool showForcePoint   = true;
    public bool showDebugOverlay = true;
    public bool showDebugGizmos  = true;

    private readonly List<ForceTarget> _targets = new();

    // ── auto-resolved from same GO ────────────────────────────────────────────
    private EyeForceInput    _eyeInput;
    private HandForceInput[] _handInputs;
    private MouseForceInput  _mouseInput;

    // pre-allocated buffers — support up to 8 simultaneous rays (2 hands + eye + mouse + headroom)
    private readonly Ray[]  _rayBuffer            = new Ray[8];
    private readonly bool[] _rayUsesGrabOffset     = new bool[8];

    // ── public API ────────────────────────────────────────────────────────────
    public InteractionMode CurrentInputMode
    {
        get => inputMode;
        set => inputMode = value;
    }

    public void SetInput(InteractionMode mode) => inputMode = mode;
    public void UseEye()        => inputMode = InteractionMode.Eye;
    public void UseHand()       => inputMode = InteractionMode.Hand;
    public void UseMouse()      => inputMode = InteractionMode.Mouse;
    public void UseEyeAndHand() => inputMode = InteractionMode.EyeAndHand;

    public MovementMode CurrentMovementMode
    {
        get => forceMode;
        set => forceMode = value;
    }

    public void SetMovementMode(MovementMode mode) => forceMode = mode;
    public void UseFreeModeMode() => forceMode = MovementMode.Free;

    // ── lifecycle ─────────────────────────────────────────────────────────────
    void Awake()
    {
        _eyeInput = GetComponent<EyeForceInput>();
        _handInputs = GetComponents<HandForceInput>();
        _mouseInput = GetComponent<MouseForceInput>();

        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[ForceManager] Multiple instances detected! There should only be one ForceManager in the scene.", this);
            Destroy(this);
            return;
        }
        Instance = this;
        if (_eyeInput == null && inputMode == InteractionMode.Eye)
            Debug.LogWarning("[ForceManager] No EyeForceInput found on this GameObject.", this);
        if (_handInputs.Length == 0 && inputMode == InteractionMode.Hand)
            Debug.LogWarning("[ForceManager] No HandForceInput found on this GameObject.", this);
        if (_mouseInput == null && inputMode == InteractionMode.Mouse)
            Debug.LogWarning("[ForceManager] No MouseForceInput found on this GameObject.", this);

    }

    public IReadOnlyList<ForceTarget> Targets => _targets;

    public HandForceInput LeftHand  => System.Array.Find(_handInputs, h => h != null && h.Handedness == Handedness.Left);
    public HandForceInput RightHand => System.Array.Find(_handInputs, h => h != null && h.Handedness == Handedness.Right);

    public void Register(ForceTarget t)   { if (!_targets.Contains(t)) _targets.Add(t); }
    public void Unregister(ForceTarget t) { _targets.Remove(t); }

    void Update()
    {
        int rayCount = CollectActiveRays(_rayBuffer, _rayUsesGrabOffset);

        foreach (var target in _targets)
            target.Tick(_rayBuffer, _rayUsesGrabOffset, rayCount, forceMode, inputMode);
    }

    // ── private ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Fills <paramref name="buffer"/> and <paramref name="usesGrabOffset"/> with all currently
    /// tracked rays for the active input mode.
    /// usesGrabOffset[i] is true for inputs that lock in a spatial grab offset on activation
    /// (Hand, Mouse). Eye rays always pivot on the object center, so they are false.
    /// Returns the number of rays written.
    /// </summary>
    int CollectActiveRays(Ray[] buffer, bool[] usesGrabOffset)
    {
        int count = 0;

        foreach (var hand in _handInputs)
            if (hand != null) hand.IsProvidingRay = false;

        switch (inputMode)
        {
            case InteractionMode.Eye:
                if (_eyeInput != null && _eyeInput.TryGetRay(out Ray eyeRay))
                { buffer[count] = eyeRay; usesGrabOffset[count++] = false; }
                break;

            case InteractionMode.Mouse:
                if (_mouseInput != null && _mouseInput.TryGetRay(out Ray mouseRay))
                { buffer[count] = mouseRay; usesGrabOffset[count++] = true; }
                break;

            case InteractionMode.Hand:
                foreach (var hand in _handInputs)
                    if (hand != null && hand.TryGetRay(out Ray handRay) && count < buffer.Length)
                    { buffer[count] = handRay; usesGrabOffset[count++] = true; hand.IsProvidingRay = true; }
                break;

            case InteractionMode.EyeAndHand:
                if (_eyeInput != null && _eyeInput.TryGetRay(out Ray eyeAndHandEyeRay))
                { buffer[count] = eyeAndHandEyeRay; usesGrabOffset[count++] = false; }
                foreach (var hand in _handInputs)
                    if (hand != null && hand.TryGetRay(out Ray eyeAndHandHandRay) && count < buffer.Length)
                    { buffer[count] = eyeAndHandHandRay; usesGrabOffset[count++] = true; hand.IsProvidingRay = true; }
                break;
        }

        return count;
    }

    // ── debug overlay ─────────────────────────────────────────────────────────
    void OnGUI()
    {
        // Respect the debug toggle and only do work on the repaint pass — OnGUI fires
        // several times per frame (layout + repaint + input events), and IMGUI ships in
        // player builds, so an always-on overlay is a real per-frame cost.
        if (!showDebugOverlay || Event.current.type != EventType.Repaint) return;

        string status;

        if (inputMode == InteractionMode.Eye)
        {
            status = _eyeInput != null && _eyeInput.IsTracking ? "OK" : "not tracking";
        }
        else if (inputMode == InteractionMode.Mouse)
        {
            status = _mouseInput != null && _mouseInput.IsTracking ? "OK" : "not tracking";
        }
        else if (inputMode == InteractionMode.EyeAndHand)
        {
            int tracked = 0;
            foreach (var h in _handInputs)
                if (h != null && h.IsTracking) tracked++;
            string eyeStatus = _eyeInput != null && _eyeInput.IsTracking ? "eye OK" : "eye off";
            status = $"{eyeStatus}, {tracked} hand(s)";
        }
        else
        {
            int tracked = 0;
            foreach (var h in _handInputs)
                if (h != null && h.IsTracking) tracked++;
            status = tracked > 0 ? $"{tracked} hand(s) tracked" : "not tracking";
        }

        GUI.Box(new Rect(10, 10, 220, 40), $"Force input: {inputMode}  [{status}]");
    }
}
