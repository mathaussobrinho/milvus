using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;
using VisoHelp.Api.Endpoints;

namespace VisoHelp.Api.Services;

/// <summary>
/// Depois da autenticação e ANTES da autorização:
/// - JWT sem tenant_id = 401 (nunca cai no tenant "default");
/// - tenant suspenso/trial vencido corta JWT e chave de serviço (403);
/// - papel/nome vêm do banco (demissão vale na hora, não em 12h);
/// - token_version antiga (troca/reset de senha, mudança de papel) = 401;
/// - chave de serviço read-only não escreve;
/// - mustChangePassword imposto no servidor.
/// </summary>
public class TenantMiddleware(RequestDelegate next)
{
    private static readonly string[] MustChangeAllowedPrefixes =
        ["/api/v1/account/change-password", "/api/v1/account/profile"];

    public async Task InvokeAsync(HttpContext context, TenantContext tenantContext, VisoHelpDbContext db)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            var tenantId = AuthHelperExtensions.TenantId(user);
            if (string.IsNullOrWhiteSpace(tenantId))
            {
                await Reject(context, StatusCodes.Status401Unauthorized,
                    "Sessão inválida. Faça login novamente.", "invalid_session");
                return;
            }
            tenantContext.SetTenant(tenantId);

            var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId);
            if (TenantAccess.BlockReason(tenant, DateTimeOffset.UtcNow) is { } blocked)
            {
                await Reject(context, StatusCodes.Status403Forbidden, blocked.Message, blocked.Code);
                return;
            }

            if (AuthHelperExtensions.IsServiceKey(user))
            {
                if (AuthHelperExtensions.IsReadOnlyServiceKey(user) &&
                    !HttpMethods.IsGet(context.Request.Method) &&
                    !HttpMethods.IsHead(context.Request.Method))
                {
                    await Reject(context, StatusCodes.Status403Forbidden,
                        "Chave de serviço somente leitura (scope read-only).", "read_only_scope");
                    return;
                }
            }
            else if (AuthHelper.TryGetAnalystId(user, out var analystId))
            {
                var analyst = await db.Analysts.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == analystId);
                if (analyst is null || analyst.TenantId != tenantId)
                {
                    await Reject(context, StatusCodes.Status401Unauthorized,
                        "Sessão inválida. Faça login novamente.", "invalid_session");
                    return;
                }
                var versionClaim = user.FindFirstValue("token_version");
                if (versionClaim is not null &&
                    (!int.TryParse(versionClaim, out var version) || version != analyst.TokenVersion))
                {
                    await Reject(context, StatusCodes.Status401Unauthorized,
                        "Sessão revogada. Faça login novamente.", "session_revoked");
                    return;
                }
                // Papel atual do banco substitui o da claim (autorização lê daqui).
                if (user.Identity is ClaimsIdentity identity)
                {
                    foreach (var claim in identity.FindAll(c =>
                                 c.Type is "role" or "is_master" or ClaimTypes.Role or ClaimTypes.Name).ToList())
                        identity.RemoveClaim(claim);
                    identity.AddClaim(new Claim("role", AnalystRoles.ForAnalyst(analyst)));
                    identity.AddClaim(new Claim(ClaimTypes.Role, AnalystRoles.ForAnalyst(analyst)));
                    identity.AddClaim(new Claim(ClaimTypes.Name, analyst.Name));
                    if (analyst.IsMaster)
                        identity.AddClaim(new Claim("is_master", "true"));
                }
                if (analyst.MustChangePassword &&
                    !MustChangeAllowedPrefixes.Any(p =>
                        context.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase) &&
                        (p.EndsWith("change-password") || context.Request.Method == HttpMethods.Get)))
                {
                    await Reject(context, StatusCodes.Status403Forbidden,
                        "Troca de senha obrigatória antes de continuar.", "must_change_password");
                    return;
                }
            }
            else
            {
                await Reject(context, StatusCodes.Status401Unauthorized,
                    "Sessão inválida. Faça login novamente.", "invalid_session");
                return;
            }
        }

        await next(context);
    }

    private static async Task Reject(HttpContext context, int status, string error, string code)
    {
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new { error, code });
    }
}
