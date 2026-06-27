using WinWork.Core.Scheduling;

namespace WinWork.Core.Tests.Scheduling;

public class RecurrenceCalculatorTests
{
    private static readonly DateTime Nine = new(2026, 1, 1, 9, 0, 0); // Thursday 2026-01-01 09:00

    // ── One-time ────────────────────────────────────────────────────────────
    [Fact]
    public void OneTime_BeforeAnchor_ReturnsAnchor()
    {
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.None };
        var next = RecurrenceCalculator.GetNextOccurrence(rule, Nine, Nine.AddDays(-1));
        Assert.Equal(Nine, next);
    }

    [Fact]
    public void OneTime_AtOrAfterAnchor_ReturnsNull()
    {
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.None };
        Assert.Null(RecurrenceCalculator.GetNextOccurrence(rule, Nine, Nine));
    }

    // ── Hourly / Daily ──────────────────────────────────────────────────────
    [Fact]
    public void Hourly_AdvancesByInterval()
    {
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.Hourly, Interval = 2 };
        Assert.Equal(Nine.AddHours(2), RecurrenceCalculator.GetNextOccurrence(rule, Nine, Nine));
    }

    [Fact]
    public void Daily_Interval1_NextIsNextDay()
    {
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.Daily };
        Assert.Equal(Nine.AddDays(1), RecurrenceCalculator.GetNextOccurrence(rule, Nine, Nine));
    }

    [Fact]
    public void Daily_Interval3_SkipsTwoDays()
    {
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.Daily, Interval = 3 };
        Assert.Equal(Nine.AddDays(3), RecurrenceCalculator.GetNextOccurrence(rule, Nine, Nine));
    }

    // ── Weekly ──────────────────────────────────────────────────────────────
    [Fact]
    public void Weekly_MonWedFri_EndAfter3_FiresThreeThenStops()
    {
        var monday = new DateTime(2026, 1, 5, 9, 0, 0); // Monday
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Weekly,
            Weekdays = new() { 1, 3, 5 },
            EndMode = RecurrenceEndMode.Count,
            Count = 3,
        };

        var occ = RecurrenceCalculator.Enumerate(rule, monday).ToList();
        Assert.Equal(
            new[]
            {
                new DateTime(2026, 1, 5, 9, 0, 0),  // Mon
                new DateTime(2026, 1, 7, 9, 0, 0),  // Wed
                new DateTime(2026, 1, 9, 9, 0, 0),  // Fri
            },
            occ);

        // After the last (3rd) occurrence the series is exhausted.
        Assert.Null(RecurrenceCalculator.GetNextOccurrence(rule, monday, new DateTime(2026, 1, 9, 9, 0, 0)));
    }

    [Fact]
    public void Weekly_AnchorNotOnPattern_FirstIsNextMatchingSlot()
    {
        var tuesday = new DateTime(2026, 1, 6, 9, 0, 0); // Tuesday, not in the set
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Weekly,
            Weekdays = new() { 1, 3, 5 }, // Mon/Wed/Fri
        };

        var first = RecurrenceCalculator.Enumerate(rule, tuesday).First();
        Assert.Equal(new DateTime(2026, 1, 7, 9, 0, 0), first); // Wednesday
    }

    [Fact]
    public void Weekly_EmptyWeekdays_UsesAnchorWeekday()
    {
        var wednesday = new DateTime(2026, 1, 7, 9, 0, 0);
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.Weekly };
        Assert.Equal(wednesday.AddDays(7), RecurrenceCalculator.GetNextOccurrence(rule, wednesday, wednesday));
    }

    // ── Monthly ─────────────────────────────────────────────────────────────
    [Fact]
    public void Monthly_DayOfMonth31_ClampsToShortMonth()
    {
        var jan31 = new DateTime(2026, 1, 31, 9, 0, 0);
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Monthly,
            MonthMode = MonthMode.DayOfMonth,
            DayOfMonth = 31,
        };

        var next = RecurrenceCalculator.GetNextOccurrence(rule, jan31, jan31);
        Assert.Equal(new DateTime(2026, 2, 28, 9, 0, 0), next); // Feb 2026 has 28 days
    }

    [Fact]
    public void Monthly_NthWeekday_SecondTuesday()
    {
        var jan13 = new DateTime(2026, 1, 13, 9, 0, 0); // 2nd Tuesday of Jan 2026
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Monthly,
            MonthMode = MonthMode.NthWeekday,
            Nth = 2,
            NthWeekday = 2, // Tuesday
        };

        var next = RecurrenceCalculator.GetNextOccurrence(rule, jan13, jan13);
        Assert.Equal(new DateTime(2026, 2, 10, 9, 0, 0), next); // 2nd Tuesday of Feb 2026
    }

    [Fact]
    public void Monthly_FifthWeekdayAbsent_UsesLast()
    {
        var feb6 = new DateTime(2026, 2, 6, 9, 0, 0); // first Friday of Feb 2026
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Monthly,
            MonthMode = MonthMode.NthWeekday,
            Nth = 5,
            NthWeekday = 5, // Friday — Feb 2026 has only 4 Fridays
        };

        var first = RecurrenceCalculator.Enumerate(rule, feb6).First();
        Assert.Equal(new DateTime(2026, 2, 27, 9, 0, 0), first); // last Friday
    }

    [Fact]
    public void Monthly_NthWeekday_LastUsingMinusOne()
    {
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Monthly,
            MonthMode = MonthMode.NthWeekday,
            Nth = -1,
            NthWeekday = 5, // last Friday
        };
        var anchor = new DateTime(2026, 1, 30, 9, 0, 0); // last Friday of Jan 2026
        var first = RecurrenceCalculator.Enumerate(rule, anchor).First();
        Assert.Equal(new DateTime(2026, 1, 30, 9, 0, 0), first);
    }

    // ── Yearly ──────────────────────────────────────────────────────────────
    [Fact]
    public void Yearly_Feb29_ClampsOnNonLeapYear()
    {
        var leap = new DateTime(2024, 2, 29, 9, 0, 0);
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Yearly,
            MonthMode = MonthMode.DayOfMonth,
            DayOfMonth = 29,
            Month = 2,
        };

        var next = RecurrenceCalculator.GetNextOccurrence(rule, leap, leap);
        Assert.Equal(new DateTime(2025, 2, 28, 9, 0, 0), next);
    }

    // ── End range ───────────────────────────────────────────────────────────
    [Fact]
    public void Until_StopsAfterTheBoundary_Inclusive()
    {
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Daily,
            EndMode = RecurrenceEndMode.Until,
            Until = new DateTime(2026, 1, 3, 9, 0, 0),
        };

        var occ = RecurrenceCalculator.Enumerate(rule, Nine).ToList();
        Assert.Equal(3, occ.Count); // Jan 1, 2, 3 (3 == until, included)
        Assert.Equal(new DateTime(2026, 1, 3, 9, 0, 0), occ[^1]);
        Assert.Null(RecurrenceCalculator.GetNextOccurrence(rule, Nine, new DateTime(2026, 1, 3, 9, 0, 0)));
    }

    [Fact]
    public void Count_Exhausted_ReturnsNull()
    {
        var rule = new RecurrenceRule
        {
            Frequency = RecurrenceFrequency.Daily,
            EndMode = RecurrenceEndMode.Count,
            Count = 2,
        };

        Assert.Equal(Nine.AddDays(1), RecurrenceCalculator.GetNextOccurrence(rule, Nine, Nine));
        Assert.Null(RecurrenceCalculator.GetNextOccurrence(rule, Nine, Nine.AddDays(1)));
    }

    // ── DST ─────────────────────────────────────────────────────────────────
    [Fact]
    public void Daily_AcrossSpringForward_KeepsLocalNineAm()
    {
        // US Eastern spring-forward is 2026-03-08. Wall-clock 09:00 must stay 09:00.
        var anchor = new DateTime(2026, 3, 7, 9, 0, 0);
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.Daily };

        var next = RecurrenceCalculator.GetNextOccurrence(rule, anchor, anchor);
        Assert.Equal(new DateTime(2026, 3, 8, 9, 0, 0), next);
        Assert.Equal(TimeSpan.FromHours(9), next!.Value.TimeOfDay);
    }

    [Fact]
    public void Daily_AcrossFallBack_KeepsLocalNineAm()
    {
        // US Eastern fall-back is 2026-11-01.
        var anchor = new DateTime(2026, 10, 31, 9, 0, 0);
        var rule = new RecurrenceRule { Frequency = RecurrenceFrequency.Daily };

        var next = RecurrenceCalculator.GetNextOccurrence(rule, anchor, anchor);
        Assert.Equal(new DateTime(2026, 11, 1, 9, 0, 0), next);
        Assert.Equal(TimeSpan.FromHours(9), next!.Value.TimeOfDay);
    }

    // ── Legacy mapping behaves like the old simple recurrence ────────────────
    [Fact]
    public void LegacyWeekly_AdvancesSevenDays()
    {
        var rule = RecurrenceRule.FromLegacyKind(3); // Weekly, empty weekdays
        var anchor = new DateTime(2026, 1, 7, 9, 0, 0); // Wednesday
        Assert.Equal(anchor.AddDays(7), RecurrenceCalculator.GetNextOccurrence(rule, anchor, anchor));
    }
}
