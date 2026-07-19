using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class ToDoCompletedFilterTests
{
    private static readonly DateTime Now = new(2026, 7, 18, 12, 0, 0, DateTimeKind.Utc);

    // --- Both toggles off: everything is visible regardless of status/date ---

    [Theory]
    [InlineData("Completed")]
    [InlineData("Not Started")]
    [InlineData("In Progress")]
    [InlineData(null)]
    public void IsVisible_BothTogglesOff_AlwaysVisible(string? status)
    {
        var result = ToDoCompletedFilter.IsVisible(
            status, Now.AddYears(-5), hideCompleted: false, recentCompletedOnly: false, Now);
        Assert.True(result);
    }

    // --- hideCompleted: hides Completed, shows everything else ---

    [Fact]
    public void IsVisible_HideCompleted_CompletedRow_ReturnsFalse()
    {
        var result = ToDoCompletedFilter.IsVisible(
            "Completed", Now, hideCompleted: true, recentCompletedOnly: false, Now);
        Assert.False(result);
    }

    [Theory]
    [InlineData("Not Started")]
    [InlineData("In Progress")]
    [InlineData("On Hold")]
    public void IsVisible_HideCompleted_NonCompletedRow_ReturnsTrue(string status)
    {
        var result = ToDoCompletedFilter.IsVisible(
            status, Now, hideCompleted: true, recentCompletedOnly: false, Now);
        Assert.True(result);
    }

    // --- recentCompletedOnly: only Completed rows within the window ---

    [Fact]
    public void IsVisible_RecentCompletedOnly_CompletedWithinWindow_ReturnsTrue()
    {
        var result = ToDoCompletedFilter.IsVisible(
            "Completed", Now.AddDays(-3), hideCompleted: false, recentCompletedOnly: true, Now, recentDays: 7);
        Assert.True(result);
    }

    [Fact]
    public void IsVisible_RecentCompletedOnly_CompletedOutsideWindow_ReturnsFalse()
    {
        var result = ToDoCompletedFilter.IsVisible(
            "Completed", Now.AddDays(-8), hideCompleted: false, recentCompletedOnly: true, Now, recentDays: 7);
        Assert.False(result);
    }

    [Fact]
    public void IsVisible_RecentCompletedOnly_ExactlyAtBoundary_ReturnsTrue()
    {
        // updatedAt == now - recentDays is inclusive (>=)
        var result = ToDoCompletedFilter.IsVisible(
            "Completed", Now.AddDays(-7), hideCompleted: false, recentCompletedOnly: true, Now, recentDays: 7);
        Assert.True(result);
    }

    [Theory]
    [InlineData("Not Started")]
    [InlineData("In Progress")]
    [InlineData("On Hold")]
    public void IsVisible_RecentCompletedOnly_NonCompletedRow_ReturnsFalseRegardlessOfDate(string status)
    {
        var result = ToDoCompletedFilter.IsVisible(
            status, Now, hideCompleted: false, recentCompletedOnly: true, Now, recentDays: 7);
        Assert.False(result);
    }

    // --- Precedence: recentCompletedOnly wins over hideCompleted when both are true ---

    [Fact]
    public void IsVisible_BothTogglesOn_RecentCompletedTakesPrecedence_ShowsRecentCompleted()
    {
        var result = ToDoCompletedFilter.IsVisible(
            "Completed", Now.AddDays(-1), hideCompleted: true, recentCompletedOnly: true, Now, recentDays: 7);
        Assert.True(result);
    }

    [Fact]
    public void IsVisible_BothTogglesOn_OldCompleted_StillHidden()
    {
        var result = ToDoCompletedFilter.IsVisible(
            "Completed", Now.AddDays(-30), hideCompleted: true, recentCompletedOnly: true, Now, recentDays: 7);
        Assert.False(result);
    }

    // --- Custom recentDays ---

    [Fact]
    public void IsVisible_CustomRecentDays_RespectsWindow()
    {
        var withinCustomWindow = ToDoCompletedFilter.IsVisible(
            "Completed", Now.AddDays(-2), hideCompleted: false, recentCompletedOnly: true, Now, recentDays: 1);
        Assert.False(withinCustomWindow);

        var withinDefaultWindow = ToDoCompletedFilter.IsVisible(
            "Completed", Now.AddHours(-12), hideCompleted: false, recentCompletedOnly: true, Now, recentDays: 1);
        Assert.True(withinDefaultWindow);
    }
}
