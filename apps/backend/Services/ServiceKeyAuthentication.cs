using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>
/// Autenticacao por chave de serviço (Bearer vh_live_...), ex.: Muse.
/// A chave e conferida pelo hash SHA-256 contra service_api_keys (por
/// tenant, revogavel/rotacionavel pelo Admin) ou, como bootstrap, contra
/// ServiceApi__KeyHash + ServiceApi__TenantId do ambiente (so o hash vai
/// no ambiente; nunca a chave em claro em codigo/log).
/// Escopo operacional: nao passa nas politicas AdminOnly.
/// </summary>
public class ServiceKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ServiceKey";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();
        var key = header["Bearer ".Length..].Trim();
        if (!key.StartsWith("vh_", StringComparison.Ordinal))
            return AuthenticateResult.NoResult();

        var hash = SecretTokens.Hash(key);

        // Bootstrap por ambiente (hash + tenant), sem linha no banco.
        var envHash = configuration["ServiceApi:KeyHash"]?.Trim();
        var envTenant = configuration["ServiceApi:TenantId"]?.Trim();
        if (!string.IsNullOrWhiteSpace(envHash) && !string.IsNullOrWhiteSpace(envTenant) &&
            SecretTokens.HashEquals(envHash, hash))
        {
            return Success(envTenant, "serviço (env)", Guid.Empty, "operational");
        }

        using var scope = scopeFactory.CreateScope();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();
        tenantContext.BypassFilters();
        var db = scope.ServiceProvider.GetRequiredService<VisoHelpDbContext>();
        var now = DateTimeOffset.UtcNow;
        var row = await db.ServiceApiKeys.FirstOrDefaultAsync(k => k.KeyHash == hash && k.RevokedAt == null);
        if (row is null || (row.ExpiresAt is { } exp && exp <= now))
            return AuthenticateResult.Fail("Chave de serviço inválida ou expirada.");

        // LastUsedAt no máximo 1x/5min: sem escrita a cada requisição.
        if (row.LastUsedAt is null || row.LastUsedAt < now.AddMinutes(-5))
        {
            try
            {
                await db.ServiceApiKeys.Where(k => k.Id == row.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(k => k.LastUsedAt, now));
            }
            catch { /* uso registrado é best-effort; não derruba a requisição */ }
        }
        return Success(row.TenantId, row.Name, row.Id, row.Scopes);
    }

    private AuthenticateResult Success(string tenantId, string name, Guid keyId, string scopes)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, keyId.ToString()),
            new Claim(ClaimTypes.Name, name),
            new Claim(ClaimTypes.Role, AnalystRoles.Service),
            new Claim("role", AnalystRoles.Service),
            new Claim("tenant_id", tenantId),
            new Claim("auth_type", "service_key"),
            new Claim("scope", string.IsNullOrWhiteSpace(scopes) ? "operational" : scopes.Trim().ToLowerInvariant())
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
