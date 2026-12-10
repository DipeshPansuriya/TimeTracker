using TimeTracker.Core;
using TimeTracker.Storage;

namespace TimeTracker.Storage.Tests;

/// <summary>
/// Uses a fixed database key rather than <see cref="DatabaseKey"/> (Windows DPAPI), so the
/// customer query is covered on any OS.
/// </summary>
public sealed class RecentCustomersTests : IDisposable
{
    private readonly string _dir;
    private readonly TimeTrackerDatabase _db;
    private readonly TimesheetRepository _repo;

    public RecentCustomersTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "tt-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _db = new TimeTrackerDatabase(Path.Combine(_dir, "test.db"), "0123456789abcdef0123456789abcdef");
        _db.Migrate();
        _repo = new TimesheetRepository(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* temp dir */ }
    }

    private void Record(DateTime start, string title, string? customer)
    {
        var date = DateOnly.FromDateTime(start);
        _repo.SaveDay(WorkDay.Started(date.ToDateTime(new TimeOnly(8, 0))));
        var log = _repo.LoadActivities(date).Start(title, customer, start);
        _repo.SaveActivities(log);
    }

    [Fact]
    public void NoActivities_GivesNoSuggestions()
        => Assert.Empty(_repo.RecentCustomers(10));

    [Fact]
    public void CustomersComeBackMostRecentlyUsedFirst_WithoutDuplicates()
    {
        Record(new DateTime(2026, 8, 24, 9, 0, 0), "a", "Acme");
        Record(new DateTime(2026, 8, 25, 9, 0, 0), "b", "Globex");
        Record(new DateTime(2026, 8, 26, 9, 0, 0), "c", "Acme");

        Assert.Equal(["Acme", "Globex"], _repo.RecentCustomers(10));
    }

    [Fact]
    public void CaseVariantsCollapse_AndBlankOrMissingCustomersAreSkipped()
    {
        Record(new DateTime(2026, 8, 24, 9, 0, 0), "a", "acme");
        Record(new DateTime(2026, 8, 25, 9, 0, 0), "b", "ACME");
        Record(new DateTime(2026, 8, 26, 9, 0, 0), "c", null);
        Record(new DateTime(2026, 8, 27, 9, 0, 0), "d", "   ");

        Assert.Equal(["ACME"], _repo.RecentCustomers(10));
    }

    [Fact]
    public void TheLimitIsHonoured()
    {
        for (var i = 1; i <= 5; i++)
            Record(new DateTime(2026, 8, 20 + i, 9, 0, 0), "t" + i, "Client " + i);

        Assert.Equal(["Client 5", "Client 4"], _repo.RecentCustomers(2));
    }
}
