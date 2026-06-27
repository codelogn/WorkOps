using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Core.Scheduling;

/// <summary>
/// How often a reminder recurs. <see cref="Hourly"/> has no Outlook analog but is retained so
/// pre-existing hourly reminders (legacy RecurrenceKind = 1) keep working.
/// </summary>
public enum RecurrenceFrequency
{
    None = 0,
    Hourly = 1,
    Daily = 2,
    Weekly = 3,
    Monthly = 4,
    Yearly = 5,
}

/// <summary>For monthly/yearly rules: pick the day by its number, or by an "Nth weekday" pattern.</summary>
public enum MonthMode
{
    DayOfMonth = 0,
    NthWeekday = 1,
}

/// <summary>When a recurring series stops.</summary>
public enum RecurrenceEndMode
{
    Never = 0,
    Count = 1,
    Until = 2,
}

/// <summary>
/// An Outlook-style recurrence rule, serialized to/from the <c>RecurrenceRuleJson</c> column on a Link.
/// Occurrence times are computed by <see cref="RecurrenceCalculator"/>; the anchor date/time comes
/// from the link's <c>StartAt</c>, not from this rule.
/// </summary>
public sealed class RecurrenceRule
{
    /// <summary>Schema version, for forward-compatible parsing.</summary>
    [JsonPropertyName("v")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("freq")]
    public RecurrenceFrequency Frequency { get; set; } = RecurrenceFrequency.None;

    /// <summary>Recur every N units of <see cref="Frequency"/>. Minimum effective value is 1.</summary>
    [JsonPropertyName("interval")]
    public int Interval { get; set; } = 1;

    /// <summary>Weekdays (0=Sunday .. 6=Saturday) for <see cref="RecurrenceFrequency.Weekly"/>. Empty = anchor's weekday.</summary>
    [JsonPropertyName("weekdays")]
    public List<int> Weekdays { get; set; } = new();

    [JsonPropertyName("monthMode")]
    public MonthMode MonthMode { get; set; } = MonthMode.DayOfMonth;

    /// <summary>Day of month (1..31) for <see cref="MonthMode.DayOfMonth"/>. &lt;= 0 = anchor's day. Clamped to month length.</summary>
    [JsonPropertyName("dayOfMonth")]
    public int DayOfMonth { get; set; }

    /// <summary>Which weekday occurrence for <see cref="MonthMode.NthWeekday"/>: 1..5, or -1 for "last".</summary>
    [JsonPropertyName("nth")]
    public int Nth { get; set; } = 1;

    /// <summary>The weekday (0=Sunday .. 6=Saturday) for <see cref="MonthMode.NthWeekday"/>.</summary>
    [JsonPropertyName("nthWeekday")]
    public int NthWeekday { get; set; }

    /// <summary>Month (1..12) for <see cref="RecurrenceFrequency.Yearly"/>. &lt;= 0 = anchor's month.</summary>
    [JsonPropertyName("month")]
    public int Month { get; set; }

    [JsonPropertyName("endMode")]
    public RecurrenceEndMode EndMode { get; set; } = RecurrenceEndMode.Never;

    /// <summary>Total number of occurrences for <see cref="RecurrenceEndMode.Count"/> (includes the first).</summary>
    [JsonPropertyName("count")]
    public int Count { get; set; }

    /// <summary>Inclusive last date for <see cref="RecurrenceEndMode.Until"/> (local wall-clock).</summary>
    [JsonPropertyName("until")]
    public DateTime? Until { get; set; }

    [JsonIgnore]
    public bool IsOneTime => Frequency == RecurrenceFrequency.None;

    /// <summary>Effective interval, never below 1.</summary>
    [JsonIgnore]
    public int EffectiveInterval => Interval < 1 ? 1 : Interval;

    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Parse a rule from its JSON form. Null/blank/invalid JSON yields a one-time rule
    /// (<see cref="RecurrenceFrequency.None"/>).
    /// </summary>
    public static RecurrenceRule Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new RecurrenceRule();
        try
        {
            return JsonSerializer.Deserialize<RecurrenceRule>(json, s_jsonOptions) ?? new RecurrenceRule();
        }
        catch (JsonException)
        {
            return new RecurrenceRule();
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, s_jsonOptions);

    /// <summary>
    /// Build a rule from the legacy integer <c>RecurrenceKind</c> (0 None, 1 Hourly, 2 Daily,
    /// 3 Weekly, 4 Monthly, 5 Yearly). Weekly/Monthly/Yearly leave the day fields at "use anchor"
    /// so behavior matches the old simple recurrence.
    /// </summary>
    public static RecurrenceRule FromLegacyKind(int kind) => kind switch
    {
        1 => new RecurrenceRule { Frequency = RecurrenceFrequency.Hourly },
        2 => new RecurrenceRule { Frequency = RecurrenceFrequency.Daily },
        3 => new RecurrenceRule { Frequency = RecurrenceFrequency.Weekly },
        4 => new RecurrenceRule { Frequency = RecurrenceFrequency.Monthly, MonthMode = MonthMode.DayOfMonth },
        5 => new RecurrenceRule { Frequency = RecurrenceFrequency.Yearly, MonthMode = MonthMode.DayOfMonth },
        _ => new RecurrenceRule { Frequency = RecurrenceFrequency.None },
    };

    /// <summary>
    /// Resolve the effective rule for a link: prefer the JSON rule; if absent, fall back to the
    /// legacy <paramref name="legacyKind"/> so un-migrated rows still recur.
    /// </summary>
    public static RecurrenceRule Resolve(string? recurrenceRuleJson, int legacyKind)
    {
        if (!string.IsNullOrWhiteSpace(recurrenceRuleJson))
            return Parse(recurrenceRuleJson);
        return FromLegacyKind(legacyKind);
    }
}
