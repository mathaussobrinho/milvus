namespace VisoHelp.Api.Domain;

/// <summary>
/// Auditoria do chamado (Fase 2): linha do tempo de eventos, separada dos
/// comentarios. Tipos: created, status_changed, assigned, priority_changed,
/// client_changed, device_changed, comment_added, client_comment,
/// first_response, resolved, closed, sla_breached.
/// </summary>
public class TicketEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;
    public string Type { get; set; } = string.Empty;
    public string ActorName { get; set; } = string.Empty;
    public Guid? ActorAnalystId { get; set; }
    /// <summary>analyst | service | portal | system</summary>
    public string ActorType { get; set; } = "analyst";
    public string? Details { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
