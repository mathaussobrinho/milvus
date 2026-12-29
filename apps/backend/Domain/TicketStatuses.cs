namespace VisoHelp.Api.Domain;

public static class TicketStatuses
{
    public static readonly string[] All = ["open", "in_progress", "waiting", "resolved", "closed"];
    public static readonly string[] Priorities = ["low", "medium", "high", "critical"];

    public static bool IsTerminal(string? status)
    {
        var s = status?.Trim().ToLowerInvariant() ?? "";
        return s is "resolved" or "closed";
    }

    public static bool IsValidStatus(string? status) =>
        status is not null && All.Contains(status.Trim().ToLowerInvariant());

    public static bool IsValidPriority(string? priority) =>
        priority is not null && Priorities.Contains(priority.Trim().ToLowerInvariant());
}
