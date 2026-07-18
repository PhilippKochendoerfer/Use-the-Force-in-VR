using UnityEngine;

/// <summary>
/// Rigidbody object attracted toward the point where the Force ray hits the plane.
///
/// Standard mode — ring strength profile:
///   dist = 0            → weak (inner falloff)
///   dist = ringRadius   → MAXIMUM
///   dist > ringRadius   → falls off (outer falloff)
///
/// Relative Control mode:
///   1. Ray hits within ringRadius + ringFalloff of the object (the "catch" radius,
///      scaled by handRingScale for hand/mouse rays)                → activator charges
///   2. On activation: referencePoint is locked in
///   3. Object moves in the direction/magnitude the ray
///      has drifted from referencePoint (max at ringRadius + ringFalloff)
///   4. Activator decays once the ray leaves ringRadius + ringFalloff from BOTH
///      referencePoint and the object center; leaving just the referencePoint zone
///      while still within the center zone re-anchors referencePoint instead of decaying
///
/// Rigidbody Inspector:
///   Drag: 2–4  |  Use Gravity: true  |  Freeze Rotation: XYZ
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[AddComponentMenu("Force/Force Target")]
public class ForceTarget : MonoBehaviour
{
    [Header("Force Zone")]
    [Tooltip("Distance from object where force is strongest.")]
    [SerializeField] private float ringRadius  = 0.5f;

    [Tooltip("Width of the influence zone on each side of the ring.")]
    [SerializeField] private float ringFalloff = 0.5f;

    [Tooltip("Multiplier applied to ringRadius and ringFalloff for Hand (and Mouse) input. Larger zone compensates for less precise pointing.")]
    [SerializeField] private float handRingScale = 2f;

    [Header("Movement")]
    [Tooltip("Max speed the object reaches at full strength.")]
    [SerializeField] private float maxSpeed       = .5f;

    [Tooltip("How quickly velocity responds. Higher = snappier, no oscillation.")]
    [SerializeField] private float responsiveness = 2f;

    [Tooltip("Disable gravity while Force is active so the object floats.")]
    [SerializeField] private bool floatWhenActive = true;

    [Tooltip("Seconds gravity stays disabled after force deactivates. Prevents drops from brief tracking glitches.")]
    [SerializeField] private float gravityGracePeriod = 0.3f;

    [Tooltip("Upward velocity (m/s) added as an impulse on the first frame of activation. 0 = disabled.")]
    [SerializeField] private float activationImpulse = 0.3f;

    [Header("Movement Plane")]
    [Tooltip("Object slides on this plane. (0,0,1) = XY plane.")]
    [SerializeField] private Vector3 planeNormal = Vector3.forward;

    [Header("Relative Control")]
    [Tooltip("When enabled, activation uses the outer ring edge as catch radius; movement is relative to the locked activation point. " +
             "Ring profile (ringRadius / ringFalloff) then applies from the reference point outward.")]
    [SerializeField] private bool  useRelativeControl = false;

    [Header("Wobble")]
    [Tooltip("Max rotation angle (degrees) at full charge. 0 = disabled.")]
    [SerializeField] private float wobbleAngle      = 1f;

    [Tooltip("Oscillations per second of the sinusoidal wobble. Keep this close to 1-2 for smooth tracking.")]
    [SerializeField] private float wobbleFrequency  = 1.5f;

    [Tooltip("How fast the wobble fades in/out on activation transitions.")]
    [SerializeField] private float wobbleBlendSpeed = 10f;

    [Tooltip("Power curve applied to wobble amplitude. >1 = subtle until near full charge; <1 = strong even at low charge.")]
    [SerializeField] private float wobbleExponent = 2f;

    [Header("Debug")]
    [SerializeField] private bool bypassActivator  = false;

    bool ShowDebugOverlay => ForceManager.Instance != null && ForceManager.Instance.showDebugOverlay;
    bool ShowForcePoint   => ForceManager.Instance != null && ForceManager.Instance.showForcePoint;
    bool ShowDebugGizmos  => ForceManager.Instance != null && ForceManager.Instance.showDebugGizmos;
    [Tooltip("When true, gravity is never re-enabled by this component (e.g. for a launched projectile).")]
    [SerializeField] public bool keepGravityDisabled = false;

    // ── runtime ───────────────────────────────────────────────────────────────
    private Rigidbody       _rb;
    private IForceActivator _activator;
    private Vector3         _startPosition;
    private GameObject      _forcePointMarker;
    private GameObject      _handPointMarker;
    private GameObject      _eyePointMarker;
    private GameObject      _handPivotMarker;

