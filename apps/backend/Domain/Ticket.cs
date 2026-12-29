namespace VisoHelp.Api.Domain;

public class Ticket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Protocolo humano sequencial por tenant (ex.: #1042).</summary>
    public long ProtocolNumber { get; set; }
    public string TenantId { get; set; } = "default";
    public string Title { get; set; } = string.Empty;
    /// <summary>Relato do solicitante / cliente; nao pode ser alterado via API.</summary>
    public string? ClientProvidedDescription { get; set; }
    /// <summary>Notas e descricao editavel pela equipe interna.</summary>
    public string? Description { get; set; }
    public Guid? ClientId { get; set; }
    public Client? Client { get; set; }
    /// <summary>Analista responsavel pelo atendimento do chamado.</summary>
    public Guid? AssigneeAnalystId { get; set; }
    public Analyst? AssigneeAnalyst { get; set; }
    public Guid? DeviceId { get; set; }
    /// <summary>Dados do solicitante em chamados publicos (abrir chamado).</summary>
    public string? RequesterName { get; set; }
    public string? RequesterEmail { get; set; }
    public string? RequesterPhone { get; set; }
    public string? RequesterDepartment { get; set; }
    /// <summary>Cargo do solicitante (portal publico).</summary>
    public string? RequesterRole { get; set; }
    /// <summary>Funcionário do cliente vinculado como solicitante (portal/painel), quando conhecido.</summary>
    public Guid? RequesterEmployeeId { get; set; }
    public string Status { get; set; } = "open";
    /// <summary>Primeiro comentario publico de analista (SLA de primeira resposta).</summary>
    public DateTimeOffset? FirstResponseAt { get; set; }
    /// <summary>Quando entrou em resolved/closed (SLA de resolucao).</summary>
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? SlaFirstResponseDueAt { get; set; }
    public DateTimeOffset? SlaResolutionDueAt { get; set; }
    public DateTimeOffset? SlaFirstResponseAlertSentAt { get; set; }
    public DateTimeOffset? SlaResolutionAlertSentAt { get; set; }
    public string Priority { get; set; } = "medium";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
