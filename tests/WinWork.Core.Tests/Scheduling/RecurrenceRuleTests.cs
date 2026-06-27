using WinWork.Core.Scheduling;

namespace WinWork.Core.Tests.Scheduling;

public class RecurrenceRuleTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    public void Parse_NullOrBlankOrInvalid_ReturnsOneTime(string? json)
    {
        var rule = RecurrenceRule.Parse(json);
        Assert.Equal(RecurrenceFrequency.None, rule.Frequency);
        Assert.True(rule.IsOneTime);
    }

    [Fact]
    public void ToJson_Parse_RoundTripsAllFields()
    {
        var original = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Weekly,
            Interval = 2,
            Weekdays = new() { 1, 3, 5 },
            MonthMode = MonthMode.NthWeekday,
            DayOfMonth = 15,
            Nth = -1,
            NthWeekday = 4,
            Month = 6,
            EndMode = RecurrenceEndMode.Count,
            Count = 10,
            Until = new DateTime(2026, 12, 31, 9, 0, 0),
        };

        var restored = RecurrenceRule.Parse(original.ToJson());

        Assert.Equal(original.Frequency, restored.Frequency);
        Assert.Equal(original.Interval, restored.Interval);
        Assert.Equal(original.Weekdays, restored.Weekdays);
        Assert.Equal(original.MonthMode, restored.MonthMode);
        Assert.Equal(original.DayOfMonth, restored.DayOfMonth);
        Assert.Equal(original.Nth, restored.Nth);
        Assert.Equal(original.NthWeekday, restored.NthWeekday);
        Assert.Equal(original.Month, restored.Month);
        Assert.Equal(original.EndMode, restored.EndMode);
        Assert.Equal(original.Count, restored.Count);
        Assert.Equal(original.Until, restored.Until);
    }

    [Theory]
    [InlineData(0, RecurrenceFrequency.None)]
    [InlineData(1, RecurrenceFrequency.Hourly)]
    [InlineData(2, RecurrenceFrequency.Daily)]
    [InlineData(3, RecurrenceFrequency.Weekly)]
    [InlineData(4, RecurrenceFrequency.Monthly)]
    [InlineData(5, RecurrenceFrequency.Yearly)]
    [InlineData(99, RecurrenceFrequency.None)]
    public void FromLegacyKind_MapsToFrequency(int kind, RecurrenceFrequency expected)
    {
        Assert.Equal(expected, RecurrenceRule.FromLegacyKind(kind).Frequency);
    }

    [Fact]
    public void Resolve_JsonPresent_UsesJsonOverLegacy()
    {
        var json = new RecurrenceRule { Frequency = RecurrenceFrequency.Monthly }.ToJson();
        var rule = RecurrenceRule.Resolve(json, legacyKind: 2 /* Daily */);
        Assert.Equal(RecurrenceFrequency.Monthly, rule.Frequency);
    }

    [Fact]
    public void Resolve_JsonAbsent_FallsBackToLegacyKind()
    {
        var rule = RecurrenceRule.Resolve(null, legacyKind: 3 /* Weekly */);
        Assert.Equal(RecurrenceFrequency.Weekly, rule.Frequency);
    }

    [Fact]
    public void EffectiveInterval_NeverBelowOne()
    {
        Assert.Equal(1, new RecurrenceRule { Interval = 0 }.EffectiveInterval);
        Assert.Equal(1, new RecurrenceRule { Interval = -5 }.EffectiveInterval);
        Assert.Equal(4, new RecurrenceRule { Interval = 4 }.EffectiveInterval);
    }
}
