namespace VisoHelp.Api.Domain;

public class Device
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = "default";
    /// <summary>Hash SHA-256 (hex) da chave do agente. A chave em claro nunca fica no banco.</summary>
    public string AgentKeyHash { get; set; } = string.Empty;
    /// <summary>Cliente cadastrado quando o sync envia codigo publico.</summary>
    public Guid? ClientId { get; set; }
    public Client? Client { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public long? TotalRamMb { get; set; }
    public int? TotalDiskGb { get; set; }
    /// <summary>Espaço livre no disco do sistema (GB), reportado pelo agente.</summary>
    public int? FreeDiskGb { get; set; }
    /// <summary>Tipo/modelo do disco do sistema (ex.: "SSD NVMe · Samsung 970 EVO").</summary>
    public string? DiskSummary { get; set; }
    /// <summary>"active" ou "pending" (quarentena: possível duplicado aguardando Admin).</summary>
    public string AdoptionStatus { get; set; } = "active";
    /// <summary>Dispositivo ativo que este pendente provavelmente duplica (mesmo MAC/hostname).</summary>
    public Guid? PossibleDuplicateOfDeviceId { get; set; }
    public string? AntivirusSummary { get; set; }
    /// <summary>Nome do processador (WMI).</summary>
    public string? CpuSummary { get; set; }
    /// <summary>Placa(s) de video (WMI Win32_VideoController).</summary>
    public string? GpuSummary { get; set; }
    /// <summary>Ultimo arranque do SO reportado pelo agente (WMI).</summary>
    public DateTimeOffset? LastOsBootAt { get; set; }
    /// <summary>Temperatura aproximada da CPU em graus Celsius (quando disponivel).</summary>
    public int? CpuTempC { get; set; }
    /// <summary>Versão do agente Windows reportada no sync (null = agente antigo, anterior a este campo).</summary>
    public string? AgentVersion { get; set; }
    /// <summary>Notas internas editadas no painel.</summary>
    public string? Notes { get; set; }
    public string Hostname { get; set; } = string.Empty;
    public string OperatingSystem { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public bool IsOnline { get; set; } = true;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
