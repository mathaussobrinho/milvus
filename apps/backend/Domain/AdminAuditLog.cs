namespace VisoHelp.Api.Domain;

/// <summary>Auditoria administrativa (fora do chamado): login, chaves, papéis, exclusões.</summary>
public class AdminAuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    /// <summary>analyst | service | portal | system | anonymous</summary>
    public string ActorType { get; set; } = "system";
    public Guid? ActorId { get; set; }
    public string ActorName { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
