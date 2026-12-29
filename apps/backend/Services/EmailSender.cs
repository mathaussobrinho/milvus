using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>
/// E-mail transacional via outbox: SendAsync só enfileira (rápido, não trava a
/// requisição) e o EmailOutboxWorker envia com retry. Sem SMTP configurado,
/// SendAsync devolve false e nada é enfileirado (fluxos seguem; alerta de SLA
/// não é marcado como enviado). DedupeKey evita duplicar em retry do cliente.
/// </summary>
public interface IEmailSender
{
    bool IsConfigured { get; }
    Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default,
        string? dedupeKey = null, string? tenantId = null, string? replyTo = null);
}

public class OutboxEmailSender(
    IConfiguration configuration, VisoHelpDbContext db, TenantContext tenantContext,
    ILogger<OutboxEmailSender> logger) : IEmailSender
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(configuration["Email:Host"]);

    public async Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default,
        string? dedupeKey = null, string? tenantId = null, string? replyTo = null)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(to))
        {
            logger.LogInformation("E-mail não enfileirado (SMTP não configurado): {Subject}", SanitizeSubject(subject));
            return false;
        }
        var cleanSubject = SanitizeSubject(subject);
        if (dedupeKey is not null &&
            await db.EmailOutbox.AsNoTracking().AnyAsync(e => e.DedupeKey == dedupeKey, ct))
            return true; // já enfileirado/enviado: idempotente
        db.EmailOutbox.Add(new EmailOutbox
        {
            TenantId = tenantId ?? tenantContext.TenantId ?? Tenant.DefaultId,
            To = to.Trim(),
            Subject = cleanSubject,
            Body = body.Length > 10000 ? body[..10000] : body,
            ReplyTo = string.IsNullOrWhiteSpace(replyTo) ? null : replyTo.Trim(),
            DedupeKey = dedupeKey,
            NextAttemptAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (dedupeKey is not null)
        {
            // Corrida no dedupe: outro processo enfileirou primeiro.
            foreach (var entry in db.ChangeTracker.Entries<EmailOutbox>().ToList())
                entry.State = EntityState.Detached;
            return true;
        }
        return true;
    }

    /// <summary>Assunto sem CRLF (título multilinha não derruba o envio) e truncado.</summary>
    public static string SanitizeSubject(string subject)
    {
        var clean = string.Join(' ', subject.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return clean.Length > 200 ? clean[..200] : clean;
    }
}

/// <summary>Transporte SMTP direto (usado só pelo worker da outbox).</summary>
public static class SmtpTransport
{
    public static async Task SendAsync(IConfiguration configuration, string to, string subject, string body, CancellationToken ct, string? replyTo = null)
    {
        var host = configuration["Email:Host"]?.Trim()
                   ?? throw new InvalidOperationException("Email:Host não configurado.");
        var port = int.TryParse(configuration["Email:Port"], out var p) ? p : 587;
        var user = configuration["Email:User"]?.Trim();
        var password = configuration["Email:Password"];
        var from = configuration["Email:From"]?.Trim();
        if (string.IsNullOrWhiteSpace(from)) from = user;
        if (string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("Email:From/Email:User não configurados.");
        var displayName = configuration["Email:DisplayName"]?.Trim();
        var fromAddress = string.IsNullOrWhiteSpace(displayName)
            ? new MailAddress(from) : new MailAddress(from, displayName);
        using var message = new MailMessage(fromAddress, new MailAddress(to.Trim()))
        {
            Subject = OutboxEmailSender.SanitizeSubject(subject),
            Body = body
        };
        var effectiveReplyTo = string.IsNullOrWhiteSpace(replyTo)
            ? configuration["Email:ReplyTo"]?.Trim() : replyTo.Trim();
        if (!string.IsNullOrWhiteSpace(effectiveReplyTo))
            message.ReplyToList.Add(effectiveReplyTo);
        using var client = new SmtpClient(host, port)
        {
            // SmtpClient.EnableSsl = STARTTLS (porta 587). TLS implícito (465)
            // não é suportado por esta classe: documentado no .env.example.
            EnableSsl = !bool.TryParse(configuration["Email:EnableSsl"], out var ssl) || ssl,
            Timeout = 15000
        };
        if (!string.IsNullOrWhiteSpace(user))
            client.Credentials = new NetworkCredential(user, password ?? "");
        await client.SendMailAsync(message, ct);
    }
}

/// <summary>Envia a outbox com retry exponencial (máx. 5 tentativas).</summary>
public class EmailOutboxWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration,
    ILogger<EmailOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await SweepAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Falha na varredura da outbox de e-mail.");
            }
            try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(configuration["Email:Host"]))
            return;
        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().BypassFilters();
        var db = scope.ServiceProvider.GetRequiredService<VisoHelpDbContext>();
        var now = DateTimeOffset.UtcNow;
        var pending = await db.EmailOutbox
            .Where(e => e.Status == "pending" && e.NextAttemptAt <= now)
            .OrderBy(e => e.CreatedAt).Take(50).ToListAsync(ct);
        foreach (var mail in pending)
        {
            // Claim otimista simples: marca tentativa antes de enviar; em
            // múltiplas instâncias pode duplicar no máximo um envio por item
            // (dedupe na origem limita o impacto).
            mail.Attempts++;
            mail.NextAttemptAt = now.AddMinutes(Math.Pow(2, mail.Attempts));
            await db.SaveChangesAsync(ct);
            try
            {
                await SmtpTransport.SendAsync(configuration, mail.To, mail.Subject, mail.Body, ct, mail.ReplyTo);
                mail.Status = "sent";
                mail.SentAt = DateTimeOffset.UtcNow;
                mail.LastError = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                mail.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                if (mail.Attempts >= 5)
                    mail.Status = "failed";
                logger.LogWarning(ex, "Falha ao enviar e-mail da outbox {Id} (tentativa {Attempts}).", mail.Id, mail.Attempts);
            }
            await db.SaveChangesAsync(ct);
        }
    }
}
