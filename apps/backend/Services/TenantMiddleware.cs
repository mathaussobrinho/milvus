using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;
using VisoHelp.Api.Endpoints;

namespace VisoHelp.Api.Services;

/// <summary>
/// Depois da autenticacao: fixa o tenant da requisicao a partir da claim
/// (JWT ou chave de servico) para os query filters. Para JWT de analista,
/// confere que o analista ainda existe no tenant (token de excluido morre
/// na hora) e impoe mustChangePassword no servidor: so troca de senha e
/// leitura do perfil passam ate trocar.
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
            if (!string.IsNullOrWhiteSpace(tenantId))
                tenantContext.SetTenant(tenantId);

            if (!AuthHelperExtensions.IsServiceKey(user) &&
                AuthHelper.TryGetAnalystId(user, out var analystId))
            {
                var analyst = await db.Analysts.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == analystId);
                if (analyst is null)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(new { error = "Sessao invalida. Faca login novamente." });
                    return;
                }
                if (analyst.MustChangePassword &&
                    !MustChangeAllowedPrefixes.Any(p =>
                        context.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase) &&
                        (p.EndsWith("change-password") || context.Request.Method == HttpMethods.Get)))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        error = "Troca de senha obrigatoria antes de continuar.",
                        code = "must_change_password"
                    });
                    return;
                }
            }
        }

        await next(context);
    }
}
