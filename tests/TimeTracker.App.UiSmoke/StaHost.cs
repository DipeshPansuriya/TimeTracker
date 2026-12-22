using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using TimeTracker.App;
using AppClass = TimeTracker.App.App;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// One STA thread with a WPF dispatcher and one <see cref="Application"/>, shared by every
/// test. WPF allows a single Application per process and its resources (brushes, styles) are
/// bound to the thread that created them, so all windows must be built on this thread.
/// </summary>
internal static class StaHost
{
    private static readonly Lazy<Dispatcher> Host = new(Start);
    private static readonly List<Exception> Unhandled = [];

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();

        var thread = new Thread(() =>
        {
            var app = new AppClass();
            app.InitializeComponent();          // loads App.xaml: the styles every window uses
            dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.UnhandledException += (_, e) =>
            {
                lock (Unhandled) Unhandled.Add(e.Exception);
                e.Handled = true;               // keep pumping so the test can report it
            };
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "ui-smoke-sta" };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }

    /// <summary>Runs <paramref name="work"/> on the STA thread and rethrows anything it throws.</summary>
    public static void Run(Action work)
    {
        lock (Unhandled) Unhandled.Clear();

        // Caught here and rethrown on the caller's thread: WPF's dispatcher can swallow an
        // exception from the delegate when an UnhandledException handler is attached, which
        // would turn a failed assertion into a silent pass.
        Exception? error = null;
        Host.Value.Invoke(() =>
        {
            try { work(); }
            catch (Exception e) { error = e; }
        });
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();

        lock (Unhandled)
        {
            if (Unhandled.Count > 0)
                throw new AggregateException("An exception escaped a WPF event handler.", Unhandled.ToArray());
        }
    }

    /// <summary>Lets the window finish loading: waits until the dispatcher is idle.</summary>
    public static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    /// <summary>
    /// Closes every window on screen. Each test class calls this when a test ends, passed or
    /// failed, so nothing is left to cover or confuse the next one. The first-run wizard the
    /// real App opens at start is only minimised: closing it would mark first run as done in
    /// this machine's own database.
    /// </summary>
    public static void CloseWindows() => Run(() =>
    {
        foreach (var window in Application.Current.Windows.Cast<Window>().Where(w => w.IsVisible).ToList())
        {
            if (window is SetupWizardWindow) window.WindowState = WindowState.Minimized;
            else window.Close();            // the widget hides rather than closes
        }
    });

    /// <summary>Shows the window, waits for Loaded, checks it has a real size, then closes it.</summary>
    public static void LoadAndClose(Window window)
    {
        window.ShowActivated = false;       // never steal focus from the CI session
        window.Show();
        Pump();

        Assert.True(window.IsLoaded, $"{window.GetType().Name} did not finish loading.");
        Assert.True(window.ActualWidth > 0 && window.ActualHeight > 0,
            $"{window.GetType().Name} loaded with an empty size.");

        window.Close();
        Pump();
    }
}
