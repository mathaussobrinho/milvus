using System.Security.Claims;

namespace VisoHelp.Api.Endpoints;

public static class AuthHelper
{
    public static bool TryGetAnalystId(ClaimsPrincipal user, out Guid id)
    {
        id = default;
        var sub = user.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? user.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub);
        return sub is not null && Guid.TryParse(sub, out id);
    }
}

public static class AuthHelperExtensions
{
    public static string? TenantId(ClaimsPrincipal user) => user.FindFirstValue("tenant_id");
    public static bool IsServiceKey(ClaimsPrincipal user) =>
        user.HasClaim("auth_type", "service_key");
    public static bool IsAdmin(ClaimsPrincipal user) =>
        !IsServiceKey(user) &&
        (user.HasClaim("role", Domain.AnalystRoles.Admin) || user.HasClaim("is_master", "true"));
    public static string ActorName(ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.Name) ?? (IsServiceKey(user) ? "Serviço (API)" : "Analista");
    public static string ActorType(ClaimsPrincipal user) => IsServiceKey(user) ? "service" : "analyst";
    public static string Scope(ClaimsPrincipal user) =>
        user.FindFirstValue("scope") ?? "operational";
    public static bool IsReadOnlyServiceKey(ClaimsPrincipal user) =>
        IsServiceKey(user) && string.Equals(Scope(user), "read-only", StringComparison.OrdinalIgnoreCase);
}
