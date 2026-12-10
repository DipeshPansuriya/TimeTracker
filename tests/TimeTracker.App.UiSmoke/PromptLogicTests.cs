using TimeTracker.Core;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// Issue #4: the two prompts that pop up on their own. The pop-up itself is a modal
/// <c>MessageBox</c> raised from the private <c>App</c> timer, so it cannot be opened or
/// answered without blocking the run (still a manual check). What can be checked, and what
/// decides whether the prompt appears at all, is the view model's "is it due" logic, using a
/// fake clock instead of waiting an hour.
/// </summary>
public sealed class PromptLogicTests
{
    [Fact]
    public void Hourly_nudge_is_due_once_per_interval_and_answering_resets_it()
    {
        using var data = new TestData();
        var now = TestData.Now;
        var model = data.NewModel(() => now);

        Assert.True(model.CanTrack, "The seeded day should be started and open.");
        Assert.Equal(TimeSpan.FromHours(1), model.Preferences.NudgeInterval);

        Assert.False(model.NudgeIsDue());                 // just opened
        now = TestData.Now.AddMinutes(59);
        Assert.False(model.NudgeIsDue());                 // not yet an hour
        now = TestData.Now.AddMinutes(61);
        Assert.True(model.NudgeIsDue());                  // an hour on: ask
        Assert.False(model.NudgeIsDue());                 // never twice for the same interval

        now = now.AddMinutes(30);
        model.NudgeAnswered();                            // the user answered
        now = now.AddMinutes(59);
        Assert.False(model.NudgeIsDue());                 // clock restarted from the answer
        now = now.AddMinutes(2);
        Assert.True(model.NudgeIsDue());
    }

    [Fact]
    public void Nudge_never_fires_when_switched_off()
    {
        using var data = new TestData();
        var now = TestData.Now;
        var model = data.NewModel(() => now);

        model.SaveSettings(model.Policy, model.Preferences with { NudgeInterval = null });
        now = TestData.Now.AddHours(1);          // stay on the same day
        Assert.False(model.NudgeIsDue());
    }

    [Fact]
    public void Location_note_is_asked_only_after_a_client_morning_then_an_office_afternoon_and_only_once()
    {
        using var data = new TestData();
        var today = TestData.Now.Date;

        // The seeded day is Home all day: no explanation needed.
        Assert.False(data.NewModel(() => TestData.Now).NeedsLocationNote());

        // Client in the morning, then arrived at the office at 13:30: HRMS wants a reason.
        data.Repo.SaveDay(WorkDay.Started(today.AddHours(9).AddMinutes(5))
            .AtLocation(WorkLocation.Client, today.AddHours(9).AddMinutes(5))
            .AtLocation(WorkLocation.Office, today.AddHours(13).AddMinutes(30)));
        var model = data.NewModel(() => TestData.Now);

        Assert.True(model.NeedsLocationNote());
        model.SetLocationNote("Customer site visit");
        Assert.False(model.NeedsLocationNote());          // asked once, not nagging
    }
}
