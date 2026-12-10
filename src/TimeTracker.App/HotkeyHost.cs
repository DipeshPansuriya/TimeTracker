using System.Runtime.InteropServices;
using System.Windows.Interop;
using TimeTracker.Core;

namespace TimeTracker.App;

/// <summary>
/// Owns the one global shortcut (issue #8). A message-only window receives WM_HOTKEY, so the
/// shortcut works while the widget is hidden and whatever app has focus.
/// </summary>
internal sealed class HotkeyHost : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0x7154;
    private const uint ModNoRepeat = 0x4000;       // holding the keys does not re-fire
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly HwndSource _source;
    private bool _registered;

    public HotkeyHost()
    {
        _source = new HwndSource(new HwndSourceParameters("TimeTrackerHotkey")
        {
            ParentWindow = HwndMessage,
            WindowStyle = 0
        });
        _source.AddHook(OnMessage);
    }

    public event Action? Pressed;

    /// <summary>
    /// Replaces the current shortcut. Null just clears it. False means another program
    /// already owns the combination, so the caller can tell the user.
    /// </summary>
    public bool Register(HotkeyGesture? gesture)
    {
        Unregister();
        if (gesture is null) return true;

        _registered = RegisterHotKey(
            _source.Handle, HotkeyId, (uint)gesture.Modifiers | ModNoRepeat, (uint)gesture.VirtualKey);
        return _registered;
    }

    private void Unregister()
    {
        if (!_registered) return;
        UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
