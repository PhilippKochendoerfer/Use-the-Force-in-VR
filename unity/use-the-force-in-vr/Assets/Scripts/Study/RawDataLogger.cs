using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Logs per-frame tracking data at ~30 Hz to a separate CSV.
/// Call Initialize() once, then StartTrial()/StopTrial() around each real trial.
///
/// Research opt-out: clear <see cref="loggingEnabled"/> (Inspector or
/// <see cref="LoggingEnabled"/>) to skip opening the file and remove all per-frame
/// sampling overhead. Logging is ON by default so a normal study build always records.
/// </summary>
public class RawDataLogger : MonoBehaviour
{
    public static RawDataLogger Instance { get; private set; }

    private const float LogInterval = 1f / 30f;

    [Header("Logging")]
    [Tooltip("Master switch for per-frame raw logging. ON by default for research. " +
             "Turn off to skip file creation and remove all per-frame sampling cost.")]
    [SerializeField] private bool loggingEnabled = true;

    /// <summary>Runtime opt-out. Setting false after Initialize() stops sampling; the open file is flushed.</summary>
    public bool LoggingEnabled
    {
        get => loggingEnabled;
        set { loggingEnabled = value; if (!value) _writer?.Flush(); }
    }

    private StreamWriter _writer;
    private readonly StringBuilder _sb = new StringBuilder(1024);
    private string _participantId;
    private float  _accumulator;
    private bool   _isRecording;

    private string _currentTask;
    private int    _currentGlobalTrial;
    private InteractionMode _currentMode;

    private static readonly string[] Columns =
    {
        "time_s",
        "participant_id", "global_trial", "task", "interaction_mode",
        // Head
        "head_pos_x", "head_pos_y", "head_pos_z",
        // Per-hand tracking
        "hand_left_palm_x",       "hand_left_palm_y",       "hand_left_palm_z",
        "hand_left_ray_origin_x", "hand_left_ray_origin_y", "hand_left_ray_origin_z",
        "hand_left_ray_dir_x",    "hand_left_ray_dir_y",    "hand_left_ray_dir_z",
        "hand_right_palm_x",      "hand_right_palm_y",      "hand_right_palm_z",
        "hand_right_ray_origin_x","hand_right_ray_origin_y","hand_right_ray_origin_z",
        "hand_right_ray_dir_x",   "hand_right_ray_dir_y",   "hand_right_ray_dir_z",
        // Eye ray
        "eye_ray_origin_x",  "eye_ray_origin_y",  "eye_ray_origin_z",
        "eye_ray_dir_x",     "eye_ray_dir_y",     "eye_ray_dir_z",
        // Plane intersections
        "hand_point_x", "hand_point_y", "hand_point_z",
        "eye_point_x",  "eye_point_y",  "eye_point_z",
        // Force system
        "pivot_x",      "pivot_y",      "pivot_z",
        "hand_disp_x",  "hand_disp_y",  "hand_disp_z",
        "eye_disp_x",   "eye_disp_y",   "eye_disp_z",
        "steer_x",      "steer_y",      "steer_z",
        // Target
        "target_pos_x", "target_pos_y", "target_pos_z",
        "target_vel_x", "target_vel_y", "target_vel_z",
        // Force state
        "current_strength", "activator_progress", "is_controlled", "force_is_active",
    };

    void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void OnApplicationQuit() => _writer?.Close();

    void OnDisable() => _writer?.Flush();

    // On Android/Quest the OS pauses (and may later kill) the app instead of quitting,
    // so OnApplicationQuit never fires there — flush buffered rows on every pause
    // (headset removed, guardian break, home button) to bound possible data loss.
    void OnApplicationPause(bool paused) { if (paused) _writer?.Flush(); }

    public void Initialize(string participantId, string condition)
    {
        if (!loggingEnabled)
        {
            Debug.Log("RawDataLogger: logging disabled — no frames file will be written.");
            return;
        }

        _participantId = participantId;
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string path = Path.Combine(Application.persistentDataPath,
                                   $"{participantId}_{condition}_{timestamp}_frames.csv");
        // 64 KB buffer, no auto-flush: writes batch in memory and hit disk on Flush()
        // (StopTrial / OnDisable / quit), so sampling never blocks on synchronous I/O.
        _writer = new StreamWriter(path, append: false, Encoding.UTF8, 1 << 16) { AutoFlush = false };
        _writer.WriteLine(string.Join(";", Columns));
        _writer.Flush();
        Debug.Log($"RawDataLogger writing to: {path}");
    }

    public void StartTrial(string taskName, int globalTrial, InteractionMode mode)
    {
        if (!loggingEnabled) return;
        _currentTask        = taskName;
        _currentGlobalTrial = globalTrial;
        _currentMode        = mode;
        _accumulator        = 0f;
        _isRecording        = true;
    }

    public void StopTrial()
    {
        _isRecording = false;
        _writer?.Flush();
    }

