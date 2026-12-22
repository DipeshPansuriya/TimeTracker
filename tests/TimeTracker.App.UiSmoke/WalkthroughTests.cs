using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using TimeTracker.Core;
using AppClass = TimeTracker.App.App;
using Condition = System.Windows.Automation.Condition;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// Issue #4: one picture of every screen, and the two pop-ups opened for real. The pop-ups are
/// raised by calling the app's own private methods (what its 30-second timer calls) and are
/// answered through UI Automation, not keystrokes. The timer wiring itself is not exercised.
/// What each pop-up said is also written to <c>observations.txt</c>.
/// </summary>
public sealed class WalkthroughTests : IDisposable
{
    /// <summary>Runs after every test, also a failed one.</summary>
    public void Dispose() => StaHost.CloseWindows();

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    // Standard message box button ids.
    private const string Cancel = "2", Yes = "6", No = "7";

    [Fact]
    public void Screens_are_photographed() => StaHost.Run(() =>
    {
        using var data = new TestData(liveClock: true);
        Capture.Note($"run started {DateTime.Now:yyyy-MM-dd HH:mm} (runner local time)");

        Photograph(new SettingsWindow(data.Model), "settings");

        // Any window still open when a step fails is closed by Dispose.
        var summary = new SummaryWindow(data.Model) { ShowActivated = false };
        summary.Show();
        StaHost.Pump();
        Capture.Wpf(summary, "summary-day");
        Uia.Select(summary, "Week");
        Capture.Wpf(summary, "summary-week");
        Uia.Select(summary, "Month");
        Capture.Wpf(summary, "summary-month");
        summary.Close();

        Photograph(new EditActivityWindow(data.Model.Log.Activities.First(a => !a.IsRunning)), "edit-task-finished");
        Photograph(new EditActivityWindow(data.Model.Log.Current!), "edit-task-running");
        Photograph(new EditActivityWindow(data.Model.Day), "edit-day");
    });

    [Fact]
    public void Hourly_nudge_with_a_running_task_opens_and_both_answers_work()
    {
        using var data = new TestData(liveClock: true);
        using var app = new AppUnderTest(data.Model);

        var shown = app.Raise("AskWhatYouAreWorkingOn");
        var box = WaitForPopUp();
        Capture.PopUp(box, "nudge-running-task");
        Capture.Note($"nudge, running task: {Describe(box)}");
        Press(box, Yes);
        Finish(shown);
        Assert.Equal("Write report", data.Model.Log.Current?.Title);    // Yes keeps it running

        shown = app.Raise("AskWhatYouAreWorkingOn");
        Press(WaitForPopUp(), No);
        CancelNewTask("nudge-no-opens-new-task");                         // No asks for the next task
        Finish(shown);
    }

    [Fact]
    public void Hourly_nudge_with_no_task_starts_one_on_yes()
    {
        using var data = new TestData(liveClock: true);
        var tomorrow = DateTime.Today.AddDays(1);
        data.Repo.SaveDay(WorkDay.Started(tomorrow.AddHours(9))
            .AtLocation(WorkLocation.Office, tomorrow.AddHours(9)));
        var model = data.NewModel(() => tomorrow.AddHours(11));
        Assert.Null(model.Log.Current);
        using var app = new AppUnderTest(model);

        // "Start one now?": Yes opens New task.
        var shown = app.Raise("AskWhatYouAreWorkingOn");
        var box = WaitForPopUp();
        Capture.PopUp(box, "nudge-no-task");
        Capture.Note($"nudge, no task: {Describe(box)}");
        Assert.DoesNotContain("keeps it running", Describe(box), StringComparison.Ordinal);
        Press(box, Yes);
        CancelNewTask("nudge-no-task-yes-opens-new-task");
        Finish(shown);

        // No just closes: the method returns, which it cannot while a dialog is up.
        shown = app.Raise("AskWhatYouAreWorkingOn");
        Press(WaitForPopUp(), No);
        Finish(shown);
    }

    [Fact]
    public void Client_visit_note_can_be_typed_and_saved()
    {
        using var data = new TestData(liveClock: true);
        var model = LateOfficeArrival(data);
        using var app = new AppUnderTest(model);

        var shown = app.Raise("AskForLocationNote");
        var box = WaitForPopUp();
        Capture.PopUp(box, "location-note-prompt");
        Capture.Note($"location note: {Describe(box)}");
        Press(box, Yes);
        WaitFor<LocationNoteWindow>(window =>
        {
            Capture.Wpf(window, "location-note-box");

            // Saving nothing keeps the window open and says why.
            Uia.Invoke(window, "Save note");
            Assert.True(window.IsVisible);
            var error = (TextBlock)window.FindName("ErrorText");
            Assert.Equal(Visibility.Visible, error.Visibility);

            // Typing a reason takes the complaint away, without pressing anything.
            Uia.SetText((TextBox)window.FindName("NoteBox"), "  Customer site visit  ");
            StaHost.Pump();
            Assert.Equal(Visibility.Collapsed, error.Visibility);
            Capture.Wpf(window, "location-note-typed");
            Uia.Invoke(window, "Save note");
        });
        Finish(shown);

        Assert.Equal("Customer site visit", model.Day.Note);
        Assert.Equal("Customer site visit", data.Repo.LoadDay(model.Day.Date)!.Note);
        Assert.False(model.NeedsLocationNote());
        Assert.False(model.LocationNoteIsDue());
        Assert.False(model.DayComplete);            // noting a visit does not end the day
    }