    private Vector3      _targetVelocity;
    private bool         _isActive;
    private Vector3      _lastPosition;
    private MovementMode    _currentMode;
    private InteractionMode _currentInputMode;
    private Quaternion   _startRotation;
    private float        _wobbleBlend;
    private float        _wobblePhase;
    private float        _lastWobbleAngle;
    private float        _singleInputWobble;
    private bool         _coldStart = true;
    private bool         _activationImpulsePending;

    // debug positions (set each frame, independent of ShowForcePoint)
    private Vector3 _dbgHandPoint, _dbgEyePoint, _dbgPivot, _dbgSteerPoint;
    private bool    _dbgHasHand, _dbgHasEye, _dbgHasPivot, _dbgHasSteer;

    // relative control state
    private bool    _wasActive;
    private Vector3 _referencePoint;  // world-space; reassigned only while _isActive, frozen otherwise
    private Vector3 _referenceOffset; // offset from object position at activation (planar, fixed)

    private float _lastAnyRayTime = -1f;

    public float CurrentStrength        { get; private set; }
    public float ActivatorProgress      => _activator?.Progress ?? 0f;
    public bool  ForceIsActive          => _activator?.IsActive ?? false;
    /// <summary>True when force is actually driving the object (activator + strength, or bypass).</summary>
    public bool  IsControlled           => _isActive;
    /// <summary>Total distance traveled while actively controlled. Reset on Start.</summary>
    public float ActiveDistanceTraveled { get; private set; }
    /// <summary>Time.time of the first frame force became active. -1 if never activated. Reset on Start.</summary>
    public float FirstActivationTime    { get; private set; }
    /// <summary>Number of inactive→active transitions. Reset on Start.</summary>
    public int   ActivationCount        { get; private set; }
    /// <summary>Charge attempts that reached Progress > 0 but decayed to 0 without activating. Requires ForceDwellActivator.</summary>
    public int   FailedActivationCount  => (_activator as ForceDwellActivator)?.FailedActivationCount ?? 0;
    /// <summary>Current Rigidbody velocity in world space.</summary>
    public Vector3 Velocity             => _rb != null ? _rb.linearVelocity : Vector3.zero;

    // ── raw logging data (world coordinates, updated every Tick) ─────────────
    public bool    HasHandRay        { get; private set; }
    public bool    HasEyeRay         { get; private set; }
    public Ray     LastHandRay       { get; private set; }
    public Ray     LastEyeRay        { get; private set; }
    public bool    HasHandData       => _dbgHasHand;
    public bool    HasEyeData        => _dbgHasEye;
    public bool    HasPivotData      => _dbgHasPivot;
    public bool    HasSteerData      => _dbgHasSteer;
    public Vector3 HandPoint         => _dbgHandPoint;
    public Vector3 EyePoint          => _dbgEyePoint;
    public Vector3 PivotPoint        => _dbgPivot;
    public Vector3 SteerPoint        => _dbgSteerPoint;
    public Vector3 HandDisplacement  { get; private set; }
    public Vector3 EyeDisplacement   { get; private set; }
    public Vector3 SteeringVector    { get; private set; }

    // ── lifecycle ─────────────────────────────────────────────────────────────
    void Awake()
    {
        _rb            = GetComponent<Rigidbody>();
        _activator     = GetComponent<IForceActivator>();
        _startPosition = transform.position;
        _lastPosition  = transform.position;
        if (_activator == null)
            Debug.LogWarning($"[ForceTarget] No IForceActivator on {name}.", this);
    }

    void OnEnable()  => ForceManager.Instance?.Register(this);
    void OnDisable() => ForceManager.Instance?.Unregister(this);

    void Start()
    {
        ActiveDistanceTraveled  = 0f;
        FirstActivationTime     = -1f;
        ActivationCount         = 0;
        _wasActive              = false;
        _startRotation          = transform.rotation;

        // OnEnable may have fired before ForceManager.Awake set Instance; retry here.
        if (ForceManager.Instance != null) ForceManager.Instance.Register(this);

        // Markers are debug-only visuals created lazily (see EnsureMarkers). In a normal
        // build with ShowForcePoint off, no marker GameObjects/materials are ever allocated.
    }

