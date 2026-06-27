using WinWork.Core.Scheduling;
using WinWork.Models;

namespace WinWork.Core.Tests.Scheduling;

public class ReminderEvaluatorTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 9, 0, 0);

    private static Link Scheduled(RecurrenceRule? rule = null, int legacyKind = 0) => new()
    {
        Type = LinkType.ToDo,
        Name = "Task",
        StartAt = Start,
        RecurrenceKind = legacyKind,
        RecurrenceRuleJson = rule?.ToJson(),
    };

    // ── ComputeNextState ─────────────────────────────────────────────────────
    [Fact]
    public void ComputeNextState_OneTime_IsComplete()
    {
        var result = ReminderEvaluator.ComputeNextState(Scheduled(), DateTime.Now);
        Assert.True(result.SeriesComplete);
        Assert.Null(result.NextStartAt);
    }

    [Fact]
    public void ComputeNextState_Daily_AdvancesOneDay()
    {
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.Daily };
        var result = ReminderEvaluator.ComputeNextState(Scheduled(rule), DateTime.Now);
        Assert.False(result.SeriesComplete);
        Assert.Equal(Start.AddDays(1), result.NextStartAt);
    }

    [Fact]
    public void ComputeNextState_LegacyKind_AdvancesWithoutJson()
    {
        var result = ReminderEvaluator.ComputeNextState(Scheduled(legacyKind: 2 /* Daily */), DateTime.Now);
        Assert.False(result.SeriesComplete);
        Assert.Equal(Start.AddDays(1), result.NextStartAt);
    }

    [Fact]
    public void ComputeNextState_CountSeries_DecrementsThenCompletes()
    {
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Daily,
            EndMode = RecurrenceEndMode.Count,
            Count = 2,
        };

        // First advance: one occurrence remains, rule rewritten with Count = 1.
        var first = ReminderEvaluator.ComputeNextState(Scheduled(rule), DateTime.Now);
        Assert.False(first.SeriesComplete);
        Assert.Equal(Start.AddDays(1), first.NextStartAt);
        Assert.NotNull(first.UpdatedRuleJson);
        Assert.Equal(1, RecurrenceRule.Parse(first.UpdatedRuleJson).Count);

        // Advancing the final occurrence completes the series.
        var lastLink = Scheduled(RecurrenceRule.Parse(first.UpdatedRuleJson));
        lastLink.StartAt = first.NextStartAt;
        var second = ReminderEvaluator.ComputeNextState(lastLink, DateTime.Now);
        Assert.True(second.SeriesComplete);
        Assert.Null(second.NextStartAt);
    }

    [Fact]
    public void ComputeNextState_UntilExhausted_IsComplete()
    {
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Daily,
            EndMode = RecurrenceEndMode.Until,
            Until = Start, // no occurrence strictly after the anchor falls within the range
        };
        var result = ReminderEvaluator.ComputeNextState(Scheduled(rule), DateTime.Now);
        Assert.True(result.SeriesComplete);
        Assert.Null(result.NextStartAt);
    }

    // ── EffectiveNotifyTime / IsDue ──────────────────────────────────────────
    [Fact]
    public void EffectiveNotifyTime_SubtractsNotifyBefore()
    {
        var link = Scheduled();
        link.NotifyBeforeMinutes = 15;
        Assert.Equal(Start.AddMinutes(-15), ReminderEvaluator.EffectiveNotifyTime(link));
    }

    [Fact]
    public void EffectiveNotifyTime_SnoozeOverridesEarlierNotifyTime()
    {
        var link = Scheduled();
        link.NotifyBeforeMinutes = 15;
        link.SnoozedUntil = Start.AddMinutes(30);
        Assert.Equal(Start.AddMinutes(30), ReminderEvaluator.EffectiveNotifyTime(link));
    }

    [Fact]
    public void EffectiveNotifyTime_NoSchedule_IsNull()
    {
        var link = new Link { Type = LinkType.ToDo, Name = "x" };
        Assert.Null(ReminderEvaluator.EffectiveNotifyTime(link));
    }

    [Fact]
    public void IsDue_TrueAtOrAfterNotifyTime()
    {
        var link = Scheduled();
        Assert.False(ReminderEvaluator.IsDue(link, Start.AddMinutes(-1)));
        Assert.True(ReminderEvaluator.IsDue(link, Start));
        Assert.True(ReminderEvaluator.IsDue(link, Start.AddMinutes(1)));
    }
}
