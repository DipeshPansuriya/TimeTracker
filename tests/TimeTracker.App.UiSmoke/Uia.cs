using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// Drives a window through WPF UI Automation (the same peers a screen reader or an
/// accessibility test tool uses): find a control by type and name, invoke a button, select a
/// radio button, set a text box value. No synthetic keystrokes or mouse events, so it needs no
/// foreground window or real input desktop and cannot flake on focus.
/// </summary>
internal static class Uia
{
    public static AutomationPeer PeerOf(UIElement element)
        => UIElementAutomationPeer.CreatePeerForElement(element)
           ?? throw new InvalidOperationException($"{element.GetType().Name} exposes no automation peer.");

    public static IEnumerable<AutomationPeer> Descendants(AutomationPeer root)
    {
        foreach (var child in root.GetChildren() ?? [])
        {
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }

    /// <summary>Finds the control of this type with this visible name, or fails the test.</summary>
    public static AutomationPeer Find(Window window, AutomationControlType type, string name)
        => Descendants(PeerOf(window)).FirstOrDefault(p =>
               p.GetAutomationControlType() == type && p.GetName() == name)
           ?? throw new Xunit.Sdk.XunitException(
               $"{window.GetType().Name} has no {type} named '{name}' in its UI Automation tree.");

    public static bool Exists(Window window, AutomationControlType type, string name)
        => Descendants(PeerOf(window)).Any(p =>
            p.GetAutomationControlType() == type && p.GetName() == name);

    /// <summary>Clicks a button the way an accessibility client does, then lets the UI settle.</summary>
    public static void Invoke(Window window, string buttonName)
    {
        var peer = Find(window, AutomationControlType.Button, buttonName);
        var invoke = (IInvokeProvider?)peer.GetPattern(PatternInterface.Invoke)
                     ?? throw new Xunit.Sdk.XunitException($"Button '{buttonName}' cannot be invoked.");
        invoke.Invoke();            // queued by WPF at Input priority; Pump runs after it
        StaHost.Pump();
    }

    public static void Select(Window window, string radioName)
    {
        var peer = Find(window, AutomationControlType.RadioButton, radioName);
        var select = (ISelectionItemProvider?)peer.GetPattern(PatternInterface.SelectionItem)
                     ?? throw new Xunit.Sdk.XunitException($"'{radioName}' cannot be selected.");
        select.Select();
        StaHost.Pump();
    }

    public static bool IsSelected(Window window, string radioName)
        => ((ISelectionItemProvider)Find(window, AutomationControlType.RadioButton, radioName)
               .GetPattern(PatternInterface.SelectionItem)!).IsSelected;

    public static bool IsEnabled(Window window, string buttonName)
        => Find(window, AutomationControlType.Button, buttonName).IsEnabled();

    /// <summary>Types into a text box through its Value pattern.</summary>
    public static void SetText(System.Windows.Controls.TextBox box, string text)
    {
        var value = (IValueProvider?)PeerOf(box).GetPattern(PatternInterface.Value)
                    ?? throw new Xunit.Sdk.XunitException("Text box has no Value pattern.");
        value.SetValue(text);
    }

    /// <summary>
    /// Shows a window modally (the way the app opens Settings and Edit) while <paramref name="drive"/>
    /// operates it. A watchdog closes the window if nothing closes it, so a regression fails the
    /// test instead of hanging the CI job. Returns the dialog result.
    /// </summary>
    public static bool? ShowDialogDriven(Window window, Action drive)
    {
        window.ShowActivated = false;
        var dispatcher = Dispatcher.CurrentDispatcher;
        Exception? driveError = null;

        dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            try { drive(); }
            catch (Exception e) { driveError = e; window.Close(); }
        });

        var timedOut = false;
        var watchdog = new DispatcherTimer(DispatcherPriority.Normal, dispatcher)
        {
            Interval = TimeSpan.FromSeconds(15)
        };
        watchdog.Tick += (_, _) => { timedOut = true; watchdog.Stop(); window.Close(); };
        watchdog.Start();

        var result = window.ShowDialog();
        watchdog.Stop();

        if (driveError is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(driveError).Throw();
        Assert.False(timedOut, $"{window.GetType().Name} never closed: the action did not complete the dialog.");
        return result;
    }
}
