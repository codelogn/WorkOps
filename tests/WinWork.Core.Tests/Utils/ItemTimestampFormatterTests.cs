using System.Globalization;
using WinWork.Core.Utils;

namespace WinWork.Core.Tests.Utils;

public class ItemTimestampFormatterTests
{
    [Fact]
    public void Format_MinValue_ReturnsEmpty()
        => Assert.Equal(string.Empty, ItemTimestampFormatter.Format(DateTime.MinValue));

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public void Format_Kind_UsesLocalTime(DateTimeKind kind)
    {
        var utc = new DateTime(2026, 12, 19, 15, 4, 0, DateTimeKind.Utc);
        var input = kind == DateTimeKind.Local ? utc.ToLocalTime() : DateTime.SpecifyKind(utc, kind);
        Assert.Equal(utc.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture),
            ItemTimestampFormatter.Format(input));
    }
}
