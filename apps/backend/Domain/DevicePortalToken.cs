namespace VisoHelp.Api.Domain;

/// <summary>
/// Token do portal identificado pelo dispositivo (atalho do agente).
/// Kind "link": uso único, 5 min, vai no fragmento da URL (#) — nunca em
/// query/log. Kind "session": sessão do portal (2 h) guardada só na aba
/// (sessionStorage); a chave longa do agente nunca vai ao navegador.
/// Só o hash SHA-256 fica no banco.
/// </summary>
public class DevicePortalToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    public Guid DeviceId { get; set; }
    public string Kind { get; set; } = "link";
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
