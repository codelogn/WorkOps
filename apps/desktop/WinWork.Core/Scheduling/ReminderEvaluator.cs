using WinWork.Models;

namespace WinWork.Core.Scheduling;

/// <summary>
/// The result of advancing a reminder past its current occurrence.
/// </summary>
/// <param name="NextStartAt">The next occurrence to schedule, or null when the series has ended.</param>
/// <param name="SeriesComplete">True when there are no further occurrences (one-time, or Count/Until exhausted).</param>
/// <param name="UpdatedRuleJson">A rewritten recurrence rule to persist (e.g. a decremented Count), or null to leave it unchanged.</param>
public readonly record struct ReminderAdvance(DateTime? NextStartAt, bool SeriesComplete, string? UpdatedRuleJson);

/// <summary>
/// Pure decision logic for firing and advancing schedule-based reminders. Kept free of timers and
/// I/O so it can be unit-tested; the timer/persistence shell lives in the ViewModel/service.
/// </summary>
public static class ReminderEvaluator
{
    /// <summary>
    /// The effective time a reminder should surface: its <c>StartAt</c> minus <c>NotifyBeforeMinutes</c>,
    /// but never earlier than an active snooze. Returns null when the link has no schedule.
    /// </summary>
    public static DateTime? EffectiveNotifyTime(Link link)
    {
        if (!link.StartAt.HasValue)
            return null;

        var notifyAt = link.StartAt.Value.AddMinutes(-Math.Max(0, link.NotifyBeforeMinutes));
        if (link.SnoozedUntil.HasValue && link.SnoozedUntil.Value > notifyAt)
            return link.SnoozedUntil.Value;
        return notifyAt;
    }

    /// <summary>
    /// Whether a schedule-based reminder is due to fire at <paramref name="now"/>.
    /// </summary>
    public static bool IsDue(Link link, DateTime now)
    {
        var notifyTime = EffectiveNotifyTime(link);
        return notifyTime.HasValue && now >= notifyTime.Value;
    }

    /// <summary>
    /// Compute the next state after the current occurrence fires/is dismissed. For one-time items
    /// (or an exhausted Count/Until series) the result is <see cref="ReminderAdvance.SeriesComplete"/>;
    /// otherwise <see cref="ReminderAdvance.NextStartAt"/> holds the next occurrence and, for Count
    /// series, <see cref="ReminderAdvance.UpdatedRuleJson"/> carries the decremented rule.
    /// </summary>
    public static ReminderAdvance ComputeNextState(Link link, DateTime now)
    {
        var rule = RecurrenceRule.Resolve(link.RecurrenceRuleJson, link.RecurrenceKind);

        if (rule.IsOneTime)
            return new ReminderAdvance(null, SeriesComplete: true, UpdatedRuleJson: null);

        // The occurrence that just fired consumes one of a Count-limited series.
        if (rule.EndMode == RecurrenceEndMode.Count && rule.Count <= 1)
            return new ReminderAdvance(null, SeriesComplete: true, UpdatedRuleJson: null);

        var anchor = link.StartAt ?? now;
        var next = RecurrenceCalculator.GetNextOccurrence(rule, anchor, anchor);
        if (next == null)
            return new ReminderAdvance(null, SeriesComplete: true, UpdatedRuleJson: null);

        string? updatedJson = null;
        if (rule.EndMode == RecurrenceEndMode.Count)
        {
            rule.Count -= 1; // consume the occurrence that just fired
            updatedJson = rule.ToJson();
        }

        return new ReminderAdvance(next, SeriesComplete: false, updatedJson);
    }
}
