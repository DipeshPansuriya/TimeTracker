namespace TimeTracker.Core;

public static class ActivityStatusText
{
    /// <summary>The status as words for the screen. Exports and MCP keep the enum name.</summary>
    public static string Label(this ActivityStatus status) => status switch
    {
        ActivityStatus.NotStarted => "Not started",
        ActivityStatus.InProgress => "In progress",
        ActivityStatus.OnHold => "On hold",
        _ => status.ToString()
    };
}
