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

    public TestData()
    {
        _dir = Path.Combine(Path.GetTempPath(), "tt-ui-smoke", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);

        // 64 hex chars (32 bytes), a fixed key for a throw-away file. No DPAPI involved.
        _db = new TimeTrackerDatabase(Path.Combine(_dir, "smoke.db"), new string('a', 64));
        _db.Migrate();
        var repo = Repo = new TimesheetRepository(_db);

        // Earlier weekdays this month: complete days with two tasks each.
        for (var d = new DateTime(2026, 8, 3); d.Date < Now.Date; d = d.AddDays(1))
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
        var today = Now.Date;
        repo.SaveDay(WorkDay.Started(today.AddHours(9).AddMinutes(5))
            .AtLocation(WorkLocation.Home, today.AddHours(9).AddMinutes(5))
            .WithBreak(today.AddHours(12), today.AddHours(12).AddMinutes(30)));

        repo.SaveActivities(ActivityLog.Empty(DateOnly.FromDateTime(today))
            .Record("Stand-up", "Acme", today.AddHours(9).AddMinutes(30), today.AddHours(10))
            .Start("Write report", "Globex", today.AddHours(13)));

        Model = new WidgetViewModel(repo, () => Now);
    }

    public void Dispose()
    {
        _db.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* temp dir */ }
    }
}
