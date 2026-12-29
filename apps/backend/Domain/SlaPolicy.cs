namespace VisoHelp.Api.Domain;

/// <summary>Prazo de SLA por prioridade, em minutos de horario comercial do tenant.</summary>
public class SlaPolicy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    /// <summary>low | medium | high | critical</summary>
    public string Priority { get; set; } = "medium";
    public int FirstResponseMinutes { get; set; }
    public int ResolutionMinutes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public static IEnumerable<SlaPolicy> DefaultsFor(string tenantId)
    {
        var now = DateTimeOffset.UtcNow;
        yield return new() { TenantId = tenantId, Priority = "critical", FirstResponseMinutes = 30, ResolutionMinutes = 240, CreatedAt = now, UpdatedAt = now };
        yield return new() { TenantId = tenantId, Priority = "high", FirstResponseMinutes = 60, ResolutionMinutes = 480, CreatedAt = now, UpdatedAt = now };
        yield return new() { TenantId = tenantId, Priority = "medium", FirstResponseMinutes = 240, ResolutionMinutes = 1440, CreatedAt = now, UpdatedAt = now };
        yield return new() { TenantId = tenantId, Priority = "low", FirstResponseMinutes = 480, ResolutionMinutes = 2880, CreatedAt = now, UpdatedAt = now };
    }
}
