using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Data.Sqlite;
using TimeTracker.Core;
using TimeTracker.Storage;
using Forms = System.Windows.Forms;

namespace TimeTracker.App;

public partial class App : System.Windows.Application
{
    private TimeTrackerDatabase? _database;
    private Forms.NotifyIcon? _tray;
    private MainWindow? _widget;
    private WidgetViewModel? _model;
    private DispatcherTimer? _tick;
    private HotkeyHost? _hotkey;
    private bool _prompting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            _database = TimeTrackerDatabase.OpenDefault();
        }
        // The database is the whole application. Failing loudly beats starting up in a
        // state where the user believes hours are being recorded and they are not. Every
        // failure OpenDefault can produce (file access, DPAPI key unwrap, SQLite open or
        // migrate) is named here; anything else is a bug and surfaces as a crash.
        catch (IOException ex) { FailStartup(ex); return; }
        catch (UnauthorizedAccessException ex) { FailStartup(ex); return; }
        catch (CryptographicException ex) { FailStartup(ex); return; }
        catch (SqliteException ex) { FailStartup(ex); return; }
        catch (InvalidOperationException ex) { FailStartup(ex); return; }
        catch (ArgumentException ex) { FailStartup(ex); return; }

        var repo = new TimesheetRepository(_database);
        _model = new WidgetViewModel(repo);
        _model.Notify += ShowBalloon;

        BuildTray();

        _hotkey = new HotkeyHost();
        _hotkey.Pressed += StartTaskFromHotkey;
        _model.SettingsSaved += ApplyHotkey;
        ApplyHotkey();

        _widget = new MainWindow { DataContext = _model };
        _widget.Bind(_model);
        PositionBottomRight(_widget);
        _widget.Show();

        // Every 30 seconds. Nothing accumulates between ticks — each one recomputes from
        // the clock — so a missed tick or a sleeping machine costs nothing.
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _tick.Tick += (_, _) =>
        {
            _model.Refresh();

            // The timer keeps ticking while a prompt is open; without this they stack up.
            if (_prompting) return;
            _prompting = true;
            try
            {
                if (_model.NudgeIsDue()) AskWhatYouAreWorkingOn();
                if (_model.LocationNoteIsDue()) AskForLocationNote();
            }
            finally
            {
                _prompting = false;
            }
        };
        _tick.Start();

        // Before the morning prompt, so its default start time is the one the user just gave.
        RunFirstRunWizard();

        AskAboutUnclosedDay();
        AskToStartTheDay();
    }

    /// <summary>(Re)registers the global new-task shortcut from the saved settings (issue #8).</summary>
    private void ApplyHotkey()
    {
        if (_model is null || _hotkey is null) return;

        var gesture = _model.Preferences.NewTaskHotkey;
        if (!_hotkey.Register(gesture))
            ShowBalloon("Shortcut not available",
                $"{gesture} is already used by another program. Pick a different one in Settings.");
    }

    /// <summary>
    /// The global shortcut: opens the new-task dialog without the widget. Only one such
    /// dialog is ever open; a second press just brings it forward.
    /// </summary>
    private void StartTaskFromHotkey()
    {
        if (_model is null) return;

        if (Windows.OfType<NewTaskWindow>().FirstOrDefault() is { } open)
        {
            open.Activate();
            return;
        }

        _model.Refresh();
        if (!_model.DayStarted && !_model.DayComplete) AskToStartTheDay();

        if (!_model.CanTrack)
        {
            ShowBalloon("Time tracker",
                _model.DayComplete ? "Today is already complete." : "Start your day first.");
            return;
        }

        var dialog = new NewTaskWindow(_model.Log.CurrentCustomer, _model.RecentCustomers())
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true          // it is opened from another app, so it must appear on top
        };

        if (dialog.ShowDialog() == true)
            _model.StartTask(dialog.TaskTitle, dialog.Customer, dialog.Description);
    }

    /// <summary>
    /// Issue #9: a brand-new install asks three questions once, rather than starting the
    /// morning prompt on defaults. Closing the window counts as keeping the defaults.
    /// </summary>
    private void RunFirstRunWizard()
    {
        if (_model is null || !_model.IsFirstRun()) return;

        var wizard = new SetupWizardWindow();
        wizard.ShowDialog();
        _model.CompleteFirstRun(wizard.Policy);
        Log($"firstRun wizard answered={wizard.Policy is not null}");
    }

    /// <summary>
    /// The "you didn't close Tuesday" prompt. The widget never invents a time out — it asks,
    /// and the user states it.
    /// </summary>
    private void AskAboutUnclosedDay()
    {
        if (_model?.UnclosedDay() is not { } stale) return;

        var dialog = new StartDayWindow(
            title: $"{stale:dddd d MMMM} was never closed",
            question: "What time did you finish that day?",
            defaultTime: new TimeOnly(18, 0),
            showLocation: false);

        if (dialog.ShowDialog() == true)
            _model.CloseUnclosedDay(stale, stale.ToDateTime(dialog.SelectedTime));
    }

    /// <summary>The one question of the day (§2), pre-filled from the configured default.</summary>
    private void AskToStartTheDay()
    {
        if (_model is null) return;

        var storedTimeIn = _model.Day.StartedAt?.ToString("HH:mm") ?? "none";
        Log($"policy.DefaultStart={_model.Policy.DefaultStart:HH\\:mm} " +
            $"fullDay={_model.Policy.FullDay} dayStarted={_model.DayStarted} " +
            $"storedTimeIn={storedTimeIn}");

        if (_model.DayStarted) return;

        if (!_model.Policy.IsWorkingDay(DateOnly.FromDateTime(DateTime.Now)))
            return;   // not a configured working day — stay quiet

        var dialog = new StartDayWindow(
            title: "Good morning",
            question: "What time did you start working?",
            defaultTime: _model.Policy.DefaultStart,
            showLocation: true);

        var confirmed = dialog.ShowDialog();
        Log($"startDialog result={confirmed} selected={dialog.SelectedTime:HH\\:mm}");

        if (confirmed == true)
            _model.StartDay(
                DateTime.Today.Add(dialog.SelectedTime.ToTimeSpan()),
                dialog.SelectedLocation);
    }

    private void FailStartup(Exception ex)
    {
        System.Windows.MessageBox.Show(
            $"The local database could not be opened, so nothing can be recorded.\n\n{ex.Message}",
            "Time tracker", MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(1);
    }

    /// <summary>
    /// Appends a line to %LOCALAPPDATA%\TimeTracker\app.log.
    /// </summary>
    /// <remarks>
    /// A desktop application that misbehaves on someone else's machine is undiagnosable
    /// without one of these. Deliberately plain text, in the data folder, and never
    /// throwing — a logging failure must not take the widget down.
    /// </remarks>
    internal static void Log(string message)
    {
        try
        {
            var path = Path.Join(TimeTrackerDatabase.DefaultDirectory, "app.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Diagnostics are never worth crashing for.
        }
        catch (UnauthorizedAccessException)
        {
            // Same: an unwritable log folder must not stop the widget.
        }
    }

    /// <summary>
    /// The optional reminder from §8. Answering "continue" writes nothing at all — the
    /// whole point is that an unchanged day costs one click and leaves no record behind.
    /// </summary>
    private void AskWhatYouAreWorkingOn()
    {
        if (_model is null) return;

        var prompt = NudgePrompt.For(_model.Log.Current?.Title);

        var answer = System.Windows.MessageBox.Show(
            prompt.Message,
            "Time tracker",
            prompt.OffersCancel ? MessageBoxButton.YesNoCancel : MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        _model.NudgeAnswered();

        if (answer != MessageBoxResult.Cancel && prompt.OpensNewTask(answer == MessageBoxResult.Yes))
        {
            ShowWidget();
            _widget?.StartNewTask();
        }
    }

    /// <summary>
    /// §5: arriving at the office after midday having been elsewhere needs an explanation.
    /// Yes opens a box to type it; No records that it was asked; "Later" in the box asks
    /// again after <see cref="LocationNotePrompt.PutOffFor"/>.
    /// </summary>
    private void AskForLocationNote()
    {
        if (_model is null) return;

        var answer = System.Windows.MessageBox.Show(
            "You reached the office after midday, having started somewhere else." +
            Environment.NewLine + Environment.NewLine +
            "Add a note explaining why? HRMS usually wants one.",
            "Time tracker", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer == MessageBoxResult.Yes)
        {
            var dialog = new LocationNoteWindow();
            if (dialog.ShowDialog() == true) _model.SetLocationNote(dialog.Note);
            else _model.PutOffLocationNote();
        }
        else
        {
            _model.SetLocationNote("(no reason given)");
        }
    }

    private void BuildTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show widget", null, (_, _) => ShowWidget());
        // Reachable all day, not only when finishing: corrections are usually noticed
        // mid-afternoon, and a review you can only open by ending the day is one people
        // work around instead of using.
        menu.Items.Add("Review / edit today", null, (_, _) => ShowReview());
        menu.Items.Add("Day, week and month report", null, (_, _) => ShowSummary());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Settings", null, (_, _) => ShowSettings());
        menu.Items.Add("Complete day", null, (_, _) => { _model?.CompleteDay(); ShowWidget(); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());

        _tray = new Forms.NotifyIcon
        {
            Icon = LoadAppIcon(),
            Visible = true,
            Text = "Time tracker",
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += (_, _) => ShowWidget();
    }

    /// <summary>The embedded app mark, at the size the tray actually wants.</summary>
    /// <remarks>
    /// Asking for <c>SystemInformation.SmallIconSize</c> matters: the .ico carries several
    /// frames, and letting the runtime choose yields a scaled-down 32px frame that looks
    /// soft at tray scale. Falls back to the system icon rather than throwing - a missing
    /// icon must never stop the day being tracked.
    /// </remarks>
    private static Icon LoadAppIcon()
    {
        try
        {
            using var stream = typeof(App).Assembly
                .GetManifestResourceStream("TimeTracker.App.app.ico");
            if (stream is not null)
                return new Icon(stream, Forms.SystemInformation.SmallIconSize);
        }
        catch (IOException)
        {
            // Fall through to the system icon below.
        }
        catch (ArgumentException)
        {
            // Unreadable or malformed icon resource: same fall-through.
        }
        catch (Win32Exception)
        {
            // GDI could not create the icon: same fall-through.
        }

        return SystemIcons.Application;
    }

    /// <summary>Brief §1 setup, reachable at any time rather than only on first run.</summary>
    private void ShowSettings()
    {
        if (_model is null) return;
        new SettingsWindow(_model) { Owner = _widget }.ShowDialog();
    }

    private void ShowSummary()
    {
        if (_model is null) return;
        _model.Refresh();
        new SummaryWindow(_model).Show();
    }

    private void ShowReview()
    {
        if (_model is null) return;
        ShowWidget();
        var review = new ReviewWindow(_model) { Owner = _widget };
        if (review.ShowDialog() == true) _model.CompleteDay();
    }

    private void ShowWidget()
    {
        if (_widget is null) return;
        _model?.Refresh();
        _widget.Show();
        _widget.Activate();
    }

    private void ShowBalloon(string title, string message)
        => _tray?.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.Info);

    /// <summary>
    /// First placement: bottom right of the primary display, using the widget's measured
    /// height rather than a guess. From then on <see cref="WidgetPlacer"/> owns position, so
    /// the widget stays on whichever monitor it is dragged to (issue #1).
    /// </summary>
    private static void PositionBottomRight(Window window)
    {
        var area = SystemParameters.WorkArea;
        var height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        window.Left = area.Right - window.Width - 16;
        window.Top = Math.Max(area.Top + 8, area.Bottom - height - 12);

        WidgetPlacer.Attach(window);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tick?.Stop();
        _hotkey?.Dispose();
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        _database?.Dispose();
        base.OnExit(e);
    }
}
