using System.Globalization;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class DateComponentTests
{
    // ── AddDurationComponent ───────────────────────────────────────────────────
    // Input key: "value". Config keys: Amount, Unit, AssumeUtc (PascalCase).
    // Output keys: "result" (ISO 8601 string with "o" format), "timestamp".

    [Fact]
    public async Task AddDuration_AddMinutes_ResultHasCorrectMinute()
    {
        var outputs = await new AddDurationComponent().ExecuteAsync(
            new() { ["value"] = "2024-01-01T00:00:00Z" },
            """{"Amount":60,"Unit":"minutes","AssumeUtc":true}""",
            default);
        var result = DateTime.Parse((string)outputs["result"], null, DateTimeStyles.RoundtripKind);
        Assert.Equal(1, result.ToUniversalTime().Hour);
    }

    [Fact]
    public async Task AddDuration_AddHours_ResultHasCorrectHour()
    {
        var outputs = await new AddDurationComponent().ExecuteAsync(
            new() { ["value"] = "2024-01-01T08:00:00Z" },
            """{"Amount":3,"Unit":"hours","AssumeUtc":true}""",
            default);
        var result = DateTime.Parse((string)outputs["result"], null, DateTimeStyles.RoundtripKind);
        Assert.Equal(11, result.ToUniversalTime().Hour);
    }

    [Fact]
    public async Task AddDuration_AddDays_ResultHasCorrectDay()
    {
        var outputs = await new AddDurationComponent().ExecuteAsync(
            new() { ["value"] = "2024-01-01T00:00:00Z" },
            """{"Amount":5,"Unit":"days","AssumeUtc":true}""",
            default);
        var result = DateTime.Parse((string)outputs["result"], null, DateTimeStyles.RoundtripKind);
        Assert.Equal(6, result.ToUniversalTime().Day);
    }

    [Fact]
    public async Task AddDuration_AddSeconds_ResultHasCorrectSecond()
    {
        var outputs = await new AddDurationComponent().ExecuteAsync(
            new() { ["value"] = "2024-01-01T00:00:00Z" },
            """{"Amount":90,"Unit":"seconds","AssumeUtc":true}""",
            default);
        var result = DateTime.Parse((string)outputs["result"], null, DateTimeStyles.RoundtripKind);
        Assert.Equal(30, result.ToUniversalTime().Second);
    }

    [Fact]
    public async Task AddDuration_EmptyInput_UsesCurrentDatetime()
    {
        var before = DateTime.UtcNow;
        var outputs = await new AddDurationComponent().ExecuteAsync(
            new(),
            """{"Amount":0,"Unit":"minutes","AssumeUtc":true}""",
            default);
        var result = DateTime.Parse((string)outputs["result"], null, DateTimeStyles.RoundtripKind)
            .ToUniversalTime();
        Assert.True(result >= before.AddSeconds(-5));
    }

    [Fact]
    public async Task AddDuration_InvalidInput_FallsBackToCurrentDatetime()
    {
        var before = DateTime.UtcNow;
        var outputs = await new AddDurationComponent().ExecuteAsync(
            new() { ["value"] = "not-a-date" },
            """{"Amount":0,"Unit":"minutes","AssumeUtc":true}""",
            default);
        var result = DateTime.Parse((string)outputs["result"], null, DateTimeStyles.RoundtripKind)
            .ToUniversalTime();
        Assert.True(result >= before.AddSeconds(-5));
    }

    [Fact]
    public async Task AddDuration_UnknownUnit_ResultDateUnchanged()
    {
        var outputs = await new AddDurationComponent().ExecuteAsync(
            new() { ["value"] = "2024-06-15T10:00:00Z" },
            """{"Amount":999,"Unit":"decades","AssumeUtc":true}""",
            default);
        var result = DateTime.Parse((string)outputs["result"], null, DateTimeStyles.RoundtripKind)
            .ToUniversalTime();
        Assert.Equal(2024, result.Year);
        Assert.Equal(6, result.Month);
        Assert.Equal(15, result.Day);
    }

    [Fact]
    public async Task AddDuration_OutputsPositiveTimestamp()
    {
        var outputs = await new AddDurationComponent().ExecuteAsync(
            new() { ["value"] = "2024-01-01T00:00:00Z" },
            """{"Amount":0,"Unit":"minutes","AssumeUtc":true}""",
            default);
        Assert.True(outputs.ContainsKey("timestamp"));
        Assert.True(Convert.ToInt64(outputs["timestamp"]) > 0);
    }

    // ── FormatDateComponent ───────────────────────────────────────────────────
    // Input key: "value". Config keys: Format, AssumeUtc (PascalCase).
    // Output keys: "formatted", "timestamp".

    [Fact]
    public async Task FormatDate_DdMmYyyy_FormatsCorrectly()
    {
        var outputs = await new FormatDateComponent().ExecuteAsync(
            new() { ["value"] = "2024-06-15T10:30:00Z" },
            """{"Format":"dd/MM/yyyy","AssumeUtc":true}""",
            default);
        Assert.Equal("15/06/2024", outputs["formatted"]);
    }

    [Fact]
    public async Task FormatDate_YearOnly_ReturnsYear()
    {
        var outputs = await new FormatDateComponent().ExecuteAsync(
            new() { ["value"] = "2024-06-15T10:30:00Z" },
            """{"Format":"yyyy","AssumeUtc":true}""",
            default);
        Assert.Equal("2024", outputs["formatted"]);
    }

    [Fact]
    public async Task FormatDate_EmptyInput_UsesCurrentDateTime()
    {
        var before = DateTime.UtcNow;
        var outputs = await new FormatDateComponent().ExecuteAsync(
            new(), """{"Format":"yyyy","AssumeUtc":true}""", default);
        Assert.Equal(before.Year.ToString(), outputs["formatted"]);
    }

    [Fact]
    public async Task FormatDate_InvalidInput_FallsBackToCurrentDateTime()
    {
        var before = DateTime.UtcNow;
        var outputs = await new FormatDateComponent().ExecuteAsync(
            new() { ["value"] = "not-a-date" },
            """{"Format":"yyyy","AssumeUtc":true}""",
            default);
        Assert.Equal(before.Year.ToString(), outputs["formatted"]);
    }

    [Fact]
    public async Task FormatDate_NullFormat_UsesDefaultFormat()
    {
        var outputs = await new FormatDateComponent().ExecuteAsync(
            new() { ["value"] = "2024-06-15T14:30:00Z" },
            """{"AssumeUtc":true}""",
            default);
        Assert.Equal("2024-06-15 14:30:00", outputs["formatted"]);
    }

    [Fact]
    public async Task FormatDate_OutputsTimestamp()
    {
        var outputs = await new FormatDateComponent().ExecuteAsync(
            new() { ["value"] = "2024-01-01T00:00:00Z" },
            """{"Format":"yyyy"}""",
            default);
        Assert.True(outputs.ContainsKey("timestamp"));
    }

    // ── ParseDateComponent ────────────────────────────────────────────────────
    // Input key: "value". Config keys: AssumeUtc (PascalCase).
    // Output keys: "year", "month", "day", "time" ("HH:mm:ss"), "timestamp".

    [Fact]
    public async Task ParseDate_ValidUtcDate_ExtractsYear()
    {
        var outputs = await new ParseDateComponent().ExecuteAsync(
            new() { ["value"] = "2024-06-15T14:30:45Z" },
            """{"AssumeUtc":true}""",
            default);
        Assert.Equal(2024, (int)outputs["year"]);
    }

    [Fact]
    public async Task ParseDate_ValidUtcDate_ExtractsMonthAndDay()
    {
        var outputs = await new ParseDateComponent().ExecuteAsync(
            new() { ["value"] = "2024-06-15T14:30:45Z" },
            """{"AssumeUtc":true}""",
            default);
        Assert.Equal(6, (int)outputs["month"]);
        Assert.Equal(15, (int)outputs["day"]);
    }

    [Fact]
    public async Task ParseDate_ValidUtcDate_ExtractsTimeString()
    {
        var outputs = await new ParseDateComponent().ExecuteAsync(
            new() { ["value"] = "2024-03-20T09:05:03Z" },
            """{"AssumeUtc":true}""",
            default);
        Assert.Equal("09:05:03", outputs["time"]);
    }

    [Fact]
    public async Task ParseDate_ValidDate_OutputsPositiveTimestamp()
    {
        var outputs = await new ParseDateComponent().ExecuteAsync(
            new() { ["value"] = "2024-06-15T00:00:00Z" },
            """{"AssumeUtc":true}""",
            default);
        Assert.True(Convert.ToInt64(outputs["timestamp"]) > 0);
    }

    [Fact]
    public async Task ParseDate_EmptyInput_UsesCurrentDate()
    {
        var before = DateTime.UtcNow;
        var outputs = await new ParseDateComponent().ExecuteAsync(
            new(), """{"AssumeUtc":true}""", default);
        Assert.Equal(before.Year, (int)outputs["year"]);
    }

    [Fact]
    public async Task ParseDate_InvalidInput_FallsBackToCurrentDate()
    {
        var before = DateTime.UtcNow;
        var outputs = await new ParseDateComponent().ExecuteAsync(
            new() { ["value"] = "not-a-date" },
            """{"AssumeUtc":true}""",
            default);
        Assert.Equal(before.Year, (int)outputs["year"]);
    }

    // ── GetCurrentDateTimeComponent ───────────────────────────────────────────
    // No required inputs. Config keys: Format, UseUtc (PascalCase).
    // Output keys: "dateTime", "formatted", "date", "time", "year", "month",
    //              "day", "hour", "minute", "second", "timestamp".

    private static Task<Dictionary<string, object>> RunGetDateTime(
        Dictionary<string, object> inputs, string config)
        => new GetCurrentDateTimeComponent(null).ExecuteAsync(inputs, config, default);

    [Fact]
    public async Task GetCurrentDateTime_ReturnsAllExpectedOutputKeys()
    {
        var outputs = await RunGetDateTime(new(), """{"UseUtc":true}""");
        foreach (var key in new[] { "dateTime", "formatted", "year", "month", "day",
                                    "hour", "minute", "second", "timestamp" })
        {
            Assert.True(outputs.ContainsKey(key), $"Missing key: {key}");
        }
    }

    [Fact]
    public async Task GetCurrentDateTime_UtcMode_YearMatchesUtcNow()
    {
        var before = DateTime.UtcNow;
        var outputs = await RunGetDateTime(new(), """{"UseUtc":true}""");
        Assert.Equal(before.Year, (int)outputs["year"]);
    }

    [Fact]
    public async Task GetCurrentDateTime_CustomFormat_UsedForFormatted()
    {
        var outputs = await RunGetDateTime(new(), """{"Format":"yyyy","UseUtc":true}""");
        Assert.Equal(DateTime.UtcNow.Year.ToString(), outputs["formatted"]);
    }

    [Fact]
    public async Task GetCurrentDateTime_TimestampIsPositive()
    {
        var outputs = await RunGetDateTime(new(), """{"UseUtc":true}""");
        Assert.True(Convert.ToInt64(outputs["timestamp"]) > 0);
    }
}
