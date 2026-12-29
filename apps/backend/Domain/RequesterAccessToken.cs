namespace VisoHelp.Api.Domain;

/// <summary>
/// Token do solicitante no portal publico. Substitui a "autenticacao" por
/// e-mail digitado: o token e enviado ao e-mail do solicitante (SMTP) e so
/// o hash SHA-256 fica no banco. Vale para um cliente (empresa atendida)
/// dentro de um tenant e expira.
/// </summary>
public class RequesterAccessToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    public Guid ClientId { get; set; }
    /// <summary>E-mail normalizado (minusculas) do solicitante.</summary>
    public string Email { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
