using System.Globalization;

namespace TimeTracker.Core;

/// <summary>
/// First-run logic (issue #9): deciding whether the user has ever configured the app, and
/// turning the wizard's three answers into a <see cref="WorkingHoursPolicy"/>.
/// </summary>
public static class FirstRunSetup
{
    /// <summary>Config key written once the wizard has been answered or skipped.</summary>
    public const string DoneKey = "setup_done";

    private static readonly string[] PolicyKeys = ["half_day", "full_day", "default_start", "working_days"];

    /// <summary>
    /// True only for a database that has never been set up. Anyone who already saved settings
    /// before this wizard existed has the policy keys stored, so an upgrade never asks them.
    /// </summary>
    public static bool IsFirstRun(Func<string, string?> get)
    {
        ArgumentNullException.ThrowIfNull(get);

        if (!string.IsNullOrEmpty(get(DoneKey))) return false;
        return PolicyKeys.All(k => string.IsNullOrEmpty(get(k)));
    }

    /// <summary>Half day is half the full day, to the minute; the Settings screen can refine it later.</summary>
    public static bool TryBuildPolicy(
        TimeOnly start, TimeSpan fullDay, IReadOnlyCollection<DayOfWeek> days,
        out WorkingHoursPolicy policy, out string? error)
    {
        policy = WorkingHoursPolicy.Default;
        error = null;

        if (days.Count == 0)
        {
            error = "Pick at least one working day, or the widget will never track anything.";
            return false;
        }

        if (fullDay <= TimeSpan.Zero || fullDay >= TimeSpan.FromHours(24))
        {
            error = "A full day must be longer than 00:00 and shorter than 24:00.";
            return false;
        }

        var half = TimeSpan.FromMinutes(Math.Max(1, Math.Round(fullDay.TotalMinutes / 2)));
        policy = new WorkingHoursPolicy(half, fullDay, [.. days], start);
        return true;
    }

    /// <summary>Accepts <c>08:30</c>, <c>8:30</c>, <c>8.30</c> and a bare number of hours.</summary>
    public static bool TryParseDuration(string? text, out TimeSpan value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var trimmed = text.Trim().Replace('.', ':');

        if (TimeSpan.TryParseExact(trimmed, [@"hh\:mm", @"h\:mm"], CultureInfo.InvariantCulture, out value))
            return value > TimeSpan.Zero && value < TimeSpan.FromHours(24);

        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            && hours is > 0 and < 24)
        {
            value = TimeSpan.FromHours(hours);
            return true;
        }

        return false;
    }
}
