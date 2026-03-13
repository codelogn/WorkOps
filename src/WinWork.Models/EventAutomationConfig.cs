using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Models;

/// <summary>
/// Types of event sources that can trigger automation
/// </summary>
public enum EventSourceType
{
    Web = 0,
    FileSystem = 1,
    Time = 2,
    OS = 3,
    Network = 4,
    Audio = 5
}

/// <summary>
/// Logical operator for combining multiple conditions
/// </summary>
public enum ConditionLogic
{
    And = 0,
    Or = 1
}

/// <summary>
/// Comparison operators for event conditions
/// </summary>
public enum ConditionOperator
{
    Contains = 0,
    NotContains = 1,
    Equals = 2,
    NotEquals = 3,
    GreaterThan = 4,
    LessThan = 5,
    GreaterOrEqual = 6,
    LessOrEqual = 7,
    StartsWith = 8,
    EndsWith = 9,
    Matches = 10,
    Exists = 11,
    NotExists = 12,
    Changed = 13
}

/// <summary>
/// Types of response actions for event automation
/// </summary>
public enum EventActionType
{
    Toast = 0,
    Email = 1,
    TextToSpeech = 2,
    Popup = 3,
    Webhook = 4,
    AudioAlarm = 5
}

/// <summary>
/// Configuration for a Web event source
/// </summary>
public class WebEventConfig
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("method")]
    public string Method { get; set; } = "GET";

    [JsonPropertyName("headers")]
    public Dictionary<string, string> Headers { get; set; } = new();

    [JsonPropertyName("body")]
    public string? Body { get; set; }

    [JsonPropertyName("extractField")]
    public string? ExtractField { get; set; }
}

/// <summary>
/// Configuration for a FileSystem event source
/// </summary>
public class FileSystemEventConfig
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("watchSubdirectories")]
    public bool WatchSubdirectories { get; set; } = false;

    [JsonPropertyName("fileFilter")]
    public string FileFilter { get; set; } = "*.*";

    [JsonPropertyName("watchCreated")]
    public bool WatchCreated { get; set; } = true;

    [JsonPropertyName("watchModified")]
    public bool WatchModified { get; set; } = true;

    [JsonPropertyName("watchDeleted")]
    public bool WatchDeleted { get; set; } = true;

    [JsonPropertyName("watchRenamed")]
    public bool WatchRenamed { get; set; } = true;

    [JsonPropertyName("readContent")]
    public bool ReadContent { get; set; } = false;
}

/// <summary>
/// Configuration for a Time event source
/// </summary>
public class TimeEventConfig
{
    [JsonPropertyName("cronExpression")]
    public string CronExpression { get; set; } = "0 * * * *";

    [JsonPropertyName("payload")]
    public string? Payload { get; set; }
}

/// <summary>
/// Configuration for an OS event source
/// </summary>
public class OSEventConfig
{
    [JsonPropertyName("metric")]
    public string Metric { get; set; } = "BatteryLevel";

    [JsonPropertyName("customCommand")]
    public string? CustomCommand { get; set; }
}

/// <summary>
/// Configuration for a Network event source
/// </summary>
public class NetworkEventConfig
{
    [JsonPropertyName("host")]
    public string Host { get; set; } = string.Empty;

    [JsonPropertyName("port")]
    public int? Port { get; set; }

    [JsonPropertyName("checkType")]
    public string CheckType { get; set; } = "Ping";

    [JsonPropertyName("expectedStatusCode")]
    public int? ExpectedStatusCode { get; set; }
}

/// <summary>
/// Configuration for an Audio event source (microphone monitoring)
/// </summary>
public class AudioEventConfig
{
    [JsonPropertyName("deviceName")]
    public string? DeviceName { get; set; }

    [JsonPropertyName("thresholdDb")]
    public double ThresholdDb { get; set; } = -30.0;

    [JsonPropertyName("durationMs")]
    public int DurationMs { get; set; } = 1000;
}

/// <summary>
/// A single condition to evaluate against event data
/// </summary>
public class EventCondition
{
    [JsonPropertyName("field")]
    public string Field { get; set; } = string.Empty;

    [JsonPropertyName("operator")]
    public ConditionOperator Operator { get; set; } = ConditionOperator.Contains;

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;

    [JsonPropertyName("sourceAlias")]
    public string? SourceAlias { get; set; }

    [JsonPropertyName("htmlTag")]
    public string? HtmlTag { get; set; }

    [JsonPropertyName("htmlAttribute")]
    public string? HtmlAttribute { get; set; }

    [JsonPropertyName("htmlAttributeValue")]
    public string? HtmlAttributeValue { get; set; }

    [JsonPropertyName("jsonPath")]
    public string? JsonPath { get; set; }

    [JsonPropertyName("xmlPath")]
    public string? XmlPath { get; set; }
}

/// <summary>
/// A group of conditions with inner logic (AND/OR).
/// Groups themselves are combined by the config's GroupLogic.
/// </summary>
public class ConditionGroup
{
    [JsonPropertyName("logic")]
    public ConditionLogic Logic { get; set; } = ConditionLogic.Or;

    [JsonPropertyName("conditions")]
    public List<EventCondition> Conditions { get; set; } = new();
}

/// <summary>
/// A response action to execute when conditions are met
/// </summary>
public class EventAction
{
    [JsonPropertyName("type")]
    public EventActionType Type { get; set; } = EventActionType.Toast;

