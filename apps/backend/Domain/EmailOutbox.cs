namespace VisoHelp.Api.Domain;

/// <summary>Fila de e-mail (outbox): envio assíncrono com retry e dedupe.</summary>
public class EmailOutbox
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = Tenant.DefaultId;
    public string To { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    /// <summary>Reply-To específico da mensagem (token de resposta do chamado).</summary>
    public string? ReplyTo { get; set; }
    /// <summary>pending | sent | failed</summary>
    public string Status { get; set; } = "pending";
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
    public string? LastError { get; set; }
    /// <summary>Chave de deduplicação (única quando presente).</summary>
    public string? DedupeKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
