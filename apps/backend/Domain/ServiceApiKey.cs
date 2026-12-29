namespace VisoHelp.Api.Domain;

/// <summary>
/// Chave de servico (ex.: Muse) por tenant. So o hash SHA-256 (hex) e
/// gravado; o valor em claro aparece uma unica vez na criacao/rotacao.
/// Escopo operacional: chamados/clientes/dispositivos/dashboard/relatorios;
/// nao gerencia analistas, chaves, tenant nem exclui registros (AdminOnly).
/// </summary>
public class ServiceApiKey
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    public string Name { get; set; } = string.Empty;
    /// <summary>Prefixo visivel pra identificar a chave (ex.: vh_live_ab12).</summary>
    public string Prefix { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public string Scopes { get; set; } = "operational";
    public Guid? CreatedByAnalystId { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
