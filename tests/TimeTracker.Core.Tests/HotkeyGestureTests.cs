using TimeTracker.Core;

namespace TimeTracker.Core.Tests;

public sealed class HotkeyGestureTests
{
    [Fact]
    public void TheDefault_IsCtrlAltT()
    {
        Assert.Equal("Ctrl+Alt+T", HotkeyGesture.Default.ToString());
        Assert.Equal(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, HotkeyGesture.Default.Modifiers);
        Assert.Equal('T', HotkeyGesture.Default.VirtualKey);
    }

    [Theory]
    [InlineData("Ctrl+Alt+T", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 'T')]
    [InlineData("ctrl + shift + n", HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 'N')]
    [InlineData("Control+Alt+7", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, '7')]
    [InlineData("Win+Alt+K", HotkeyModifiers.Win | HotkeyModifiers.Alt, 'K')]
    [InlineData("Alt+F9", HotkeyModifiers.Alt, 0x78)]
    public void ValidGesturesParse(string text, HotkeyModifiers mods, int vk)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var g));
        Assert.Equal(mods, g.Modifiers);
        Assert.Equal(vk, g.VirtualKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("T")]                 // no modifier: would steal plain typing
    [InlineData("Shift+T")]           // shift alone is still plain typing
    [InlineData("Ctrl+Alt")]          // no key
    [InlineData("Ctrl+Alt+T+Y")]      // two keys
    [InlineData("Ctrl+Banana")]
    [InlineData("Ctrl+F13")]
    public void InvalidGesturesAreRejected(string? text)
        => Assert.False(HotkeyGesture.TryParse(text, out _));

    [Theory]
    [InlineData("Ctrl+Alt+T")]
    [InlineData("Ctrl+Shift+Alt+Win+F12")]
    [InlineData("Alt+0")]
    public void FormattingRoundTrips(string text)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var g));
        Assert.Equal(text, g.ToString());
        Assert.True(HotkeyGesture.TryParse(g.ToString(), out var again));
        Assert.Equal(g, again);
    }

    [Fact]
    public void Win32ModifierBitsMatchRegisterHotKey()
    {
        Assert.True(HotkeyGesture.TryParse("Alt+Ctrl+Shift+Win+A", out var g));
        Assert.Equal(1u | 2u | 4u | 8u, (uint)g.Modifiers);
    }
}
