namespace TimeTracker.Core;

/// <summary>
/// Size and character limits for free text arriving over MCP. An AI agent (possibly steered
/// by prompt injection) must not be able to bloat the encrypted database or plant multi-line
/// text in fields that are echoed back to agents later.
/// </summary>
public static class ActivityInputLimits
{
    public const int MaxTitle = 200;
    public const int MaxCustomer = 100;
    public const int MaxDescription = 2000;

    /// <summary>Returns an error message for the first problem, or null when all is well.</summary>
    /// <remarks>Null arguments mean "not supplied" and are accepted.</remarks>
    public static string? Check(string? title, string? customer, string? description)
    {
        if (title is not null)
        {
            if (title.Length > MaxTitle) return $"The title is too long (max {MaxTitle} characters).";
            if (title.Any(char.IsControl)) return "The title must be one line with no control characters.";
        }

        if (customer is not null)
        {
            if (customer.Length > MaxCustomer) return $"The customer is too long (max {MaxCustomer} characters).";
            if (customer.Any(char.IsControl)) return "The customer must be one line with no control characters.";
        }

        if (description is not null)
        {
            if (description.Length > MaxDescription)
                return $"The description is too long (max {MaxDescription} characters).";
            if (description.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
                return "The description contains control characters.";
        }

        return null;
    }
}
