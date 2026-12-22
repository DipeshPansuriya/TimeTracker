using System.IO;
using TimeTracker.App;
using TimeTracker.Core;
using TimeTracker.Storage;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// A throw-away database in the temp folder, seeded with a few weeks of days so the Day, Week
/// and Month views have something to draw. Real storage (a temp file, fixed test key), not a
/// mock, so the view model reads exactly what it reads in production. The clock is fixed so
/// the seed and the assertions never depend on the day the test runs.
/// </summary>
internal sealed class TestData : IDisposable
{
    /// <summary>Wednesday 26 Aug 2026, mid-afternoon.</summary>
    public static readonly DateTime Now = new(2026, 8, 26, 15, 30, 0);

    private readonly string _dir;
    private readonly TimeTrackerDatabase _db;

    public WidgetViewModel Model { get; }

    /// <summary>The same store the view model reads, for tests that seed a different day.</summary>
    public TimesheetRepository Repo { get; }

    /// <summary>A second view model over the same database with its own clock (nudge tests).</summary>
    public WidgetViewModel NewModel(Func<DateTime> clock) => new(Repo, clock);

    /// <summary>Creates the throw-away database and seeds earlier days and today.</summary>
    /// <param name="liveClock">
    /// Anchor the seed on the real clock instead of <see cref="Now"/>. Summary's task rows and
    /// Review read <c>DateTime.Now</c> themselves, so screenshots of them only show sane durations
    /// when the seeded day is really today.
    /// </param>
    public TestData(bool liveClock = false)
    {
        var clock = liveClock ? DateTime.Now : Now;
        _dir = Path.Join(Path.GetTempPath(), "tt-ui-smoke", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);

        // 64 hex chars (32 bytes), a fixed key for a throw-away file. No DPAPI involved.
        _db = new TimeTrackerDatabase(Path.Join(_dir, "smoke.db"), new string('a', 64));
        _db.Migrate();
        var repo = Repo = new TimesheetRepository(_db);

        // Earlier weekdays this month: complete days with two tasks each.
        for (var d = liveClock ? clock.Date.AddDays(-25) : new DateTime(2026, 8, 3); d.Date < clock.Date; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;

            repo.SaveDay(WorkDay.Started(d.AddHours(9).AddMinutes(10))
                .AtLocation(WorkLocation.Office, d.AddHours(9).AddMinutes(10))
                .WithBreak(d.AddHours(13), d.AddHours(13).AddMinutes(30))
                .Completed(d.AddHours(18)));

            repo.SaveActivities(ActivityLog.Empty(DateOnly.FromDateTime(d))
                .Record("Build feature", "Acme", d.AddHours(9).AddMinutes(30), d.AddHours(13))
                .Record("Support calls", "Globex", d.AddHours(13).AddMinutes(30), d.AddHours(17).AddMinutes(30)));
        }

        // Today: started, on a break earlier, one finished task and one still running.
        var today = clock.Date;

        // On a live clock the times are spread over however much of today has passed, so
        // nothing lands in the future whatever hour the run starts.
        DateTime At(double fixedHour, double share)
            => today + (liveClock ? (clock - today) * share : TimeSpan.FromHours(fixedHour));

        repo.SaveDay(WorkDay.Started(At(9 + 5 / 60.0, 0.2))
            .AtLocation(WorkLocation.Home, At(9 + 5 / 60.0, 0.2))
            .WithBreak(At(12, 0.55), At(12.5, 0.6)));

        repo.SaveActivities(ActivityLog.Empty(DateOnly.FromDateTime(today))
            .Record("Stand-up", "Acme", At(9.5, 0.3), At(10, 0.4))
            .Start("Write report", "Globex", At(13, 0.7)));

        Model = new WidgetViewModel(repo, () => clock);
    }

    public void Dispose()
    {
        _db.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* temp dir */ }
    }
}
