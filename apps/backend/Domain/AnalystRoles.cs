namespace VisoHelp.Api.Domain;

/// <summary>
/// Papeis minimos (Fase 0 / RBAC). Hoje o papel e derivado de
/// <see cref="Analyst.IsMaster"/>: master = Admin, demais analistas = Analista.
/// Cliente e o utilizador do portal publico (sem JWT de analista); o papel
/// autenticado de cliente entra na Fase 1 (multi-tenant).
/// </summary>
public static class AnalystRoles
{
    public const string Admin = "Admin";
    public const string Analista = "Analista";
    public const string Cliente = "Cliente";

    public const string Service = "Service";

    public static string ForAnalyst(Analyst analyst) =>
        analyst.IsMaster || string.Equals(analyst.Role, Admin, StringComparison.OrdinalIgnoreCase)
            ? Admin
            : Analista;

    public static bool IsValid(string? role) =>
        string.Equals(role, Admin, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, Analista, StringComparison.OrdinalIgnoreCase);
}
