using System;

public class TrialResult
{
    // --- Core fields (set by TaskBase) ---

    /// <summary>Name of the task class, e.g. "PlaceObjectTask".</summary>
    public string TaskName { get; set; }

    /// <summary>Zero-based index of the trial within the task.</summary>
    public int TrialNumber { get; set; }

    /// <summary>Whether the trial was completed successfully.</summary>
    public bool IsSuccessful { get; set; }

    /// <summary>Wall-clock time when the trial started.</summary>
    public DateTime StartTime { get; set; }

    /// <summary>How long the trial took in seconds.</summary>
    public float DurationSeconds { get; set; }

    // --- Study conditions (set by StudyManager / BlockRunner) ---

    /// <summary>Whether the participant interacted via hand or eye.</summary>
    public InteractionMode InteractionMode { get; set; }

    /// <summary>Which priming framing the participant received before the block.</summary>
    public PrimingCondition PrimingCondition { get; set; }

    // --- Task-specific fields (null if not applicable) ---

    /// <summary>Number of grab/release cycles (inactive→active transitions on ForceTarget). Set by PlaceObjectTask, HoldPositionTask, CatchObjectTask.</summary>
    public int? GrabCount { get; set; }

    /// <summary>Charge attempts that decayed to 0 without activating. Set by PlaceObjectTask, HoldPositionTask.</summary>
    public int? FailedActivationCount { get; set; }

    /// <summary>Distance from start position to target zone in meters. Set by PlaceObjectTask.</summary>
    public float? DistanceToTargetZone { get; set; }

    /// <summary>Total path length traveled by the force target in meters. Set by PlaceObjectTask. Set by HoldPositionTask (resets on dropout — reflects final hold only).</summary>
    public float? TotalDistanceTraveled { get; set; }

    /// <summary>Time from trial start to first force activation (s). Null if never activated. Set by TaskBase via _activationTime.</summary>
    public float? FirstActivationTimeSeconds { get; set; }

    /// <summary>Time from first force activation to trial completion (s). Null if never activated. Set by TaskBase via _activationTime.</summary>
    public float? TaskCompletionTimeSeconds { get; set; }

    /// <summary>Horizontal (XZ) distance between cube center and zone center at placement (m). Null on failure. Set by PlaceObjectTask.</summary>
    public float? PlacementErrorHorizontalMeters { get; set; }

    /// <summary>Percentage of frames the cube center was inside the target zone (0–100). Set by HoldPositionTask.</summary>
    public float? TimeInZonePercent { get; set; }

    /// <summary>RMSE of cube-center-to-zone-center distance over all frames (m). Set by HoldPositionTask.</summary>
    public float? RmsePositionMeters { get; set; }

    /// <summary>RMSE of cube-center-to-zone-center distance over in-zone frames only (m). Null if never in zone. Set by HoldPositionTask.</summary>
    public float? RmsePositionInZoneMeters { get; set; }

    /// <summary>Number of inside→outside zone-exit events. Set by HoldPositionTask.</summary>
    public int? DropoutCount { get; set; }

    /// <summary>Horizontal travel speed of the cube in m/s. Set by CatchObjectTask.</summary>
    public float? CubeSpeedMetersPerSecond { get; set; }

    /// <summary>Number of missed catches (collision before hold complete). Set by CatchObjectTask.</summary>
    public int? MissCount { get; set; }

    /// <summary>Distance from spawn point to catch position (m). Null on failure or if never activated. Set by CatchObjectTask.</summary>
    public float? CatchDistanceMeters { get; set; }

    /// <summary>Uniform scale of the target zone. Set by HoldPositionTask.</summary>
    public float? ZoneScale { get; set; }

    /// <summary>World-space Y (height) position of the target zone center. Set by HoldPositionTask.</summary>
    public float? ZonePositionY { get; set; }

    /// <summary>Distance from cube spawn to nearest zone edge at trial start (m). Used to compute path efficiency. Set by HoldPositionTask.</summary>
    public float? InitialDistanceToZoneMeters { get; set; }

    /// <summary>Maximum world-space Y reached by cube during trial (m). Overshoot = max_height - table_height (0.9m). Set by PlaceObjectTask.</summary>
    public float? MaxHeightMeters { get; set; }

    /// <summary>RMSE of cube position from ideal path (m). Ideal = straight line for Hold, polyline over table for Place. Set by HoldPositionTask, PlaceObjectTask.</summary>
    public float? RmseIdealPathMeters { get; set; }

    // --- Hand usage (set by TaskBase) ---

    /// <summary>Seconds the left hand was tracked (IsTracking) during this trial.</summary>
    public float LeftHandTrackedSeconds { get; set; }

    /// <summary>Seconds the right hand was tracked (IsTracking) during this trial.</summary>
    public float RightHandTrackedSeconds { get; set; }

    /// <summary>Seconds the left hand was actively activating or controlling the force target during this trial.</summary>
    public float LeftHandActiveSeconds { get; set; }

    /// <summary>Seconds the right hand was actively activating or controlling the force target during this trial.</summary>
    public float RightHandActiveSeconds { get; set; }
}
