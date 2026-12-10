using TimeTracker.Core;

namespace TimeTracker.Core.Tests;

public sealed class FirstRunSetupTests
{
    private static bool First(Dictionary<string, string> stored)
        => FirstRunSetup.IsFirstRun(k => stored.GetValueOrDefault(k));

    [Fact]
    public void AnEmptyConfig_IsAFirstRun()
        => Assert.True(First([]));

    [Fact]
    public void OnceSetupIsMarkedDone_ItIsNotAFirstRunAgain()
        => Assert.False(First(new() { [FirstRunSetup.DoneKey] = "1" }));

    [Theory]
    [InlineData("half_day")]
    [InlineData("full_day")]
    [InlineData("default_start")]
    [InlineData("working_days")]
    public void ExistingUsersWhoAlreadySavedSettings_AreNotAskedAgain(string key)
        => Assert.False(First(new() { [key] = "x" }));

    [Fact]
    public void TheSettingsScreenAlone_NeverCountsAsFirstRun()
    {
        // Saving settings writes every policy key, which is what upgraders already have.
        var stored = WorkingHoursPolicy.Default.ToConfig().ToDictionary(x => x.Key, x => x.Value);
        Assert.False(First(stored));
    }

    // ── building the policy from the wizard's three answers ───────────────────

    [Fact]
    public void HalfDayIsHalfOfTheFullDay()
    {
        Assert.True(FirstRunSetup.TryBuildPolicy(
            new TimeOnly(9, 30), new TimeSpan(8, 30, 0),
            [DayOfWeek.Monday, DayOfWeek.Friday], out var policy, out var error));

        Assert.Null(error);
        Assert.Equal(new TimeSpan(4, 15, 0), policy.HalfDay);
        Assert.Equal(new TimeSpan(8, 30, 0), policy.FullDay);
        Assert.Equal(new TimeOnly(9, 30), policy.DefaultStart);
        Assert.Equal(2, policy.WorkingDays.Count);
    }

    [Fact]
    public void AnOddFullDay_RoundsHalfDayToWholeMinutes()
    {
        Assert.True(FirstRunSetup.TryBuildPolicy(
            new TimeOnly(9, 0), new TimeSpan(7, 25, 0), [DayOfWeek.Monday], out var policy, out _));

        Assert.Equal(TimeSpan.Zero, TimeSpan.FromTicks(policy.HalfDay.Ticks % TimeSpan.TicksPerMinute));
        Assert.True(policy.HalfDay < policy.FullDay);
    }

    [Fact]
    public void NoWorkingDays_IsRejectedWithAReason()
    {
        Assert.False(FirstRunSetup.TryBuildPolicy(
            new TimeOnly(9, 0), TimeSpan.FromHours(8), [], out _, out var error));
        Assert.Contains("working day", error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(24)]
    public void ANonsenseFullDay_IsRejectedWithAReason(int hours)
    {
        Assert.False(FirstRunSetup.TryBuildPolicy(
            new TimeOnly(9, 0), TimeSpan.FromHours(hours), [DayOfWeek.Monday], out _, out var error));
        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("08:30", 8 * 60 + 30)]
    [InlineData("8:30", 8 * 60 + 30)]
    [InlineData("8.30", 8 * 60 + 30)]
    [InlineData("8", 8 * 60)]
    public void DurationsParseInTheFormsPeopleType(string text, int minutes)
    {
        Assert.True(FirstRunSetup.TryParseDuration(text, out var value));
        Assert.Equal(TimeSpan.FromMinutes(minutes), value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("24")]
    [InlineData("25:00")]
    public void BadDurationsAreRejected(string text)
        => Assert.False(FirstRunSetup.TryParseDuration(text, out _));
}
