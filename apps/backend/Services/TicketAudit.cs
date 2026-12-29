using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>Registro de auditoria do chamado (nao salva; quem chama salva).</summary>
public static class TicketAudit
{
    public static void Add(
        VisoHelpDbContext db,
        Ticket ticket,
        string type,
        string actorName,
        Guid? actorAnalystId = null,
        string? details = null,
        string actorType = "analyst")
    {
        db.TicketEvents.Add(new TicketEvent
        {
            TenantId = ticket.TenantId,
            TicketId = ticket.Id,
            Type = type,
            ActorName = string.IsNullOrWhiteSpace(actorName) ? "Sistema" : actorName.Trim(),
            ActorAnalystId = actorAnalystId,
            ActorType = actorType,
            Details = details is { Length: > 500 } ? details[..500] : details,
            CreatedAt = DateTimeOffset.UtcNow
        });
    }
}
