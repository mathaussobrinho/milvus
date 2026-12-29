namespace VisoHelp.Api.Domain;

/// <summary>Verificação de e-mail do admin no signup (só o hash fica no banco).</summary>
public class EmailVerificationToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    public Guid AnalystId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
