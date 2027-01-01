using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using TimeTracker.Core;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// Issue #4, automated part of the manual walkthrough. Each test opens a real window on the
/// WPF dispatcher with seeded data, operates it through UI Automation (not keystrokes) and
/// asserts what is on screen and what happens. It still does NOT judge looks, layout, focus
/// order or DPI: those stay with a person (see README.md in this folder).
/// </summary>
public sealed class WindowInteractionTests : IDisposable
{
    /// <summary>Runs after every test, also a failed one.</summary>
    public void Dispose() => StaHost.CloseWindows();

    private static T Named<T>(Window window, string name) where T : class
        => Assert.IsAssignableFrom<T>(window.FindName(name));

    private static Window Open(Window window)
    {
        window.ShowActivated = false;
        window.Show();
        StaHost.Pump();
        Assert.True(window.IsLoaded, $"{window.GetType().Name} did not finish loading.");
        return window;
    }

    private static void Dispose(Window window)
    {
        window.Close();
        StaHost.Pump();
    }

    // ── Settings ──────────────────────────────────────────────────────────────

    [Fact]
    public void Settings_shows_the_saved_values_and_its_controls_are_reachable_by_ui_automation() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var window = Open(new SettingsWindow(data.Model));

        foreach (var button in new[] { "Reset to defaults", "Cancel", "Save" })
            Assert.True(Uia.IsEnabled(window, button), $"Button '{button}' is missing or disabled.");

        foreach (var radio in new[] { "Never", "Every 30 min", "Hourly", "Every 2 hours" })
            Assert.True(Uia.Exists(window, AutomationControlType.RadioButton, radio), $"No '{radio}' option.");

        Assert.Equal(data.Model.Policy.HalfDay.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
            Named<TextBox>(window, "HalfDayBox").Text);
        Assert.Equal(data.Model.Policy.FullDay.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
            Named<TextBox>(window, "FullDayBox").Text);

        // Exactly the saved reminder interval is selected.
        var minutes = (int)(data.Model.Preferences.NudgeInterval?.TotalMinutes ?? 0);
        var expected = minutes switch { 30 => "Every 30 min", 120 => "Every 2 hours", 0 => "Never", _ => "Hourly" };
        foreach (var radio in new[] { "Never", "Every 30 min", "Hourly", "Every 2 hours" })
            Assert.Equal(radio == expected, Uia.IsSelected(window, radio));

        // Seven working-day tick boxes, one per weekday.
        Assert.Equal(7, Named<Panel>(window, "DayGrid").Children.Count);