    // Debug marker spheres are created on first use only. Each is 1 GameObject + Renderer +
    // instanced Material, so building them per target unconditionally is pure release overhead.
    bool _markersBuilt;
    void EnsureMarkers()
    {
        if (_markersBuilt) return;
        _markersBuilt = true;
        _forcePointMarker = MakeMarker("[ForcePoint]",   new Color(1f,  0.4f, 0f),  0.05f);
        _handPointMarker  = MakeMarker("[HandPoint]",    new Color(0.2f,0.4f, 1f),  0.05f);
        _eyePointMarker   = MakeMarker("[EyePoint]",     new Color(0f,  0.9f, 0.9f),0.05f);
        _handPivotMarker  = MakeMarker("[HandPivot]",    new Color(1f,  0.9f, 0f),  0.07f);
    }

    void OnDestroy()
    {
        if (_forcePointMarker) Destroy(_forcePointMarker);
        if (_handPointMarker)  Destroy(_handPointMarker);
        if (_eyePointMarker)   Destroy(_eyePointMarker);
        if (_handPivotMarker)  Destroy(_handPivotMarker);
    }

    GameObject MakeMarker(string markerName, Color color, float size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = markerName;
        go.transform.localScale = Vector3.one * size;
        Destroy(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.material.color = color;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.SetActive(false);
        return go;
    }

    // ── called by ForceManager every frame (registered via OnEnable/OnDisable) ─
    public void Tick(Ray[] rays, bool[] usesGrabOffset, int rayCount, MovementMode mode, InteractionMode inputMode)
    {
        _currentMode      = mode;
        _currentInputMode = inputMode;
        CurrentStrength = 0f;
        _isActive       = false;
        _targetVelocity = Vector3.zero;

        _dbgHasHand = _dbgHasEye = _dbgHasPivot = _dbgHasSteer = false;
        HandDisplacement = EyeDisplacement = SteeringVector = Vector3.zero;
        HasHandRay = HasEyeRay = false;
        for (int i = 0; i < rayCount; i++)
        {
            if ( usesGrabOffset[i] && !HasHandRay) { LastHandRay = rays[i]; HasHandRay = true; }
            if (!usesGrabOffset[i] && !HasEyeRay)  { LastEyeRay  = rays[i]; HasEyeRay  = true; }
        }

        if (ShowForcePoint) EnsureMarkers();

        if (_forcePointMarker) _forcePointMarker.SetActive(false);
        if (_handPointMarker)  _handPointMarker.SetActive(false);
        if (_eyePointMarker)   _eyePointMarker.SetActive(false);
        if (_handPivotMarker)  _handPivotMarker.SetActive(false);

        if (rayCount == 0)
        {
            _activator?.UpdateActivation(0f);
            _wasActive = false;
            return;
        }

        if (inputMode == InteractionMode.EyeAndHand)
        {
            TickEyeAndHand(rays, usesGrabOffset, rayCount, mode);
            return;
        }

        // Pick the ray whose plane-intersection is nearest to its respective pivot
        Ray ray = SelectBestRay(rays, usesGrabOffset, rayCount, out bool bestUsesGrabOffset);

        Vector3 n = planeNormal.normalized;
        if (Vector3.Dot(ray.direction, n) > 0f) n = -n;

        if (!new Plane(n, transform.position).Raycast(ray, out float enter))
        {
            _activator?.UpdateActivation(0f);
            _wasActive = false;
            return;
        }

        Vector3 forcePoint = ray.GetPoint(enter);

        if (bestUsesGrabOffset)
        {
            _dbgHandPoint = forcePoint; _dbgHasHand = true;
            Vector3 pivot = _wasActive ? _referencePoint : transform.position;
            _dbgPivot = pivot; _dbgHasPivot = true;
            if (_handPointMarker) { _handPointMarker.transform.position = forcePoint; _handPointMarker.SetActive(ShowForcePoint); }
            if (_handPivotMarker) { _handPivotMarker.transform.position = pivot;      _handPivotMarker.SetActive(ShowForcePoint); }
        }
        else
        {
            _dbgEyePoint = forcePoint; _dbgHasEye = true;
            if (_eyePointMarker) { _eyePointMarker.transform.position = forcePoint; _eyePointMarker.SetActive(ShowForcePoint); }
        }

        if (useRelativeControl)
            TickRelative(forcePoint, mode, bestUsesGrabOffset);
        else
            TickStandard(forcePoint, mode);

        if (!_wasActive && _isActive)
        {
            ActivationCount++;
            if (_coldStart) _activationImpulsePending = true;
            _coldStart = false;
        }
        if (!_isActive && ActivatorProgress <= 0f) _coldStart = true;
        _wasActive = _isActive;
    }

    void TickEyeAndHand(Ray[] rays, bool[] usesGrabOffset, int rayCount, MovementMode mode)
    {
        Vector3 n = planeNormal.normalized;
        bool hasHand = false, hasEye = false;
        Vector3 handPoint = default, eyePoint = default;

        for (int i = 0; i < rayCount; i++)
        {
            Vector3 ni = n;
            if (Vector3.Dot(rays[i].direction, ni) > 0f) ni = -ni;
            if (!new Plane(ni, transform.position).Raycast(rays[i], out float enter)) continue;
            Vector3 pt = rays[i].GetPoint(enter);

            if (usesGrabOffset[i] && !hasHand) { handPoint = pt; hasHand = true; }
            if (!usesGrabOffset[i] && !hasEye) { eyePoint  = pt; hasEye  = true; }
        }

        Vector3 steerPoint = (hasHand && hasEye) ? (handPoint + eyePoint) * 0.5f
                           :  hasHand            ? handPoint
                           :                       eyePoint;

        if (!hasHand && !hasEye)
        {
            _activator?.UpdateActivation(0f);
            _singleInputWobble = 0f;
            _wasActive = false;
            return;
        }

        Vector3 handPivot = _wasActive ? _referencePoint : transform.position;

        _dbgHandPoint  = handPoint;  _dbgHasHand  = hasHand;
        _dbgEyePoint   = eyePoint;   _dbgHasEye   = hasEye;
        _dbgPivot      = handPivot;  _dbgHasPivot = true;
        _dbgSteerPoint = steerPoint; _dbgHasSteer = true;

        if (_forcePointMarker) { _forcePointMarker.transform.position = steerPoint;  _forcePointMarker.SetActive(ShowForcePoint); }
        if (_handPointMarker)  { _handPointMarker.transform.position  = handPoint;   _handPointMarker.SetActive(ShowForcePoint && hasHand); }
        if (_eyePointMarker)   { _eyePointMarker.transform.position   = eyePoint;    _eyePointMarker.SetActive(ShowForcePoint && hasEye); }
        if (_handPivotMarker)  { _handPivotMarker.transform.position  = handPivot;   _handPivotMarker.SetActive(ShowForcePoint); }

        HandDisplacement = hasHand ? Vector3.ProjectOnPlane(handPoint - transform.position, planeNormal) : Vector3.zero;
        EyeDisplacement  = hasEye  ? Vector3.ProjectOnPlane(eyePoint  - transform.position, planeNormal) : Vector3.zero;

        if (useRelativeControl)
        {
            TickRelativeEyeAndHand(handPoint, eyePoint, hasHand, hasEye, mode);
            // relative mode: show the actual displacement target, not the raw average
            if (_forcePointMarker) _forcePointMarker.transform.position = _dbgSteerPoint;
        }
        else
        {
            SteeringVector = Vector3.ProjectOnPlane(steerPoint - transform.position, planeNormal);
            TickStandardEyeAndHand(handPoint, eyePoint, hasHand, hasEye, steerPoint, mode);
        }

        if (!_wasActive && _isActive)
        {
            ActivationCount++;
            if (_coldStart) _activationImpulsePending = true;
            _coldStart = false;
        }
        if (!_isActive && ActivatorProgress <= 0f) _coldStart = true;
        _wasActive = _isActive;
    }

    // Ring strength: 1 at radius distance from center, linear falloff on both sides
    float RingStrength(Vector3 point, Vector3 center, float radius, float falloff)
    {
        float dist = Vector3.ProjectOnPlane(point - center, planeNormal).magnitude;
        return 1f - Mathf.Clamp01(Mathf.Abs(dist - radius) / Mathf.Max(falloff, 0.001f));
    }

    // Proximity strength: 1 at center, 0 at outerRadius
    float ProximityStrength(Vector3 point, Vector3 center) => ProximityStrength(point, center, ringRadius + ringFalloff);
    float ProximityStrength(Vector3 point, Vector3 center, float outerRadius)
    {
        float dist = Vector3.ProjectOnPlane(point - center, planeNormal).magnitude;
        return 1f - Mathf.Clamp01(dist / Mathf.Max(outerRadius, 0.001f));
    }

    void TickStandardEyeAndHand(Vector3 handPoint, Vector3 eyePoint, bool hasHand, bool hasEye, Vector3 steerPoint, MovementMode mode)
    {
        float hr = ringRadius  * handRingScale;
        float hf = ringFalloff * handRingScale;
        float handStr  = hasHand ? RingStrength(handPoint, transform.position, hr, hf) : 0f;
        float eyeStr   = hasEye  ? RingStrength(eyePoint,  transform.position, ringRadius, ringFalloff) : 0f;
        CurrentStrength = handStr * 0.5f + eyeStr * 0.5f;

        bool bothInArea = handStr > 0f && eyeStr > 0f;
        _activator?.UpdateActivation(bothInArea ? CurrentStrength : 0f);
        _isActive = (ForceIsActive || bypassActivator) && bothInArea;
        if (_isActive && FirstActivationTime < 0f) FirstActivationTime = Time.time;
        _singleInputWobble = (!bothInArea && (hasHand || hasEye)) ? 0.5f : 0f;

        Vector3 toSteer   = Vector3.ProjectOnPlane(steerPoint - transform.position, planeNormal);
        float   steerDist = toSteer.magnitude;
        if (_isActive && steerDist > 0.001f)
        {
            if (IsAxisTraining(mode))
            {
                Vector3 axis = TrainingAxis(mode);
                _targetVelocity = axis * (Vector3.Dot(toSteer / steerDist, axis) * CurrentStrength * maxSpeed);
            }
            else
                _targetVelocity = (toSteer / steerDist) * (CurrentStrength * maxSpeed);
        }
    }

    void TickRelativeEyeAndHand(Vector3 handPoint, Vector3 eyePoint, bool hasHand, bool hasEye, MovementMode mode)
    {
        float r = ringRadius  * handRingScale;
        float f = ringFalloff * handRingScale;

        if (_wasActive)
        {
            // Keep-alive: hand measures to grab-offset pivot; eye measures to object center
            float handProx = hasHand ? ProximityStrength(handPoint, _referencePoint,    r + f) : 0f;
            float eyeProx  = hasEye  ? ProximityStrength(eyePoint,  transform.position, r + f) : 0f;

            bool bothInArea = handProx > 0f && eyeProx > 0f;
            _activator?.UpdateActivation(bothInArea ? (handProx * 0.5f + eyeProx * 0.5f) : 0f);
            _isActive = (ForceIsActive || bypassActivator) && bothInArea;
            if (_isActive && FirstActivationTime < 0f) FirstActivationTime = Time.time;
            _singleInputWobble = (!bothInArea && (hasHand || hasEye)) ? 0.5f : 0f;

            // Steering: hand ring from pivot, eye ring from object center
            float handStr = hasHand ? RingStrength(handPoint, _referencePoint,    r, f) : 0f;
            float eyeStr  = hasEye  ? RingStrength(eyePoint,  transform.position, r, f) : 0f;
            CurrentStrength = handStr * 0.5f + eyeStr * 0.5f;

            // Average displacement: hand drift from pivot + eye drift from center
            Vector3 handDisp = hasHand ? Vector3.ProjectOnPlane(handPoint - _referencePoint,    planeNormal) : Vector3.zero;
            Vector3 eyeDisp  = hasEye  ? Vector3.ProjectOnPlane(eyePoint  - transform.position, planeNormal) : Vector3.zero;
            Vector3 toSteer  = (handDisp + eyeDisp) * 0.5f;
            float   steerDist = toSteer.magnitude;
            _dbgSteerPoint   = _referencePoint + toSteer;
            HandDisplacement = handDisp;
            EyeDisplacement  = eyeDisp;
            SteeringVector   = toSteer;
            if (_isActive && steerDist > 0.001f)
            {
                if (IsAxisTraining(mode))
                {
                    Vector3 axis = TrainingAxis(mode);
                    _targetVelocity = axis * (Vector3.Dot(toSteer / steerDist, axis) * CurrentStrength * maxSpeed);
                }
                else
                    _targetVelocity = (toSteer / steerDist) * (CurrentStrength * maxSpeed);
            }
        }
        else
        {
            // Catch: proximity of both inputs to object center charges the activator
            float handProx  = hasHand ? ProximityStrength(handPoint, transform.position, r + f) : 0f;
            float eyeProx   = hasEye  ? ProximityStrength(eyePoint,  transform.position, r + f) : 0f;
            CurrentStrength = handProx * 0.5f + eyeProx * 0.5f;

            bool bothInArea = handProx > 0f && eyeProx > 0f;
            _activator?.UpdateActivation(bothInArea ? CurrentStrength : 0f);
            _isActive = (ForceIsActive || bypassActivator) && bothInArea;
            _singleInputWobble = (!bothInArea && (hasHand || hasEye)) ? 0.5f : 0f;
        }

        // Hand locks grab offset on first active frame; eye always measures from object center
        if (!_wasActive && _isActive)
            _referenceOffset = hasHand ? handPoint - transform.position : Vector3.zero;
        if (_isActive)
            _referencePoint = transform.position + _referenceOffset;
    }

    /// <summary>
    /// Returns the ray closest to its pivot. Grab-offset rays (hand, mouse) use
    /// referencePoint when active; direct rays (eye) always use object center.
    /// </summary>
    Ray SelectBestRay(Ray[] rays, bool[] usesGrabOffset, int rayCount, out bool bestUsesGrabOffset)
    {
        bestUsesGrabOffset = usesGrabOffset[0];
        if (rayCount == 1) return rays[0];

        Ray   best     = rays[0];
        float bestDist = float.MaxValue;

        for (int i = 0; i < rayCount; i++)
        {
            Vector3 pivot = (usesGrabOffset[i] && _wasActive) ? _referencePoint : transform.position;

            Vector3 ni = planeNormal.normalized;
            if (Vector3.Dot(rays[i].direction, ni) > 0f) ni = -ni;
            if (!new Plane(ni, transform.position).Raycast(rays[i], out float enter)) continue;

            float dist = Vector3.ProjectOnPlane(rays[i].GetPoint(enter) - pivot, planeNormal).magnitude;
            if (dist < bestDist) { bestDist = dist; best = rays[i]; bestUsesGrabOffset = usesGrabOffset[i]; }
        }

        return best;
    }

    void TickStandard(Vector3 forcePoint, MovementMode mode)
    {
        bool isHand = _currentInputMode == InteractionMode.Hand || _currentInputMode == InteractionMode.Mouse;
        float r = isHand ? ringRadius  * handRingScale : ringRadius;
        float f = isHand ? ringFalloff * handRingScale : ringFalloff;

        // Distance on the plane from object to force point
        Vector3 toPoint = Vector3.ProjectOnPlane(forcePoint - transform.position, planeNormal);
        float   dist    = toPoint.magnitude;

        // Ring strength: 1 at r, linear falloff on both sides
        CurrentStrength = 1f - Mathf.Clamp01(
            Mathf.Abs(dist - r) / Mathf.Max(f, 0.001f));

        _activator?.UpdateActivation(CurrentStrength);

        _isActive = (ForceIsActive || bypassActivator) && CurrentStrength > 0f;

        if (_isActive && FirstActivationTime < 0f)
            FirstActivationTime = Time.time;

        if (_isActive && dist > 0.001f)
        {
            if (IsAxisTraining(mode))
            {
                Vector3 axis = TrainingAxis(mode);
                _targetVelocity = axis * (Vector3.Dot(toPoint / dist, axis) * CurrentStrength * maxSpeed);
            }
            else
                _targetVelocity = (toPoint / dist) * (CurrentStrength * maxSpeed);
        }
    }

    void TickRelative(Vector3 forcePoint, MovementMode mode, bool usesGrabOffset)
    {
        float r = usesGrabOffset ? ringRadius  * handRingScale : ringRadius;
        float f = usesGrabOffset ? ringFalloff * handRingScale : ringFalloff;

        if (_wasActive)
        {
            float pivotProx  = ProximityStrength(forcePoint, _referencePoint,   r + f);
            float centerProx = ProximityStrength(forcePoint, transform.position, r + f);

            // Left pivot zone but re-entered center zone → re-anchor pivot at the current
            // grab point for hand/mouse rays, or at the object center for eye rays.
            if (pivotProx <= 0f && centerProx > 0f)
                _referenceOffset = usesGrabOffset ? forcePoint - transform.position : Vector3.zero;

            // Keep-alive driven by proximity; steering driven by ring profile
            float keepAlive = Mathf.Max(pivotProx, centerProx);
            _activator?.UpdateActivation(keepAlive);
            _isActive = (ForceIsActive || bypassActivator) && keepAlive > 0f;

            Vector3 toPoint = Vector3.ProjectOnPlane(forcePoint - _referencePoint, planeNormal);
            float   dist    = toPoint.magnitude;
            CurrentStrength = 1f - Mathf.Clamp01(Mathf.Abs(dist - r) / Mathf.Max(f, 0.001f));

            if (_isActive && FirstActivationTime < 0f) FirstActivationTime = Time.time;

            if (_isActive && dist > 0.001f)
            {
                if (IsAxisTraining(mode))
                {
                    Vector3 axis = TrainingAxis(mode);
                    _targetVelocity = axis * (Vector3.Dot(toPoint / dist, axis) * CurrentStrength * maxSpeed);
                }
                else
                    _targetVelocity = (toPoint / dist) * (CurrentStrength * maxSpeed);
            }
        }
        else
        {
            // Catch: proximity circle around object center charges the activator
            Vector3 catchDelta = Vector3.ProjectOnPlane(forcePoint - transform.position, planeNormal);
            float   proximity  = 1f - Mathf.Clamp01(catchDelta.magnitude / Mathf.Max(r + f, 0.001f));

            CurrentStrength = proximity;
            _activator?.UpdateActivation(proximity);
            _isActive = (ForceIsActive || bypassActivator) && proximity > 0f;
        }

        if (!_wasActive && _isActive)
            _referenceOffset = usesGrabOffset ? forcePoint - transform.position : Vector3.zero;

        if (_isActive)
            _referencePoint = transform.position + _referenceOffset;
    }

    // ── training helpers ─────────────────────────────────────────────────────
    static bool IsAxisTraining(MovementMode mode)
        => mode == MovementMode.TrainingUpOnly
        || mode == MovementMode.TrainingLeftOnly
        || mode == MovementMode.TrainingRightOnly;

    static Vector3 TrainingAxis(MovementMode mode) => mode switch
    {
        MovementMode.TrainingLeftOnly  => Vector3.left,
        MovementMode.TrainingRightOnly => Vector3.right,
        _                              => Vector3.up,
    };

    // ── physics ───────────────────────────────────────────────────────────────
    void Update()
    {
        if (_isActive)            _coldStart = false;
        else if (ActivatorProgress <= 0f) _coldStart = true;

        float wobbleTarget = ActivatorProgress > 0f ? ActivatorProgress : _singleInputWobble;
        float targetBlend = (_isActive || !_coldStart || wobbleAngle <= 0f) ? 0f : wobbleTarget;
        _wobbleBlend = Mathf.Lerp(_wobbleBlend, targetBlend, Time.deltaTime * wobbleBlendSpeed);
    }

    void FixedUpdate()
    {
        // Float while active; grace period prevents drops during brief hand-switches
        if (_activationImpulsePending && activationImpulse > 0f)
        {
            _rb.AddForce(Vector3.up * activationImpulse, ForceMode.VelocityChange);
            _activationImpulsePending = false;
        }

        if (_isActive) _lastAnyRayTime = Time.time;
        bool stayFloating = floatWhenActive &&
                            (_isActive || Time.time - _lastAnyRayTime < gravityGracePeriod);
        if (!keepGravityDisabled)
            _rb.useGravity = !stayFloating;

        if (IsAxisTraining(_currentMode))
        {
            if (_isActive)
            {
                Vector3 axis   = TrainingAxis(_currentMode);
                float   newVel = Mathf.Lerp(
                    Vector3.Dot(_rb.linearVelocity, axis),
                    Vector3.Dot(_targetVelocity, axis),
                    responsiveness * Time.fixedDeltaTime);
                _rb.linearVelocity = axis * newVel;
            }
        }
        else
        {
            if (_isActive)
            {
                // Drive planar velocity smoothly → no AddForce accumulation, no oscillation
                Vector3 currentPlanar = Vector3.ProjectOnPlane(_rb.linearVelocity, planeNormal);
                Vector3 newPlanar     = Vector3.Lerp(currentPlanar, _targetVelocity,
                                                     responsiveness * Time.fixedDeltaTime);

                // Preserve any normal-axis velocity (e.g. gravity when not active)
                float normalVel = Vector3.Dot(_rb.linearVelocity, planeNormal);
                _rb.linearVelocity    = newPlanar + planeNormal * normalVel;
            }

            // Always kill velocity along plane normal to keep object on the plane
            float nSpeed = Vector3.Dot(_rb.linearVelocity, planeNormal);
            if (Mathf.Abs(nSpeed) > 0.001f)
                _rb.linearVelocity -= planeNormal * nSpeed;
        }


        if (_isActive)
            ActiveDistanceTraveled += Vector3.Distance(transform.position, _lastPosition);
        _lastPosition = transform.position;

        // Wobble: apply sinusoidal Y-rotation as a delta on top of current physics rotation.
        float newWobbleAngle;
        if (_wobbleBlend > 0.001f)
        {
            _wobblePhase += wobbleFrequency * Time.fixedDeltaTime * Mathf.PI * 2f;
            newWobbleAngle = Mathf.Sin(_wobblePhase) * wobbleAngle * Mathf.Pow(_wobbleBlend, wobbleExponent);
        }
        else
        {
            _wobblePhase   = 0f;
            newWobbleAngle = 0f;
        }
        float wobbleDelta = newWobbleAngle - _lastWobbleAngle;
        if (Mathf.Abs(wobbleDelta) > 0.0001f)
            _rb.MoveRotation(Quaternion.AngleAxis(wobbleDelta, Vector3.up) * _rb.rotation);
        _lastWobbleAngle = newWobbleAngle;
    }

    // ── gizmos ────────────────────────────────────────────────────────────────
    void OnDrawGizmosSelected()
    {
        Vector3 n     = planeNormal.normalized;
        Vector3 right = Vector3.ProjectOnPlane(Vector3.right, n).normalized;
        if (right.sqrMagnitude < 0.001f)
            right = Vector3.ProjectOnPlane(Vector3.forward, n).normalized;
        Vector3 up = Vector3.Cross(right, n).normalized;
        if (Vector3.Dot(up, Vector3.up) < 0f) up = -up;

        // Ring profile — red = max force, green = zero force
        Gizmos.color = new Color(1f, 0.15f, 0.15f, 0.9f);
        DrawRing(transform.position, right, up, ringRadius);

        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.6f);
        DrawRing(transform.position, right, up, ringRadius + ringFalloff);

        float inner = ringRadius - ringFalloff;
        if (inner > 0.01f)
            DrawRing(transform.position, right, up, inner);
    }

