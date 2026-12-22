using System.Windows.Controls;
using TimeTracker.Core;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// Smoke test: every screen can be constructed, loaded on a real WPF dispatcher with seeded
/// data, and closed without an exception. It proves the XAML parses, the styles resolve and
/// the code-behind survives its first render. It does NOT prove layout, colour, focus or
/// keyboard behaviour, and it is not a substitute for a person using the app (issue #4).
/// </summary>
public sealed class WindowLoadTests : IDisposable
{
    /// <summary>Runs after every test, also a failed one.</summary>
    public void Dispose() => StaHost.CloseWindows();

    /// <summary>Guard against a false green: a failure on the UI thread must reach the test.</summary>
    [Fact]
    public void The_harness_reports_a_failure_from_the_ui_thread()
        => Assert.Throws<InvalidOperationException>(
            () => StaHost.Run(() => throw new InvalidOperationException("boom")));

    [Fact]
    public void MainWindow_widget_loads_bound_to_data() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var widget = new MainWindow();
        widget.Bind(data.Model);
        StaHost.LoadAndClose(widget);
    });

    [Fact]
    public void SettingsWindow_loads() => StaHost.Run(() =>
    {
        using var data = new TestData();
        StaHost.LoadAndClose(new SettingsWindow(data.Model));
    });

    [Fact]
    public void SummaryWindow_loads_day_week_and_month() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var window = new SummaryWindow(data.Model);   // opens on Day
        window.ShowActivated = false;
        window.Show();
        StaHost.Pump();
        Assert.True(window.IsLoaded);

        foreach (var tab in new[] { "TabWeek", "TabMonth", "TabDay" })
        {
            var button = Assert.IsType<RadioButton>(window.FindName(tab));
            button.IsChecked = true;                  // raises Checked, which re-renders
            StaHost.Pump();
            Assert.True(window.ActualHeight > 0, $"{tab} left the window empty.");
        }

        window.Close();
        StaHost.Pump();
    });

    [Fact]
    public void EditActivityWindow_loads_for_a_task_and_for_the_day() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var running = data.Model.Log.Current!;
        var done = data.Model.Log.Activities.First(a => !a.IsRunning);

        StaHost.LoadAndClose(new EditActivityWindow(running));
        StaHost.LoadAndClose(new EditActivityWindow(done));
        StaHost.LoadAndClose(new EditActivityWindow(data.Model.Day));
    });

    [Fact]
    public void ReviewWindow_loads() => StaHost.Run(() =>
    {
        using var data = new TestData();
        StaHost.LoadAndClose(new ReviewWindow(data.Model));
    });

    [Fact]
    public void StartDayWindow_loads_as_morning_prompt_and_as_unclosed_day() => StaHost.Run(() =>
    {
        StaHost.LoadAndClose(new StartDayWindow("Good morning", "What time did you start working?",
            new TimeOnly(9, 0), showLocation: true));
        StaHost.LoadAndClose(new StartDayWindow("Tuesday was never closed", "What time did you finish that day?",
            new TimeOnly(18, 0), showLocation: false));
    });

    [Fact]
    public void SetupWizardWindow_loads() => StaHost.Run(()
        => StaHost.LoadAndClose(new SetupWizardWindow()));

    [Fact]
    public void NewTaskWindow_loads_with_and_without_a_customer() => StaHost.Run(() =>
    {
        StaHost.LoadAndClose(new NewTaskWindow(null));
        StaHost.LoadAndClose(new NewTaskWindow("Acme", ["Acme", "Globex"]));
    });
}
