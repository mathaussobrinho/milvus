namespace VisoHelp.Api.Domain;

/// <summary>Idempotência de POST de criação (header Idempotency-Key).</summary>
public class IdempotencyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    /// <summary>Escopo: rota + ator (ex.: POST /tickets + tenant).</summary>
    public string Scope { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public Guid ResourceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