    [JsonPropertyName("config")]
    public Dictionary<string, string> Config { get; set; } = new();
}

/// <summary>
/// A single named event source within an automation.
/// Each source has an alias so conditions can reference its data as "alias.fieldName".
/// </summary>
public class EventSource
{
    [JsonPropertyName("alias")]
    public string Alias { get; set; } = "source1";

    [JsonPropertyName("sourceType")]
    public EventSourceType SourceType { get; set; } = EventSourceType.Web;

    [JsonPropertyName("webConfig")]
    public WebEventConfig? WebConfig { get; set; }

    [JsonPropertyName("fileSystemConfig")]
    public FileSystemEventConfig? FileSystemConfig { get; set; }

    [JsonPropertyName("timeConfig")]
    public TimeEventConfig? TimeConfig { get; set; }

    [JsonPropertyName("osConfig")]
    public OSEventConfig? OsConfig { get; set; }

    [JsonPropertyName("networkConfig")]
    public NetworkEventConfig? NetworkConfig { get; set; }

    [JsonPropertyName("audioConfig")]
    public AudioEventConfig? AudioConfig { get; set; }
}

/// <summary>
/// Full Event Automation configuration stored as JSON on the Link entity.
/// Supports multiple named event sources whose data is merged for condition evaluation.
/// </summary>
public class EventAutomationConfig
{
    /// <summary>
    /// Multiple named event sources. Each source's fetched data is namespaced by its alias.
    /// </summary>
    [JsonPropertyName("sources")]
    public List<EventSource> Sources { get; set; } = new();

    // ── Legacy single-source properties (kept for backward-compatible deserialization) ──

    [JsonPropertyName("sourceType")]
    public EventSourceType SourceType { get; set; } = EventSourceType.Web;

    [JsonPropertyName("webConfig")]
    public WebEventConfig? WebConfig { get; set; }

    [JsonPropertyName("fileSystemConfig")]
    public FileSystemEventConfig? FileSystemConfig { get; set; }

    [JsonPropertyName("timeConfig")]
    public TimeEventConfig? TimeConfig { get; set; }

    [JsonPropertyName("osConfig")]
    public OSEventConfig? OsConfig { get; set; }

    [JsonPropertyName("networkConfig")]
    public NetworkEventConfig? NetworkConfig { get; set; }

    [JsonPropertyName("audioConfig")]
    public AudioEventConfig? AudioConfig { get; set; }

    [JsonPropertyName("conditionLogic")]
    public ConditionLogic ConditionLogic { get; set; } = ConditionLogic.And;

    [JsonPropertyName("conditions")]
    public List<EventCondition> Conditions { get; set; } = new();

    [JsonPropertyName("conditionGroups")]
    public List<ConditionGroup> ConditionGroups { get; set; } = new();

    [JsonPropertyName("groupLogic")]
    public ConditionLogic GroupLogic { get; set; } = ConditionLogic.And;

    [JsonPropertyName("actions")]
    public List<EventAction> Actions { get; set; } = new();

    private static readonly JsonSerializerOptions _serializeOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly JsonSerializerOptions _deserializeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string ToJson()
    {
        return JsonSerializer.Serialize(this, _serializeOptions);
    }

    public static EventAutomationConfig? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            var config = JsonSerializer.Deserialize<EventAutomationConfig>(json, _deserializeOptions);
            if (config != null)
                config.MigrateLegacySingleSource();
            return config;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// If Sources is empty but legacy single-source properties are set,
    /// migrate them into a single EventSource with alias "source1".
    /// </summary>
    private void MigrateLegacySingleSource()
    {
        if (Sources.Count > 0)
            return;

        // Check if any legacy source config is present
        if (WebConfig != null || FileSystemConfig != null || TimeConfig != null ||
            OsConfig != null || NetworkConfig != null || AudioConfig != null)
        {
            Sources.Add(new EventSource
            {
                Alias = "source1",
                SourceType = SourceType,
                WebConfig = WebConfig,
                FileSystemConfig = FileSystemConfig,
                TimeConfig = TimeConfig,
                OsConfig = OsConfig,
                NetworkConfig = NetworkConfig,
                AudioConfig = AudioConfig
            });
        }
    }

    public static EventAutomationConfig CreateDefault(EventSourceType sourceType = EventSourceType.Web)
    {
        var source = new EventSource { Alias = "source1", SourceType = sourceType };

        switch (sourceType)
        {
            case EventSourceType.Web:
                source.WebConfig = new WebEventConfig();
                break;
            case EventSourceType.FileSystem:
                source.FileSystemConfig = new FileSystemEventConfig();
                break;
            case EventSourceType.Time:
                source.TimeConfig = new TimeEventConfig();
                break;
            case EventSourceType.OS:
                source.OsConfig = new OSEventConfig();
                break;
            case EventSourceType.Network:
                source.NetworkConfig = new NetworkEventConfig();
                break;
            case EventSourceType.Audio:
                source.AudioConfig = new AudioEventConfig();
                break;
        }

        return new EventAutomationConfig { Sources = { source } };
    }
}

public class EventAutomationTestResult
{
    public Dictionary<string, string> FetchedData { get; set; } = new();
    public bool OverallResult { get; set; }
    public List<string> ConditionDetails { get; set; } = new();
}
