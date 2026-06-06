using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

public class CronSchedulerServiceTests
{
    [Theory]
    [InlineData("* * * * *")]    // every minute
    [InlineData("*/5 * * * *")] // every 5 minutes
    [InlineData("0 0 * * *")]   // midnight daily
    [InlineData("0 12 * * 1")]  // Monday noon
    [InlineData("30 6 1 * *")]  // 1st of month at 6:30
    public void ValidateCronExpression_ValidExpressions_ReturnsTrueWithNoError(string expr)
    {
        var valid = CronSchedulerService.ValidateCronExpression(expr, out var errorMessage);
        Assert.True(valid);
        Assert.Null(errorMessage);
    }

    [Fact]
    public void ValidateCronExpression_NullExpression_ReturnsFalseWithMessage()
    {
        var valid = CronSchedulerService.ValidateCronExpression(null!, out var errorMessage);
        Assert.False(valid);
        Assert.NotNull(errorMessage);
    }

    [Fact]
    public void ValidateCronExpression_EmptyString_ReturnsFalseWithMessage()
    {
        var valid = CronSchedulerService.ValidateCronExpression("", out var errorMessage);
        Assert.False(valid);
        Assert.NotNull(errorMessage);
    }

    [Fact]
    public void ValidateCronExpression_WhitespaceOnly_ReturnsFalseWithMessage()
    {
        var valid = CronSchedulerService.ValidateCronExpression("   ", out var errorMessage);
        Assert.False(valid);
        Assert.NotNull(errorMessage);
    }

    [Theory]
    [InlineData("invalid")]           // too few fields
    [InlineData("99 * * * *")]        // minute > 59
    [InlineData("* 25 * * *")]        // hour > 23
    [InlineData("* * * 13 *")]        // month > 12
    [InlineData("* * * * 8")]         // day of week > 7
    [InlineData("a b c d e")]         // non-numeric fields
    public void ValidateCronExpression_InvalidExpressions_ReturnsFalseWithMessage(string expr)
    {
        var valid = CronSchedulerService.ValidateCronExpression(expr, out var errorMessage);
        Assert.False(valid);
        Assert.NotNull(errorMessage);
    }
}