    [Fact]
    public void Client_visit_note_put_off_does_not_return_on_the_next_tick()
    {
        using var data = new TestData(liveClock: true);
        var model = LateOfficeArrival(data);
        using var app = new AppUnderTest(model);
        Assert.True(model.LocationNoteIsDue());

        var shown = app.Raise("AskForLocationNote");
        Press(WaitForPopUp(), Yes);
        WaitFor<LocationNoteWindow>(window => Uia.Invoke(window, "Later"));
        Finish(shown);

        Assert.Null(model.Day.Note);
        Assert.True(model.NeedsLocationNote());
        Assert.False(model.LocationNoteIsDue());
        Assert.False(model.DayComplete);
    }

    [Fact]
    public void Client_visit_note_declined_is_not_asked_again()
    {
        using var data = new TestData(liveClock: true);
        var model = LateOfficeArrival(data);
        using var app = new AppUnderTest(model);

        var shown = app.Raise("AskForLocationNote");
        Press(WaitForPopUp(), No);
        Finish(shown);

        Assert.False(model.NeedsLocationNote());
    }

    // ── helpers ───────────────────────────────────────────────────────────────

    /// <summary>A client morning, then the office at 13:30, seen at 14:00 today.</summary>
    private static WidgetViewModel LateOfficeArrival(TestData data)
    {
        var today = DateTime.Today;
        data.Repo.SaveDay(WorkDay.Started(today.AddHours(9))
            .AtLocation(WorkLocation.Client, today.AddHours(9))
            .AtLocation(WorkLocation.Office, today.AddHours(13).AddMinutes(30)));
        var model = data.NewModel(() => today.AddHours(14));
        Assert.True(model.NeedsLocationNote());
        return model;
    }

    private static void Photograph(Window window, string name)
    {
        window.ShowActivated = false;
        window.Show();
        StaHost.Pump();
        Capture.Wpf(window, name);
        window.Close();
        StaHost.Pump();
    }

    /// <summary>Points the running <see cref="AppClass"/> at demo data and a widget, then puts it back.</summary>
    private sealed class AppUnderTest : IDisposable
    {
        private object? _oldModel, _oldWidget;
        private MainWindow? _widget;
        private readonly List<Task> _raised = [];

        public AppUnderTest(WidgetViewModel model) => StaHost.Run(() =>
        {
            var app = System.Windows.Application.Current;
            Capture.Note("windows already open before the pop-up: " +
                         string.Join(", ", app.Windows.Cast<Window>().Where(w => w.IsVisible)
                             .Select(w => w.GetType().Name).DefaultIfEmpty("none")));

            // Not shown: it is Topmost and would sit over the pop-ups. The app shows it itself
            // when it needs it.
            _widget = new MainWindow { DataContext = model, ShowActivated = false };
            _widget.Bind(model);

            // The harness's App has started for real, so its 30-second timer could raise a
            // second pop-up in the middle of a test.
            (Field("_tick").GetValue(app) as DispatcherTimer)?.Stop();

            _oldModel = Field("_model").GetValue(app);
            _oldWidget = Field("_widget").GetValue(app);
            Field("_model").SetValue(app, model);
            Field("_widget").SetValue(app, _widget);
        });

        /// <summary>Calls a private App method; the task completes once every dialog it opened is closed.</summary>
        public Task Raise(string method)
        {
            var target = typeof(AppClass).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(target);
            StaHost.CloseWindows();         // nothing in front of the pop-up
            var shown = Task.Run(() => StaHost.Run(() => target.Invoke(System.Windows.Application.Current, null)));
            _raised.Add(shown);
            return shown;
        }

