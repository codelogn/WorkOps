namespace WinWork.Core.Scheduling;

/// <summary>
/// Pure calendar math for <see cref="RecurrenceRule"/>. All inputs/outputs are treated as
/// local wall-clock <see cref="DateTime"/>s: the time-of-day from <c>anchor</c> is preserved on
/// every occurrence, so e.g. "daily at 09:00" stays 09:00 across DST transitions. Callers convert
/// to UTC for storage/comparison.
/// </summary>
public static class RecurrenceCalculator
{
    // Hard cap on internal iteration so a malformed rule can never loop forever.
    private const int MaxIterations = 10000;

    /// <summary>
    /// The first occurrence strictly after <paramref name="after"/>, or null if the series has
    /// ended (Count reached / past Until) or the rule is one-time and already past.
    /// </summary>
    public static DateTime? GetNextOccurrence(RecurrenceRule rule, DateTime anchor, DateTime after)
    {
        foreach (var occ in Enumerate(rule, anchor))
        {
            if (occ > after)
                return occ;
        }
        return null;
    }

    /// <summary>
    /// Occurrences in chronological order starting at the first slot &gt;= <paramref name="anchor"/>,
    /// honoring interval, weekday sets, monthly/yearly day rules, and the end range. Lazily evaluated.
    /// </summary>
    public static IEnumerable<DateTime> Enumerate(RecurrenceRule rule, DateTime anchor)
    {
        rule ??= new RecurrenceRule();
        var time = anchor.TimeOfDay;
        int emitted = 0;

        foreach (var occ in GenerateCandidates(rule, anchor, time))
        {
            if (occ < anchor)
                continue;

            if (rule.EndMode == RecurrenceEndMode.Until && rule.Until.HasValue && occ > rule.Until.Value)
                yield break;

            yield return occ;
            emitted++;

            if (rule.EndMode == RecurrenceEndMode.Count && emitted >= Math.Max(rule.Count, 1))
                yield break;
            if (rule.IsOneTime)
                yield break;
        }
    }

    private static IEnumerable<DateTime> GenerateCandidates(RecurrenceRule rule, DateTime anchor, TimeSpan time)
    {
        var interval = rule.EffectiveInterval;
        var date = anchor.Date;

        switch (rule.Frequency)
        {
            case RecurrenceFrequency.None:
                yield return anchor;
                yield break;

            case RecurrenceFrequency.Hourly:
                for (int i = 0; i < MaxIterations; i++)
                    yield return anchor.AddHours((long)i * interval);
                yield break;

            case RecurrenceFrequency.Daily:
                for (int i = 0; i < MaxIterations; i++)
                    yield return date.AddDays((long)i * interval) + time;
                yield break;

            case RecurrenceFrequency.Weekly:
            {
                var weekdays = NormalizeWeekdays(rule.Weekdays, anchor.DayOfWeek);
                // Sunday of the anchor's week, then step interval weeks at a time.
                var weekStart = date.AddDays(-(int)date.DayOfWeek);
                for (int w = 0; w < MaxIterations; w++)
                {
                    var baseDate = weekStart.AddDays((long)w * 7 * interval);
                    foreach (var wd in weekdays)
                        yield return baseDate.AddDays(wd) + time;
                }
                yield break;
            }

            case RecurrenceFrequency.Monthly:
            {
                var startMonth = new DateTime(date.Year, date.Month, 1);
                for (int m = 0; m < MaxIterations; m++)
                {
                    var month = startMonth.AddMonths(m * interval);
                    var day = ResolveMonthDay(rule, month.Year, month.Month, anchor);
                    yield return new DateTime(month.Year, month.Month, day) + time;
                }
                yield break;
            }

            case RecurrenceFrequency.Yearly:
            {
                var targetMonth = rule.Month >= 1 && rule.Month <= 12 ? rule.Month : anchor.Month;
                for (int y = 0; y < MaxIterations; y++)
                {
                    var year = anchor.Year + y * interval;
                    var day = ResolveMonthDay(rule, year, targetMonth, anchor);
                    yield return new DateTime(year, targetMonth, day) + time;
                }
                yield break;
            }
        }
    }

    /// <summary>Distinct weekdays in chronological (Sun..Sat) order; falls back to the anchor's weekday.</summary>
    private static int[] NormalizeWeekdays(List<int> weekdays, DayOfWeek anchorWeekday)
    {
        var set = weekdays
            .Where(d => d >= 0 && d <= 6)
            .Distinct()
            .OrderBy(d => d)
            .ToArray();
        return set.Length > 0 ? set : new[] { (int)anchorWeekday };
    }

    /// <summary>Resolve the day-of-month for a monthly/yearly occurrence, clamped to the month's length.</summary>
    private static int ResolveMonthDay(RecurrenceRule rule, int year, int month, DateTime anchor)
    {
        int daysInMonth = DateTime.DaysInMonth(year, month);

        if (rule.MonthMode == MonthMode.NthWeekday)
            return NthWeekdayOfMonth(year, month, rule.NthWeekday, rule.Nth);

        // DayOfMonth mode: <= 0 means "use the anchor's day".
        int day = rule.DayOfMonth > 0 ? rule.DayOfMonth : anchor.Day;
        return Math.Min(day, daysInMonth);
    }

    /// <summary>
    /// The day number of the Nth (<paramref name="nth"/> = 1..5, or -1 for "last") occurrence of
    /// <paramref name="weekday"/> in the month. If the requested Nth doesn't exist (e.g. a 5th
    /// Monday in a short month), the last matching weekday is used.
    /// </summary>
    private static int NthWeekdayOfMonth(int year, int month, int weekday, int nth)
    {
        weekday = ((weekday % 7) + 7) % 7;
        int daysInMonth = DateTime.DaysInMonth(year, month);
        var firstOfMonth = new DateTime(year, month, 1);
        int offset = (weekday - (int)firstOfMonth.DayOfWeek + 7) % 7;

        var matches = new List<int>();
        for (int d = 1 + offset; d <= daysInMonth; d += 7)
            matches.Add(d);

        if (nth == -1)
            return matches[^1];

        int idx = nth - 1;
        return idx >= 0 && idx < matches.Count ? matches[idx] : matches[^1];
    }
}
