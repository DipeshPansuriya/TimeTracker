namespace TimeTracker.Core;

/// <summary>The hourly reminder (§8): what it says, and which answer asks for a new task.</summary>
public sealed record NudgePrompt
{
    private readonly bool _running;

    private NudgePrompt(string message, bool running) => (Message, _running) = (message, running);

    public string Message { get; }

    /// <summary>Only a running task has a third answer; with none it is a plain yes or no.</summary>
    public bool OffersCancel => _running;

    /// <summary>The reminder for the day as it stands, with or without a running task.</summary>
    /// <param name="currentTitle">The running task's title, or null when nothing is running.</param>
    public static NudgePrompt For(string? currentTitle)
        => currentTitle is null
            ? new("You have not recorded a task yet. Start one now?", running: false)
            : new($"Still on “{currentTitle}”?" + Environment.NewLine + Environment.NewLine +
                  "Yes keeps it running. No lets you start something else.", running: true);

    /// <summary>"Still on it?" asks for a new task on No; "Start one now?" asks on Yes.</summary>
    public bool OpensNewTask(bool yes) => _running ? !yes : yes;
}

/// <summary>When to ask why the office arrival was after midday (§5).</summary>
/// <remarks>
/// Putting it off is held in memory only, so a restart asks again. A saved note is stored on
/// the day itself and ends the question for good.
/// </remarks>
public sealed class LocationNotePrompt
{
    public static readonly TimeOnly Midday = new(13, 0);
    public static readonly TimeSpan PutOffFor = TimeSpan.FromHours(1);

    private DateTime _notBefore;

    public bool IsDue(WorkDay day, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(day);
        return day.IsOpen && now >= _notBefore && day.NeedsLocationNote(Midday);
    }

    public void PutOff(DateTime now) => _notBefore = now + PutOffFor;

    /// <summary>The note as it is stored, or null when nothing was typed.</summary>
    public static string? Clean(string typed)
        => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();
}
