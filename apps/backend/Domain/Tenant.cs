namespace VisoHelp.Api.Domain;

/// <summary>
/// Empresa cliente do SaaS (Fase 1). O Id e o slug do tenant e e o valor
/// gravado em tenant_id nas demais tabelas (coluna string ja existente);
/// os dados legados pertencem ao tenant "default", criado na migration.
/// </summary>
public class Tenant
{
    public const string DefaultId = "default";

    /// <summary>Slug unico (ex.: "sysmath"). Imutavel apos criacao.</summary>
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>trial | active | suspended</summary>
    public string Status { get; set; } = "trial";
    /// <summary>Plano comercial (billing e Fase 3; aqui so registro).</summary>
    public string Plan { get; set; } = "trial";
    public DateTimeOffset? TrialEndsAt { get; set; }
    public DateTimeOffset? EmailVerifiedAt { get; set; }
    public DateTimeOffset? TermsAcceptedAt { get; set; }
    public string? TermsAcceptedIp { get; set; }
    /// <summary>Fuso do horario comercial/SLA (IANA).</summary>
    public string TimeZoneId { get; set; } = "America/Sao_Paulo";
    /// <summary>Inicio do expediente (hora local, 0-23).</summary>
    public int BusinessStartHour { get; set; } = 8;
    /// <summary>Fim do expediente (hora local, 1-24).</summary>
    public int BusinessEndHour { get; set; } = 18;
    /// <summary>Dias uteis ISO (1=seg ... 7=dom), separados por virgula.</summary>
    public string BusinessDays { get; set; } = "1,2,3,4,5";
    /// <summary>Próximo protocolo humano de chamado deste tenant.</summary>
    public long NextTicketProtocol { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsBusinessDay(DayOfWeek day)
    {
        var iso = day == DayOfWeek.Sunday ? 7 : (int)day;
        return BusinessDays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(iso.ToString());
    }
}