    void Update()
    {
        if (!_isRecording || _writer == null) return;

        // Sample at a fixed ~30 Hz cadence, but at most once per rendered frame: the world
        // state only changes between frames, so a catch-up loop would emit duplicate rows
        // (identical data, identical Time.time) on any hitch. Drop whole missed intervals.
        _accumulator += Time.deltaTime;
        if (_accumulator < LogInterval) return;
        _accumulator %= LogInterval;
        LogFrame();
    }

    private void LogFrame()
    {
        var ft = GetActiveTarget();
        Camera cam = CameraCache.Main;

        var sb = _sb;
        sb.Clear();

        // time + context
        Append(sb, Time.time.ToString("F4", CultureInfo.InvariantCulture));
        Append(sb, _participantId);
        Append(sb, _currentGlobalTrial.ToString());
        Append(sb, _currentTask);
        Append(sb, _currentMode.ToString());

        // head
        Vector3 head = cam != null ? cam.transform.position : Vector3.zero;
        AppendVec3(sb, head);

        // per-hand tracking (palm + ray origin + direction)
        HandForceInput leftHand  = ForceManager.Instance != null ? ForceManager.Instance.LeftHand  : null;
        HandForceInput rightHand = ForceManager.Instance != null ? ForceManager.Instance.RightHand : null;

        AppendVec3Nullable(sb, leftHand != null && leftHand.HasPalmPosition,  leftHand  != null ? leftHand.WorldPalmPosition  : Vector3.zero);
        if (leftHand != null && leftHand.TryGetRay(out Ray leftRay))
        { AppendVec3(sb, leftRay.origin); AppendVec3(sb, leftRay.direction); }
        else { AppendEmpty(sb, 6); }

        AppendVec3Nullable(sb, rightHand != null && rightHand.HasPalmPosition, rightHand != null ? rightHand.WorldPalmPosition : Vector3.zero);
        if (rightHand != null && rightHand.TryGetRay(out Ray rightRay))
        { AppendVec3(sb, rightRay.origin); AppendVec3(sb, rightRay.direction); }
        else { AppendEmpty(sb, 6); }

        // eye ray
        if (ft != null && ft.HasEyeRay)
        {
            AppendVec3(sb, ft.LastEyeRay.origin);
            AppendVec3(sb, ft.LastEyeRay.direction);
        }
        else { AppendEmpty(sb, 6); }

        // plane intersections
        AppendVec3Nullable(sb, ft?.HasHandData == true, ft?.HandPoint ?? Vector3.zero);
        AppendVec3Nullable(sb, ft?.HasEyeData  == true, ft?.EyePoint  ?? Vector3.zero);

        // force system
        AppendVec3Nullable(sb, ft?.HasPivotData  == true, ft?.PivotPoint       ?? Vector3.zero);
        AppendVec3(sb, ft?.HandDisplacement ?? Vector3.zero);
        AppendVec3(sb, ft?.EyeDisplacement  ?? Vector3.zero);
        AppendVec3Nullable(sb, ft?.HasSteerData == true, ft?.SteerPoint ?? Vector3.zero);

        // target
        if (ft != null)
        {
            AppendVec3(sb, ft.transform.position);
            AppendVec3(sb, ft.Velocity);
        }
        else { AppendEmpty(sb, 6); }

        // force state
        Append(sb, ft?.CurrentStrength.ToString("F3", CultureInfo.InvariantCulture) ?? "NULL");
        Append(sb, ft?.ActivatorProgress.ToString("F3", CultureInfo.InvariantCulture) ?? "NULL");
        Append(sb, ft != null ? (ft.IsControlled  ? "1" : "0") : "NULL");
        AppendLast(sb, ft != null ? (ft.ForceIsActive ? "1" : "0") : "NULL");

        _writer.WriteLine(sb);
    }

    private static ForceTarget GetActiveTarget()
    {
        if (ForceManager.Instance == null) return null;
        var targets = ForceManager.Instance.Targets;
        return targets.Count > 0 ? targets[0] : null;
    }

    // ── helpers ───────────────────────────────────────────────────────────────

    private static void Append(StringBuilder sb, string value)
        => sb.Append(value).Append(';');

    private static void AppendLast(StringBuilder sb, string value)
        => sb.Append(value);

    private static void AppendVec3(StringBuilder sb, Vector3 v)
    {
        sb.Append(v.x.ToString("F4", CultureInfo.InvariantCulture)).Append(';');
        sb.Append(v.y.ToString("F4", CultureInfo.InvariantCulture)).Append(';');
        sb.Append(v.z.ToString("F4", CultureInfo.InvariantCulture)).Append(';');
    }

    private static void AppendVec3Nullable(StringBuilder sb, bool hasData, Vector3 v)
    {
        if (hasData) AppendVec3(sb, v);
        else         AppendEmpty(sb, 3);
    }

    private static void AppendEmpty(StringBuilder sb, int count)
    {
        for (int i = 0; i < count; i++) sb.Append("NULL;");
    }
}
