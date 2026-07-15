using UnityEngine;

/// <summary>
/// Attach to the Robot GameObject. Rotates the robot (or a specific head bone)
/// so it continuously faces the player/camera.
/// </summary>
[DefaultExecutionOrder(-100)] // Awake runs before other scripts so _initialLocalRot is set first
public class RobotLookAtPlayer : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("The transform to look at. If left empty, the main camera is used.")]
    public Transform target;


    [Header("Head Bone (optional)")]
    [Tooltip("If set, only this bone rotates (e.g. the robot head). " +
             "If left empty, the whole robot GameObject rotates.")]
    public Transform headBone;

    [Tooltip("The local axis of the head bone that points toward the face. " +
             "Forward (0,0,1) works for most rigs; change to Up (0,1,0) for typical Blender FBX exports.")]
    public Vector3 headForwardAxis = Vector3.forward;

    [Tooltip("Vertical angle correction in degrees. Negative = look lower, positive = look higher. " +
             "Use this to compensate a built-in bone tilt without affecting the look-at accuracy at any distance.")]
    public float verticalAngleOffset = 0f;

    [Header("Rotation Settings")]
    [Tooltip("How fast the robot tracks the current look target (degrees/sec). 0 = instant.")]
    public float rotationSpeed = 5f;

    [Tooltip("How fast the look position shifts when switching between player and a force target.")]
    public float transitionSpeed = 1.5f;

    [Tooltip("Clamp the vertical look angle (degrees up/down).")]
    public float verticalAngleLimit = 30f;

    [Tooltip("Clamp the horizontal look angle relative to robot forward (degrees left/right).")]
    public float horizontalAngleLimit = 80f;

    [Tooltip("Only rotate on the Y axis (ignore height difference) when rotating the whole body.")]
    public bool bodyYAxisOnly = true;

    // -------------------------------------------------------------------------

    private Quaternion _initialLocalRot;
    private Transform  _trackedBone;
    private Vector3    _currentLookPos;

    void Awake() => CaptureRestPose();

    // Recaptures when headBone is changed in the Inspector (also works in Play mode).
    void OnValidate() => CaptureRestPose();

    void CaptureRestPose()
    {
        _trackedBone     = headBone != null ? headBone : transform;
        _initialLocalRot = _trackedBone.localRotation;
    }

    void Start()
    {
        if (target == null && Camera.main != null)
            target = Camera.main.transform;

        if (target != null)
            _currentLookPos = target.position;
    }

    void LateUpdate()
    {
        if (target == null) return;

        // Smoothly shift the look position when switching between player and force target.
        Vector3 lookPos = ResolveLookPosition();
        _currentLookPos = transitionSpeed <= 0f
            ? lookPos
            : Vector3.Lerp(_currentLookPos, lookPos, Time.deltaTime * transitionSpeed);

        if (headBone != null)
            RotateHeadBone(_currentLookPos);
        else
            RotateWholeRobot(_currentLookPos);
    }

    // Returns the closest active ForceTarget position, or the player position as fallback.
    Vector3 ResolveLookPosition()
    {
        ForceTarget closest  = null;
        float       bestDist = float.MaxValue;
        Vector3     origin   = (headBone != null ? headBone : transform).position;

        var targets = ForceManager.Instance != null ? ForceManager.Instance.Targets : null;
        if (targets != null)
        {
            foreach (var ft in targets)
            {
                if (ft == null || !ft.ForceIsActive) continue;
                float d = (ft.transform.position - origin).sqrMagnitude;
                if (d < bestDist) { bestDist = d; closest = ft; }
            }
        }

        return closest != null ? closest.transform.position : target.position;
    }

    // ---- whole-robot rotation ------------------------------------------------

    void RotateWholeRobot(Vector3 targetPos)
    {
        Vector3 dir = targetPos - transform.position;

        if (bodyYAxisOnly)
            dir.y = 0f;

        if (dir.sqrMagnitude < 0.001f) return;

        Quaternion desired = Quaternion.LookRotation(dir);

        transform.rotation = rotationSpeed <= 0f
            ? desired
            : Quaternion.Slerp(transform.rotation, desired, Time.deltaTime * rotationSpeed);
    }

    // ---- head-bone rotation --------------------------------------------------

    void RotateHeadBone(Vector3 targetPos)
    {
        Vector3 dir = targetPos - headBone.position;
        if (dir.sqrMagnitude < 0.001f) return;

        Quaternion parentRot = headBone.parent != null ? headBone.parent.rotation : Quaternion.identity;

        // Work in parent-local space so the bone's rest tilt is preserved.
        // Using FromToRotation on top of _initialLocalRot prevents the "looks higher
        // when farther away" bug that occurred when the bone's rest pose was ignored.
        Vector3 dirInParent = Quaternion.Inverse(parentRot) * dir.normalized;
        if (verticalAngleOffset != 0f)
            dirInParent = Quaternion.AngleAxis(-verticalAngleOffset, Vector3.right) * dirInParent;

        Vector3 restFwdInParent = _initialLocalRot * headForwardAxis.normalized;
        Quaternion desired       = Quaternion.FromToRotation(restFwdInParent, dirInParent) * _initialLocalRot;
        desired = ClampRotation(desired, verticalAngleLimit, horizontalAngleLimit);

        headBone.localRotation = rotationSpeed <= 0f
            ? desired
            : Quaternion.Slerp(headBone.localRotation, desired, Time.deltaTime * rotationSpeed);
    }

    // -------------------------------------------------------------------------

    /// <summary>
    /// Clamps a rotation's pitch and yaw independently to ±<paramref name="vertLimit"/>/
    /// <paramref name="horizLimit"/> degrees. Converts the quaternion to its tangent-half-angle
    /// form (x/w, y/w give tan(angle/2) per axis for small-ish rotations), clamps each axis angle
    /// directly, then converts back — cheaper than decomposing to Euler angles and avoids their
    /// gimbal/wraparound issues for this small-angle head-look use case.
    /// </summary>
    public static Quaternion ClampRotation(Quaternion q, float vertLimit, float horizLimit)
    {
        q.x /= q.w;
        q.y /= q.w;
        q.z /= q.w;
        q.w = 1f;

        float angleX = 2f * Mathf.Rad2Deg * Mathf.Atan(q.x);
        float angleY = 2f * Mathf.Rad2Deg * Mathf.Atan(q.y);

        angleX = Mathf.Clamp(angleX, -vertLimit, vertLimit);
        angleY = Mathf.Clamp(angleY, -horizLimit, horizLimit);

        q.x = Mathf.Tan(0.5f * Mathf.Deg2Rad * angleX);
        q.y = Mathf.Tan(0.5f * Mathf.Deg2Rad * angleY);

        return q;
    }
}
