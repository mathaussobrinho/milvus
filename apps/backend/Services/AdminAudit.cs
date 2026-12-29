using System.Security.Claims;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;
using VisoHelp.Api.Endpoints;

namespace VisoHelp.Api.Services;

/// <summary>Auditoria administrativa (não salva; quem chama salva na mesma transação).</summary>
public static class AdminAudit
{
    public static void Add(VisoHelpDbContext db, string tenantId, ClaimsPrincipal? user,
        string action, string? targetType = null, string? targetId = null,
        string? details = null, string? ip = null, string? actorTypeOverride = null, string? actorNameOverride = null)
    {
        var actorType = actorTypeOverride ?? (user is null ? "system"
            : AuthHelperExtensions.IsServiceKey(user) ? "service"
            : user.Identity?.IsAuthenticated == true ? "analyst" : "anonymous");
        Guid? actorId = user is not null && AuthHelper.TryGetAnalystId(user, out var id) && id != Guid.Empty ? id : null;
        db.AdminAuditLogs.Add(new AdminAuditLog
        {
            TenantId = tenantId,
            ActorType = actorType,
            ActorId = actorId,
            ActorName = actorNameOverride ?? (user is null ? "Sistema" : AuthHelperExtensions.ActorName(user)),
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Details = details is { Length: > 500 } ? details[..500] : details,
            IpAddress = ip,
            CreatedAt = DateTimeOffset.UtcNow
        });
    }
}
