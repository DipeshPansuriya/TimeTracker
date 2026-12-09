using System.Globalization;

namespace TimeTracker.Core;

/// <summary>Modifier bits, numerically identical to Win32 <c>MOD_ALT/CONTROL/SHIFT/WIN</c> for RegisterHotKey.</summary>
[Flags]
public enum HotkeyModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

/// <summary>
/// A global keyboard shortcut such as <c>Ctrl+Alt+T</c> (issue #8). Parsing and formatting
/// live here so they are testable; only the RegisterHotKey call itself is in the app.
/// </summary>
/// <param name="Modifiers">At least one of Ctrl, Alt or Win is required.</param>
/// <param name="VirtualKey">Win32 virtual-key code: ASCII for A-Z and 0-9, 0x70-0x7B for F1-F12.</param>
public sealed record HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    public static HotkeyGesture Default { get; } =
        new(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 'T');

    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = Default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var modifiers = HotkeyModifiers.None;
        int? key = null;

        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries))
        {
            switch (raw.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL": modifiers |= HotkeyModifiers.Ctrl; continue;
                case "ALT": modifiers |= HotkeyModifiers.Alt; continue;
                case "SHIFT": modifiers |= HotkeyModifiers.Shift; continue;
                case "WIN" or "WINDOWS": modifiers |= HotkeyModifiers.Win; continue;
            }

            if (key is not null || ParseKey(raw) is not { } vk) return false;   // two keys, or unknown
            key = vk;
        }

        // Shift alone would hijack ordinary typing of capitals; a bare key would hijack the key.
        if (key is null || (modifiers & ~HotkeyModifiers.Shift) == HotkeyModifiers.None) return false;

        gesture = new HotkeyGesture(modifiers, key.Value);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(VirtualKey is >= 0x70 and <= 0x7B
            ? "F" + (VirtualKey - 0x6F).ToString(CultureInfo.InvariantCulture)
            : ((char)VirtualKey).ToString());
        return string.Join('+', parts);
    }

    private static int? ParseKey(string token)
    {
        var t = token.ToUpperInvariant();

        if (t.Length == 1 && (t[0] is >= 'A' and <= 'Z' || t[0] is >= '0' and <= '9')) return t[0];

        if (t.Length is 2 or 3 && t[0] == 'F'
            && int.TryParse(t[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            && n is >= 1 and <= 12)
            return 0x6F + n;

        return null;
    }
}
