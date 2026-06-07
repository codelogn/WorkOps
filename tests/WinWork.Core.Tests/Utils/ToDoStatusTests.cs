using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class ToDoStatusTests
{
    // --- Normalize: valid inputs pass through ---

    [Theory]
    [InlineData("Not Started")]
    [InlineData("In Progress")]
    [InlineData("On Hold")]
    [InlineData("Completed")]
    public void Normalize_ValidStatus_ReturnsSameCanonical(string status)
    {
        Assert.Equal(status, ToDoStatus.Normalize(status));
    }

    [Theory]
    [InlineData("not started", "Not Started")]
    [InlineData("IN PROGRESS", "In Progress")]
    [InlineData("COMPLETED", "Completed")]
    [InlineData("on hold", "On Hold")]
    public void Normalize_CaseVariants_ReturnCanonical(string input, string expected)
    {
        Assert.Equal(expected, ToDoStatus.Normalize(input));
    }

    // --- Normalize: corrupted ComboBoxItem prefix ---

    [Theory]
    [InlineData("System.Windows.Controls.ComboBoxItem: Not Started", "Not Started")]
    [InlineData("System.Windows.Controls.ComboBoxItem: In Progress", "In Progress")]
    [InlineData("System.Windows.Controls.ComboBoxItem: On Hold", "On Hold")]
    [InlineData("System.Windows.Controls.ComboBoxItem: Completed", "Completed")]
    public void Normalize_CorruptedComboBoxPrefix_ReturnsCanonical(string input, string expected)
    {
        Assert.Equal(expected, ToDoStatus.Normalize(input));
    }

    [Fact]
    public void Normalize_CorruptedPrefix_CaseInsensitive()
    {
        var input = "SYSTEM.WINDOWS.CONTROLS.COMBOBOXITEM: not started";
        Assert.Equal("Not Started", ToDoStatus.Normalize(input));
    }

    // --- Normalize: null / empty / whitespace → "Not Started" ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_NullOrWhitespace_ReturnsNotStarted(string? input)
    {
        Assert.Equal("Not Started", ToDoStatus.Normalize(input));
    }

    // --- Normalize: unrecognized string → "Not Started" ---

    [Theory]
    [InlineData("Unknown")]
    [InlineData("Pending")]
    [InlineData("Done")]
    [InlineData("garbage value 123")]
    public void Normalize_UnknownValue_ReturnsNotStarted(string input)
    {
        Assert.Equal("Not Started", ToDoStatus.Normalize(input));
    }

    // --- IsValid ---

    [Theory]
    [InlineData("Not Started", true)]
    [InlineData("In Progress", true)]
    [InlineData("On Hold", true)]
    [InlineData("Completed", true)]
    [InlineData("not started", true)]
    [InlineData("completed", true)]
    [InlineData("Unknown", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValid_ReturnsExpected(string? input, bool expected)
    {
        Assert.Equal(expected, ToDoStatus.IsValid(input));
    }

    // --- ValidStatuses list ---

    [Fact]
    public void ValidStatuses_ContainsAllExpected()
    {
        Assert.Contains("Not Started", ToDoStatus.ValidStatuses);
        Assert.Contains("In Progress", ToDoStatus.ValidStatuses);
        Assert.Contains("On Hold", ToDoStatus.ValidStatuses);
        Assert.Contains("Completed", ToDoStatus.ValidStatuses);
        Assert.Equal(4, ToDoStatus.ValidStatuses.Length);
    }
}
