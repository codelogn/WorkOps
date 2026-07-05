using WinWork.Core.Utils;

namespace WinWork.Core.Tests.Utils;

public class HotkeyGestureParserTests
{
    [Theory]
    [InlineData("Ctrl+Shift+W", true, true, false, false, "W")]
    [InlineData("Ctrl+Shift+B", true, true, false, false, "B")]
    [InlineData("Ctrl+Alt+L", true, false, true, false, "L")]
    [InlineData("Win+Shift+F5", false, true, false, true, "F5")]
    [InlineData("Alt+9", false, false, true, false, "D9")]
    public void TryParse_ValidGestures_ParsesFlagsAndKey(
        string text, bool ctrl, bool shift, bool alt, bool win, string key)
    {
        Assert.True(HotkeyGestureParser.TryParse(text, out var gesture));
        Assert.NotNull(gesture);
        Assert.Equal(ctrl, gesture!.Control);
        Assert.Equal(shift, gesture.Shift);
        Assert.Equal(alt, gesture.Alt);
        Assert.Equal(win, gesture.Windows);
        Assert.Equal(key, gesture.Key);
    }

    [Theory]
    [InlineData("ctrl + shift + w")]
    [InlineData("CONTROL+SHIFT+w")]
    [InlineData(" Ctrl+Shift+W ")]
    public void TryParse_IsCaseAndWhitespaceInsensitive(string text)
    {
        Assert.True(HotkeyGestureParser.TryParse(text, out var gesture));
        Assert.Equal("Ctrl+Shift+W", gesture!.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("W")]                 // no modifier
    [InlineData("Ctrl+Shift")]        // no key
    [InlineData("Ctrl+W+B")]          // two keys
    [InlineData("Ctrl+")]             // trailing separator
    [InlineData("Ctrl+F25")]          // F-key out of range
    [InlineData("Ctrl+F0")]           // F-key out of range
    [InlineData("Ctrl+Esc")]          // unsupported named key
    [InlineData("Ctrl+ß")]            // non-ASCII letter
    public void TryParse_InvalidGestures_ReturnsFalse(string? text)
    {
        Assert.False(HotkeyGestureParser.TryParse(text, out var gesture));
        Assert.Null(gesture);
    }

    [Fact]
    public void ToString_ProducesCanonicalModifierOrder()
    {
        Assert.True(HotkeyGestureParser.TryParse("shift+win+alt+ctrl+f12", out var gesture));
        Assert.Equal("Ctrl+Shift+Alt+Win+F12", gesture!.ToString());
    }

    [Fact]
    public void TryParse_DigitKey_MapsToWpfDigitName()
    {
        Assert.True(HotkeyGestureParser.TryParse("Ctrl+0", out var gesture));
        Assert.Equal("D0", gesture!.Key);
    }
}
