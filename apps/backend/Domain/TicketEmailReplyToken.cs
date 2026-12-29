namespace VisoHelp.Api.Domain;

/// <summary>
/// Token de resposta por e-mail de um chamado: vai no Reply-To
/// (respostas+&lt;token&gt;@dominio) e só o hash fica no banco. Estável por
/// chamado+solicitante para resposta a e-mail antigo continuar valendo.
/// </summary>
public class TicketEmailReplyToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    public Guid TicketId { get; set; }
    public string RequesterEmail { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>E-mail de entrada já processado (dedupe por Message-ID).</summary>
public class EmailInbound
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    public string MessageId { get; set; } = string.Empty;
    public Guid? TicketId { get; set; }
    /// <summary>processed | rejected | duplicate</summary>
    public string Status { get; set; } = "processed";
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