        /// <summary>Dismisses whatever a failed test left open, then puts the App back.</summary>
        public void Dispose()
        {
            var clock = Stopwatch.StartNew();
            bool LeftOpen() => FindPopUp() is not null || _raised.Any(t => !t.IsCompleted);

            while (LeftOpen() && clock.Elapsed < Patience)
            {
                if (FindPopUp() is { } box) Dismiss(box);
                StaHost.CloseWindows();
                SpinWait.SpinUntil(() => !LeftOpen(), TimeSpan.FromSeconds(1));
            }

            if (LeftOpen()) Capture.Note("CLEANUP FAILED: a pop-up or dialog is still open.");

            StaHost.Run(() =>
            {
                Field("_model").SetValue(System.Windows.Application.Current, _oldModel);
                Field("_widget").SetValue(System.Windows.Application.Current, _oldWidget);
            });
            StaHost.CloseWindows();
        }

        private static FieldInfo Field(string name)
            => typeof(AppClass).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
               ?? throw new Xunit.Sdk.XunitException($"App has no field {name}.");
    }

    /// <summary>
    /// The app's message box, or null. It is a top-level window, or a child of the window
    /// that owns it, so both levels of this process's windows are searched.
    /// </summary>
    private static AutomationElement? FindPopUp()
    {
        var popUp = new AndCondition(
            new PropertyCondition(AutomationElement.ClassNameProperty, "#32770"),
            new PropertyCondition(AutomationElement.NameProperty, "Time tracker"));

        return AutomationElement.RootElement
            .FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ProcessIdProperty, Environment.ProcessId))
            .Cast<AutomationElement>()
            .Select(window => FindIn(window, popUp))
            .FirstOrDefault(found => found is not null);
    }

    private static AutomationElement? FindIn(AutomationElement window, Condition popUp)
    {
        try
        {
            return window.FindFirst(TreeScope.Element | TreeScope.Children, popUp);
        }
        catch (ElementNotAvailableException)
        {
            return null;                // closed while being searched
        }
    }

    private static void ToFront(AutomationElement box)
    {
        try
        {
            box.SetFocus();
        }
        catch (InvalidOperationException)
        {
            // Windows may refuse focus; invoking the button does not depend on it.
        }
    }

    private static AutomationElement WaitForPopUp()
    {
        AutomationElement? found = null;
        // Waits for its buttons too: a box can be found a moment before it has any.
        Assert.True(SpinWait.SpinUntil(() => (found = FindPopUp()) is not null
                                             && Button(found, No) is not null, Patience),
            "The pop-up never appeared.");
        ToFront(found!);
        return found!;
    }

    private static string Describe(AutomationElement box)
        => string.Join(" | ", box
            .FindAll(TreeScope.Children, Condition.TrueCondition)
            .Cast<AutomationElement>()
            .Where(e => e.Current.ControlType == ControlType.Text || e.Current.ControlType == ControlType.Button)
            .Select(e => e.Current.Name.ReplaceLineEndings(" ")));

    private static AutomationElement? Button(AutomationElement box, string buttonId)
    {
        try
        {
            return box.FindFirst(TreeScope.Children,
                new PropertyCondition(AutomationElement.AutomationIdProperty, buttonId));
        }
        catch (ElementNotAvailableException)
        {
            return null;                // the box has closed
        }
    }

    private static void Click(AutomationElement box, string buttonId)
    {
        try
        {
            ToFront(box);
            if (Button(box, buttonId) is { } button)
                ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        }
        catch (ElementNotAvailableException)
        {
            // The box closed between being found and being used; the caller checks that it went.
        }
    }

    /// <summary>Invokes the button until the box goes: a click on an inactive dialog can be dropped.</summary>
    private static void Press(AutomationElement box, string buttonId)
    {
        var clock = Stopwatch.StartNew();
        while (FindPopUp() is not null)
        {
            Assert.True(clock.Elapsed < Patience, $"The pop-up did not close on button {buttonId}.");
            Click(box, buttonId);
            SpinWait.SpinUntil(() => FindPopUp() is null, TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>Closes a left-over box: Cancel where it has one, otherwise No.</summary>
    private static void Dismiss(AutomationElement box)
        => Click(box, Button(box, Cancel) is null ? No : Cancel);

    /// <summary>Waits for a dialog the app opened, then runs <paramref name="act"/> on it on the UI thread.</summary>
    private static void WaitFor<T>(Action<T> act) where T : Window
    {
        var done = SpinWait.SpinUntil(() =>
        {
            var handled = false;
            StaHost.Run(() =>
            {
                var window = System.Windows.Application.Current.Windows.OfType<T>()
                    .FirstOrDefault(w => w.IsLoaded && w.IsVisible);
                if (window is null) return;
                act(window);
                handled = true;
            });
            return handled;
        }, Patience);
        Assert.True(done, $"{typeof(T).Name} never opened.");
    }

    private static void CancelNewTask(string name) => WaitFor<NewTaskWindow>(dialog =>
    {
        Capture.Wpf(dialog, name);
        Uia.Invoke(dialog, "Cancel");
    });

    private static void Finish(Task shown)
        => Assert.True(shown.Wait(Patience), "The app method did not return: something it opened is still up.");
}
