using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>
/// Ciclo de vida do tenant imposto em toda requisição (não só no login):
/// suspenso ou trial vencido corta JWT, chave de serviço, portal e agente.
/// Regra comercial adotada: bloqueio total (403) até reativação pelo suporte;
/// dados ficam intactos.
/// </summary>
public static class TenantAccess
{
    public static (string Code, string Message)? BlockReason(Tenant? tenant, DateTimeOffset now)
    {
        if (tenant is null)
            return ("tenant_not_found", "Empresa não encontrada. Faça login novamente.");
        if (string.Equals(tenant.Status, "suspended", StringComparison.OrdinalIgnoreCase))
            return ("tenant_suspended", "Empresa suspensa. Fale com o suporte.");
        if (string.Equals(tenant.Status, "trial", StringComparison.OrdinalIgnoreCase) &&
            tenant.TrialEndsAt is { } ends && ends <= now)
            return ("trial_expired", "Período de teste encerrado. Fale com o suporte para ativar sua conta.");
        return null;
    }

    public static IResult? BlockedResult(Tenant? tenant, DateTimeOffset now) =>
        BlockReason(tenant, now) is { } r
            ? Results.Json(new { error = r.Message, code = r.Code }, statusCode: StatusCodes.Status403Forbidden)
            : null;
}
