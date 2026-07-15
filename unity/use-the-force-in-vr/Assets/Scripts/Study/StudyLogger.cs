using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

/// <summary>
/// Persistent singleton that writes one semicolon-delimited CSV row per trial to
/// <see cref="Application.persistentDataPath"/>. <see cref="Columns"/> is the single source of
/// truth for the CSV header; task-specific fields not populated by a given task are written as
/// the literal string "NULL" (see <see cref="LogTrial"/>). Column semantics are documented on the
/// corresponding fields in <see cref="TrialResult"/>.
/// </summary>
public class StudyLogger : MonoBehaviour
{
    public static StudyLogger Instance { get; private set; }

    private string _participantId;
    private Permutation _permutation;
    private StreamWriter _writer;
    private int _globalTrialIndex;
    public int NextGlobalTrialIndex => _globalTrialIndex;

    private static readonly string[] Columns =
    {
        "timestamp", "participant_id", "global_trial", "task", "trial",
        "success", "duration_s",
        "interaction_mode", "priming_condition", "permutation",
        // Task-specific columns ("NULL" if not applicable, see LogTrial)
        "grab_count",
        "failed_activation_count",
        "distance_to_target_zone",
        "total_distance_traveled",
        "first_activation_time_s",
        "task_completion_time_s",
        "placement_error_horizontal_m",
        "time_in_zone_pct",
        "rmse_position_m",
        "rmse_position_in_zone_m",
        "dropout_count",
        "cube_speed_m_s",
        "miss_count",
        "catch_distance_m",
        "zone_scale",
        "zone_position_y",
        "initial_distance_to_zone_m",
        "max_height_m",
        "rmse_ideal_path_m",
        // Hand usage
        "hand_left_tracked_s",
        "hand_right_tracked_s",
        "hand_left_active_s",
        "hand_right_active_s",
    };

    void Awake()
    {
        if (Instance != null)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void OnApplicationQuit() => _writer?.Close();

    /// <summary>
    /// Opens the log file. Call this once from the start screen UI before the study begins.
    /// </summary>
    public void Initialize(string participantId, string condition, Permutation permutation)
    {
        _participantId = participantId;
        _permutation = permutation;

        string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string path = Path.Combine(Application.persistentDataPath, $"{participantId}_{condition}_{timestamp}.csv");

        _writer = new StreamWriter(path, append: false);
        _writer.WriteLine(string.Join(";", Columns));
        _writer.Flush();
        _globalTrialIndex = 1;

        Debug.Log($"StudyLogger writing to: {path}");
    }

    public void LogTrial(TrialResult result)
    {
        if (_writer == null)
        {
            Debug.LogError("StudyLogger not initialized. Call Initialize(participantId) first.");
            return;
        }

        var values = new List<string>
        {
            result.StartTime.ToString("o"),
            _participantId,
            (_globalTrialIndex++).ToString(),
            result.TaskName,
            result.TrialNumber.ToString(),
            result.IsSuccessful ? "1" : "0",
            result.DurationSeconds.ToString("F3", CultureInfo.InvariantCulture),
            result.InteractionMode.ToString(),
            result.PrimingCondition.ToString(),
            _permutation.ToString(),
            // Task-specific fields
            result.GrabCount.HasValue              ? result.GrabCount.Value.ToString()                                              : "NULL",
            result.FailedActivationCount.HasValue  ? result.FailedActivationCount.Value.ToString()                                  : "NULL",
            result.DistanceToTargetZone.HasValue   ? result.DistanceToTargetZone.Value.ToString("F2", CultureInfo.InvariantCulture) : "NULL",
            result.TotalDistanceTraveled.HasValue ? result.TotalDistanceTraveled.Value.ToString("F2", CultureInfo.InvariantCulture) : "NULL",
            result.FirstActivationTimeSeconds.HasValue     ? result.FirstActivationTimeSeconds.Value.ToString("F3", CultureInfo.InvariantCulture)    : "NULL",
            result.TaskCompletionTimeSeconds.HasValue      ? result.TaskCompletionTimeSeconds.Value.ToString("F3", CultureInfo.InvariantCulture)      : "NULL",
            result.PlacementErrorHorizontalMeters.HasValue ? result.PlacementErrorHorizontalMeters.Value.ToString("F4", CultureInfo.InvariantCulture) : "NULL",
            result.TimeInZonePercent.HasValue              ? result.TimeInZonePercent.Value.ToString("F2", CultureInfo.InvariantCulture)              : "NULL",
            result.RmsePositionMeters.HasValue             ? result.RmsePositionMeters.Value.ToString("F4", CultureInfo.InvariantCulture)             : "NULL",
            result.RmsePositionInZoneMeters.HasValue       ? result.RmsePositionInZoneMeters.Value.ToString("F4", CultureInfo.InvariantCulture)       : "NULL",
            result.DropoutCount.HasValue                   ? result.DropoutCount.Value.ToString()                                                     : "NULL",
            result.CubeSpeedMetersPerSecond.HasValue       ? result.CubeSpeedMetersPerSecond.Value.ToString("F2", CultureInfo.InvariantCulture)       : "NULL",
            result.MissCount.HasValue                      ? result.MissCount.Value.ToString()                                                         : "NULL",
            result.CatchDistanceMeters.HasValue            ? result.CatchDistanceMeters.Value.ToString("F3", CultureInfo.InvariantCulture)             : "NULL",
            result.ZoneScale.HasValue                      ? result.ZoneScale.Value.ToString("F3", CultureInfo.InvariantCulture)                      : "NULL",
            result.ZonePositionY.HasValue                  ? result.ZonePositionY.Value.ToString("F3", CultureInfo.InvariantCulture)                  : "NULL",
            result.InitialDistanceToZoneMeters.HasValue    ? result.InitialDistanceToZoneMeters.Value.ToString("F3", CultureInfo.InvariantCulture)    : "NULL",
            result.MaxHeightMeters.HasValue                ? result.MaxHeightMeters.Value.ToString("F3", CultureInfo.InvariantCulture)                : "NULL",
            result.RmseIdealPathMeters.HasValue            ? result.RmseIdealPathMeters.Value.ToString("F4", CultureInfo.InvariantCulture)             : "NULL",
            // Hand usage
            result.LeftHandTrackedSeconds.ToString("F3",  CultureInfo.InvariantCulture),
            result.RightHandTrackedSeconds.ToString("F3", CultureInfo.InvariantCulture),
            result.LeftHandActiveSeconds.ToString("F3",   CultureInfo.InvariantCulture),
            result.RightHandActiveSeconds.ToString("F3",  CultureInfo.InvariantCulture),
        };

        _writer.WriteLine(string.Join(";", values));
        _writer.Flush();
    }
}
