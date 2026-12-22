using TimeTracker.Core;

namespace TimeTracker.Core.Tests;

/// <summary>The decisions behind the widget's two pop-ups and its status wording.</summary>
public class PromptTests
{
    private static readonly DateTime Day = new(2026, 8, 26);

    private static WorkDay ClientThenOffice()
        => WorkDay.Started(Day.AddHours(9))
            .AtLocation(WorkLocation.Client, Day.AddHours(9))
            .AtLocation(WorkLocation.Office, Day.AddHours(13).AddMinutes(30));

    // ── hourly nudge ──────────────────────────────────────────────────────────

    [Fact]
    public void WithNoTask_YesOpensANewTaskAndNoJustCloses()
    {
        var prompt = NudgePrompt.For(null);

        Assert.Equal("You have not recorded a task yet. Start one now?", prompt.Message);
        Assert.False(prompt.OffersCancel);
        Assert.True(prompt.OpensNewTask(yes: true));
        Assert.False(prompt.OpensNewTask(yes: false));
    }

    [Fact]
    public void WithARunningTask_YesKeepsItAndNoOpensANewTask()
    {
        var prompt = NudgePrompt.For("Write report");

        Assert.Equal(
            "Still on “Write report”?" + Environment.NewLine + Environment.NewLine +
            "Yes keeps it running. No lets you start something else.",
            prompt.Message);
        Assert.True(prompt.OffersCancel);
        Assert.False(prompt.OpensNewTask(yes: true));
        Assert.True(prompt.OpensNewTask(yes: false));
    }

    // ── client-visit note ─────────────────────────────────────────────────────

    [Fact]
    public void TheNoteIsDueAfterAClientMorningAndALateOfficeArrival()
        => Assert.True(new LocationNotePrompt().IsDue(ClientThenOffice(), Day.AddHours(14)));

    [Fact]
    public void TheNoteIsNotDueOnceSaved()
        => Assert.False(new LocationNotePrompt()
            .IsDue(ClientThenOffice().WithNote("Customer site visit"), Day.AddHours(14)));

    [Fact]
    public void TheNoteIsNotDueOnceTheDayIsComplete()
        => Assert.False(new LocationNotePrompt()
            .IsDue(ClientThenOffice().Completed(Day.AddHours(18)), Day.AddHours(18)));

    [Fact]
    public void PuttingItOffSilencesItForAnHourThenAsksAgain()
    {
        var prompt = new LocationNotePrompt();
        var at = Day.AddHours(14);

        prompt.PutOff(at);

        Assert.False(prompt.IsDue(ClientThenOffice(), at.AddSeconds(30)));
        Assert.False(prompt.IsDue(ClientThenOffice(), at.AddMinutes(59)));
        Assert.True(prompt.IsDue(ClientThenOffice(), at.AddHours(1)));
    }

    [Theory]
    [InlineData("  Customer site visit  ", "Customer site visit")]
    [InlineData("   ", null)]
    [InlineData("", null)]
    public void ATypedNoteIsTrimmedAndABlankOneIsRefused(string typed, string? expected)
        => Assert.Equal(expected, LocationNotePrompt.Clean(typed));

    // ── status wording ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ActivityStatus.NotStarted, "Not started")]
    [InlineData(ActivityStatus.InProgress, "In progress")]
    [InlineData(ActivityStatus.OnHold, "On hold")]
    [InlineData(ActivityStatus.Completed, "Completed")]
    [InlineData(ActivityStatus.Blocked, "Blocked")]
    [InlineData(ActivityStatus.Cancelled, "Cancelled")]
    public void StatusesReadAsWords(ActivityStatus status, string expected)
        => Assert.Equal(expected, status.Label());
}