        Dispose(window);
    });

    [Fact]
    public void Settings_reset_restores_the_defaults_and_save_stores_a_changed_reminder() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var window = new SettingsWindow(data.Model);

        var result = Uia.ShowDialogDriven(window, () =>
        {
            Uia.Select(window, "Every 30 min");
            Assert.True(Uia.IsSelected(window, "Every 30 min"));
            Assert.False(Uia.IsSelected(window, "Hourly"));

            Uia.Invoke(window, "Reset to defaults");
            Assert.True(Uia.IsSelected(window, "Hourly"));     // the default is hourly

            Uia.Select(window, "Every 2 hours");
            Uia.Invoke(window, "Save");                         // closes the dialog with true
        });

        Assert.True(result);
        Assert.Equal(TimeSpan.FromHours(2), data.Model.Preferences.NudgeInterval);
    });

    [Fact]
    public void Settings_rejects_a_half_day_longer_than_the_full_day_and_stays_open() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var window = Open(new SettingsWindow(data.Model));

        Uia.SetText(Named<TextBox>(window, "HalfDayBox"), "10:00");
        Uia.SetText(Named<TextBox>(window, "FullDayBox"), "08:30");
        Uia.Invoke(window, "Save");     // must show the error, not throw or close

        var error = Named<TextBlock>(window, "ErrorText");
        Assert.Equal(Visibility.Visible, error.Visibility);
        Assert.Contains("must be shorter", error.Text);
        Assert.True(window.IsVisible);
        Dispose(window);
    });

    // ── Summary: day, week, month ─────────────────────────────────────────────

    [Fact]
    public void Summary_renders_headline_figures_for_day_week_and_month() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var window = Open(new SummaryWindow(data.Model));
        var heading = Named<TextBlock>(window, "HeadingText");
        var range = Named<TextBlock>(window, "RangeText");
        var kpis = Named<ItemsControl>(window, "KpiList");
        var days = Named<ItemsControl>(window, "DaysList");
        var tasks = Named<ItemsControl>(window, "TasksList");
        var tasksSection = Named<FrameworkElement>(window, "TasksSection");

        // Day (opens here): today's headline figures and the two seeded activities.
        Assert.Equal("Today", heading.Text);
        Assert.NotEmpty(range.Text);
        Assert.True(kpis.Items.Count > 0, "Day view has no headline figures.");
        Assert.Equal(2, tasks.Items.Count);
        Assert.Equal(Visibility.Visible, tasksSection.Visibility);
        Assert.True(Uia.IsSelected(window, "Day"));

        // Week: Monday 24 Aug to today.
        Uia.Select(window, "Week");
        var (weekFrom, _) = data.Model.WeekOf(data.Model.Today);
        Assert.Equal($"Week of {weekFrom.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}", heading.Text);
        Assert.Contains("day(s) recorded", range.Text);
        Assert.True(kpis.Items.Count > 0, "Week view has no headline figures.");
        Assert.True(days.Items.Count > 0, "Week view lists no days.");
        Assert.NotEqual(Visibility.Visible, tasksSection.Visibility);

        // Month: August 2026, with the earlier weekdays seeded.
        Uia.Select(window, "Month");
        var (monthFrom, _) = data.Model.MonthOf(data.Model.Today);
        Assert.Equal(monthFrom.ToString("MMMM yyyy", CultureInfo.CurrentCulture), heading.Text);
        Assert.True(kpis.Items.Count > 0, "Month view has no headline figures.");
        Assert.True(days.Items.Count >= 10, $"Month view lists only {days.Items.Count} day(s).");

        // And back to Day.
        Uia.Select(window, "Day");
        Assert.Equal("Today", heading.Text);
        Dispose(window);
    });

    [Fact]
    public void Summary_open_day_short_of_the_full_day_shows_what_remains() => StaHost.Run(() =>
    {
        using var data = new TestData();             // started 09:05, 30 min break, now 15:30
        var window = Open(new SummaryWindow(data.Model));

        var texts = Texts(window).ToList();
        Assert.Contains("REMAINING", texts);
        Assert.Contains("02:35", texts);
        Assert.DoesNotContain("Exactly on target", texts);
        Dispose(window);
    });

    private static IEnumerable<string> Texts(DependencyObject root)
    {
        if (root is TextBlock block) yield return block.Text;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var text in Texts(VisualTreeHelper.GetChild(root, i))) yield return text;
    }

    [Fact]
    public void Summary_previous_today_and_next_move_through_time_without_error() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var window = Open(new SummaryWindow(data.Model));
        var heading = Named<TextBlock>(window, "HeadingText");
        var kpis = Named<ItemsControl>(window, "KpiList");

        Assert.False(Uia.IsEnabled(window, "Next >"), "Cannot look into the future.");

        Uia.Invoke(window, "< Previous");
        Assert.NotEqual("Today", heading.Text);
        Assert.True(Uia.IsEnabled(window, "Next >"));
        Assert.True(kpis.Items.Count > 0);

        Uia.Invoke(window, "Next >");
        Assert.Equal("Today", heading.Text);
        Assert.False(Uia.IsEnabled(window, "Next >"));

        // The same on the other two periods.
        foreach (var tab in new[] { "Week", "Month" })
        {
            Uia.Select(window, tab);
            var current = heading.Text;
            Uia.Invoke(window, "< Previous");
            Assert.NotEqual(current, heading.Text);
            Uia.Invoke(window, "Today");
            Assert.Equal(current, heading.Text);
        }
        Dispose(window);
    });

    // ── Edit activity ─────────────────────────────────────────────────────────

    [Fact]
    public void Edit_shows_a_finished_task_and_a_running_task_correctly() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var done = data.Model.Log.Activities.First(a => !a.IsRunning);
        var running = data.Model.Log.Current!;

        var finished = Open(new EditActivityWindow(done));
        Assert.Equal(done.Title, Named<TextBox>(finished, "TitleBox").Text);
        Assert.Equal(done.Customer, Named<TextBox>(finished, "CustomerBox").Text);
        Assert.Equal(done.Start.ToString("HH:mm"), Named<TextBox>(finished, "StartBox").Text);
        Assert.Equal(done.End!.Value.ToString("HH:mm"), Named<TextBox>(finished, "EndBox").Text);
        Assert.True(Uia.IsEnabled(finished, "Save"));
        Dispose(finished);

        var live = Open(new EditActivityWindow(running));
        Assert.Equal(running.Title, Named<TextBox>(live, "TitleBox").Text);
        Assert.Equal(string.Empty, Named<TextBox>(live, "EndBox").Text);
        Assert.Contains("STILL RUNNING", Named<TextBlock>(live, "EndLabel").Text);
        Dispose(live);
    });

    [Fact]
    public void Edit_day_mode_hides_the_task_fields_and_labels_the_clock_fields() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var window = Open(new EditActivityWindow(data.Model.Day));

        foreach (var hidden in new[] { "TitleBox", "CustomerBox", "DescriptionBox", "StatusPanel" })
            Assert.Equal(Visibility.Collapsed, Named<FrameworkElement>(window, hidden).Visibility);

        Assert.Equal("TIME IN", Named<TextBlock>(window, "StartLabel").Text);
        Assert.Contains("TIME OUT", Named<TextBlock>(window, "EndLabel").Text);
        Assert.Equal("Edit today's hours", Named<TextBlock>(window, "HeadingText").Text);
        Dispose(window);
    });

    [Fact]
    public void Edit_rejects_a_bad_time_then_saves_a_corrected_title() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var done = data.Model.Log.Activities.First(a => !a.IsRunning);
        var window = new EditActivityWindow(done);

        var result = Uia.ShowDialogDriven(window, () =>
        {
            // A bad time shows an error and keeps the dialog open.
            Uia.SetText(Named<TextBox>(window, "StartBox"), "banana");
            Uia.Invoke(window, "Save");
            var error = Named<TextBlock>(window, "ErrorText");
            Assert.Equal(Visibility.Visible, error.Visibility);
            Assert.Contains("not a time", error.Text);
            Assert.True(window.IsVisible);

            // Correct it and save.
            Uia.SetText(Named<TextBox>(window, "StartBox"), done.Start.ToString("HH:mm"));
            Uia.SetText(Named<TextBox>(window, "TitleBox"), "Renamed by smoke test");
            Uia.Invoke(window, "Save");
        });

        Assert.True(result);
        Assert.Equal("Renamed by smoke test", window.TaskTitle);
        Assert.Equal(TimeOnly.FromDateTime(done.Start), window.Start);
    });

    // ── Start-of-day prompt (location choice incl. client visit) ──────────────

    [Fact]
    public void StartDay_offers_office_home_and_client_and_reports_the_chosen_one() => StaHost.Run(() =>
    {
        var window = new StartDayWindow("Good morning", "What time did you start working?",
            new TimeOnly(9, 0), showLocation: true);
        Open(window);

        Assert.Equal(WorkLocation.Office, window.SelectedLocation);       // default
        Uia.Select(window, "Client");
        Assert.Equal(WorkLocation.Client, window.SelectedLocation);
        Uia.Select(window, "Home");
        Assert.Equal(WorkLocation.Home, window.SelectedLocation);
        Dispose(window);
    });
}
