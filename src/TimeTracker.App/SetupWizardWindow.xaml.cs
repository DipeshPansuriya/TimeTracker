using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TimeTracker.Core;

namespace TimeTracker.App;

/// <summary>
/// Shown once, on the very first start (issue #9), instead of dropping straight into the
/// morning prompt with defaults nobody chose. Collects only what changes the day's maths:
/// usual start, full-day length and working days. Everything else lives in Settings.
/// </summary>
public partial class SetupWizardWindow : Window
{
    private readonly Dictionary<DayOfWeek, CheckBox> _days = [];

    public SetupWizardWindow()
    {
        InitializeComponent();

        DayOfWeek[] mondayFirst =
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
             DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];
        foreach (var day in mondayFirst)
        {
            var box = new CheckBox
            {
                Content = day.ToString()[..3],
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 13,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = day.ToString(),
                IsChecked = WorkingHoursPolicy.Default.WorkingDays.Contains(day)
            };
            _days[day] = box;
            DayGrid.Children.Add(box);
        }

        var defaults = WorkingHoursPolicy.Default;
        StartBox.Text = defaults.DefaultStart.ToString("HH:mm", CultureInfo.InvariantCulture);
        FullDayBox.Text = defaults.FullDay.ToString(@"hh\:mm", CultureInfo.InvariantCulture);

        Loaded += (_, _) => { StartBox.Focus(); StartBox.SelectAll(); };
    }

    /// <summary>The answered policy, or null when the user chose to keep the defaults.</summary>
    public WorkingHoursPolicy? Policy { get; private set; }

    private void OnFinish(object sender, RoutedEventArgs e)
    {
        if (!TimeEntry.TryParse(StartBox.Text, out var start))
        {
            Fail($"'{StartBox.Text}' is not a time. Try 09:00 or 0900.", StartBox);
            return;
        }

        if (!FirstRunSetup.TryParseDuration(FullDayBox.Text, out var full))
        {
            Fail($"'{FullDayBox.Text}' is not a length of time. Try 08:30 or 8.", FullDayBox);
            return;
        }

        var days = _days.Where(d => d.Value.IsChecked == true).Select(d => d.Key).ToList();
        if (!FirstRunSetup.TryBuildPolicy(start, full, days, out var policy, out var error))
        {
            Fail(error!, FullDayBox);
            return;
        }

        Policy = policy;
        DialogResult = true;
    }

    private void OnSkip(object sender, RoutedEventArgs e)
    {
        Policy = null;
        DialogResult = true;
    }

    private void Fail(string message, Control focus)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
        focus.Focus();
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }
}