    void OnDrawGizmos()
    {
        if (!Application.isPlaying || !ShowDebugGizmos) return;

        bool usesHand = _currentInputMode == InteractionMode.Hand
                     || _currentInputMode == InteractionMode.Mouse
                     || _currentInputMode == InteractionMode.EyeAndHand;
        bool usesEye  = _currentInputMode == InteractionMode.Eye
                     || _currentInputMode == InteractionMode.EyeAndHand;

        if (usesHand && _dbgHasHand) { Gizmos.color = new Color(0.2f, 0.4f, 1f);   Gizmos.DrawSphere(_dbgHandPoint,  0.025f); }
        if (usesEye  && _dbgHasEye)  { Gizmos.color = new Color(0f,   0.9f, 0.9f); Gizmos.DrawSphere(_dbgEyePoint,   0.025f); }
        if (_dbgHasPivot)             { Gizmos.color = new Color(1f,   0.9f, 0f);   Gizmos.DrawSphere(_dbgPivot,      0.035f); }
        if (_dbgHasSteer)             { Gizmos.color = new Color(1f,   0.4f, 0f);   Gizmos.DrawSphere(_dbgSteerPoint, 0.03f);  }
    }

    void DrawRing(Vector3 center, Vector3 right, Vector3 up, float radius)
    {
        const int seg = 32;
        Vector3 prev = center + right * radius;
        for (int i = 1; i <= seg; i++)
        {
            float   a = i * Mathf.PI * 2f / seg;
            Vector3 p = center + right * Mathf.Cos(a) * radius + up * Mathf.Sin(a) * radius;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }

    // ── debug overlay ─────────────────────────────────────────────────────────
    void OnGUI()
    {
        if (!ShowDebugOverlay || !Application.isPlaying) return;

        string act = bypassActivator    ? "Activator: BYPASSED"
                   : _activator == null ? "Activator: MISSING!"
                   : $"Activator: {ActivatorProgress*100:F0}%  active={ForceIsActive}";

        string mode = useRelativeControl
            ? (_wasActive ? "relative [active]" : "relative [catch]")
            : "standard";

        GUI.Box(new Rect(10, 80, 260, 88),
              $"[ForceTarget: {name}]  {mode}\n"
            + $"Strength: {CurrentStrength:F2}  active={_isActive}\n"
            + act + "\n"
            + $"Speed: {_rb?.linearVelocity.magnitude:F2} m/s");
    }
}
