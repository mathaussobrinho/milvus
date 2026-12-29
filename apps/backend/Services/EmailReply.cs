using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>
/// Responder chamado pelo e-mail: cada aviso ao solicitante sai com
/// Reply-To respostas+&lt;token&gt;@&lt;dominio&gt; (Email:ReplyDomain). O receptor
/// (caixa IMAP ou MX/webhook) entrega a resposta em POST /inbound/email
/// assinado com Email:InboundSecret; aqui o token identifica chamado +
/// solicitante, o From precisa bater, e o texto vira comentário do cliente.
/// Sem Email:ReplyDomain configurado, nenhum Reply-To de token é emitido.
/// </summary>
public class EmailReplyTokens(VisoHelpDbContext db, IConfiguration configuration)
{
    public string? ReplyDomain =>
        string.IsNullOrWhiteSpace(configuration["Email:ReplyDomain"])
            ? null
            : configuration["Email:ReplyDomain"]!.Trim().TrimStart('@').ToLowerInvariant();

    /// <summary>
    /// Endereço de resposta do chamado, ou null sem domínio configurado.
    /// Token derivado por HMAC (segredo do servidor) de chamado+e-mail:
    /// estável entre avisos — responder a um e-mail antigo continua valendo —
    /// e só o hash fica no banco, para revogação/expiração.
    /// </summary>
    public async Task<string?> ReplyToForAsync(Ticket ticket, CancellationToken ct = default)
    {
        var domain = ReplyDomain;
        if (domain is null || string.IsNullOrWhiteSpace(ticket.RequesterEmail))
            return null;
        var secret = configuration["Email:InboundSecret"] ?? configuration["Jwt:Key"] ?? "";
        if (secret.Length < 16)
            return null;
        var email = ticket.RequesterEmail.Trim().ToLowerInvariant();
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var raw = Convert.ToBase64String(
                hmac.ComputeHash(Encoding.UTF8.GetBytes($"visohelp-reply:{ticket.Id}:{email}"))[..24])
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var hash = SecretTokens.Hash(raw);
        var now = DateTimeOffset.UtcNow;
        var existing = await db.TicketEmailReplyTokens
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (existing is null)
        {
            db.TicketEmailReplyTokens.Add(new TicketEmailReplyToken
            {
                TenantId = ticket.TenantId,
                TicketId = ticket.Id,
                RequesterEmail = email,
                TokenHash = hash,
                ExpiresAt = now.AddDays(90),
                CreatedAt = now,
                UpdatedAt = now
            });
            await db.SaveChangesAsync(ct);
        }
        else if (existing.RevokedAt is not null || existing.ExpiresAt <= now)
        {
            existing.RevokedAt = null;
            existing.ExpiresAt = now.AddDays(90);
            existing.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
        }
        return $"respostas+{raw}@{domain}";
    }

    public static string? ExtractToken(string? to)
    {
        if (string.IsNullOrWhiteSpace(to))
            return null;
        foreach (var part in to.Split([',', ';', ' ', '<', '>'], StringSplitOptions.RemoveEmptyEntries))
        {
            var addr = part.Trim().Trim('"');
            var at = addr.IndexOf('@');
            if (at <= 0) continue;
            var local = addr[..at];
            var plus = local.IndexOf('+');
            if (plus >= 0 && plus < local.Length - 1 &&
                local[..plus].Equals("respostas", StringComparison.OrdinalIgnoreCase))
                return local[(plus + 1)..];
        }
        return null;
    }
}

public record InboundEmailResult(bool Accepted, string Status, string? Reason, Guid? TicketId);

/// <summary>Processa um e-mail de entrada já extraído pelo receptor.</summary>
public class InboundEmailProcessor(
    VisoHelpDbContext db, TenantContext tenantContext, TicketNotifications notifications)
{
    public async Task<InboundEmailResult> ProcessAsync(
        string? messageId, string? from, string? to, string? subject, string? textBody,
        string? autoSubmitted, string? precedence, CancellationToken ct = default)
    {
        var mid = string.IsNullOrWhiteSpace(messageId)
            ? $"sem-id:{SecretTokens.Hash($"{from}|{to}|{subject}|{textBody}")}"
            : messageId.Trim().Trim('<', '>');
        if (mid.Length > 300) mid = mid[..300];

        tenantContext.BypassFilters();
        if (await db.EmailInbounds.AsNoTracking().AnyAsync(x => x.MessageId == mid, ct))
            return new InboundEmailResult(true, "duplicate", "Message-ID já processado.", null);

        async Task<InboundEmailResult> Reject(string reason, string tenantId = Tenant.DefaultId, Guid? ticketId = null)
        {
            db.EmailInbounds.Add(new EmailInbound
            {
                TenantId = tenantId, MessageId = mid, TicketId = ticketId,
                Status = "rejected", Reason = reason, CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(ct);
            return new InboundEmailResult(false, "rejected", reason, ticketId);
        }

        // Anti-loop: auto-resposta/OOO/bulk nunca vira comentário.
        if (!string.IsNullOrWhiteSpace(autoSubmitted) &&
            !autoSubmitted.Trim().Equals("no", StringComparison.OrdinalIgnoreCase))
            return await Reject("auto-submitted");
        if (!string.IsNullOrWhiteSpace(precedence) &&
            (precedence.Contains("bulk", StringComparison.OrdinalIgnoreCase) ||
             precedence.Contains("junk", StringComparison.OrdinalIgnoreCase) ||
             precedence.Contains("list", StringComparison.OrdinalIgnoreCase)))
            return await Reject("precedence-bulk");
        var fromEmail = ExtractEmail(from);
        if (fromEmail is null || fromEmail.StartsWith("mailer-daemon@", StringComparison.OrdinalIgnoreCase) ||
            fromEmail.StartsWith("postmaster@", StringComparison.OrdinalIgnoreCase) ||
            fromEmail.StartsWith("respostas+", StringComparison.OrdinalIgnoreCase))
            return await Reject("remetente-invalido");

        var token = EmailReplyTokens.ExtractToken(to);
        if (token is null)
            return await Reject("sem-token");
        var hash = SecretTokens.Hash(token);
        var now = DateTimeOffset.UtcNow;
        var row = await db.TicketEmailReplyTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.RevokedAt == null && t.ExpiresAt > now, ct);
        if (row is null)
            return await Reject("token-invalido-ou-expirado");
        // Token é a credencial; From divergente (alias/caixa compartilhada)
        // é rejeitado e registrado, nunca aceito em silêncio.
        if (!string.Equals(fromEmail, row.RequesterEmail, StringComparison.OrdinalIgnoreCase))
            return await Reject("remetente-divergente", row.TenantId, row.TicketId);

        tenantContext.SetTenant(row.TenantId);
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == row.TicketId, ct);
        if (ticket is null)
            return await Reject("chamado-nao-encontrado", row.TenantId, row.TicketId);
        if (TicketStatuses.IsTerminal(ticket.Status))
            return await Reject("chamado-encerrado", row.TenantId, ticket.Id);

        var body = StripQuotedHistory(textBody);
        if (string.IsNullOrWhiteSpace(body))
            return await Reject("corpo-vazio", row.TenantId, ticket.Id);
        if (body.Length > 4000) body = body[..4000];

        var author = string.IsNullOrWhiteSpace(ticket.RequesterName) ? "Cliente" : ticket.RequesterName.Trim();
        db.TicketComments.Add(new TicketComment
        {
            TenantId = ticket.TenantId,
            TicketId = ticket.Id,
            Body = body,
            IsInternalOnly = false,
            AuthorName = author,
            IsFromClient = true,
            CreatedAt = now
        });
        ticket.UpdatedAt = now;
        if (ticket.Status == "waiting")
            ticket.Status = "in_progress";
        TicketAudit.Add(db, ticket, "client_comment", author, null,
            "Cliente respondeu pelo e-mail.", "email");
        db.EmailInbounds.Add(new EmailInbound
        {
            TenantId = ticket.TenantId, MessageId = mid, TicketId = ticket.Id,
            Status = "processed", CreatedAt = now
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Corrida no dedupe por Message-ID.
            return new InboundEmailResult(true, "duplicate", "Message-ID já processado.", ticket.Id);
        }
        await notifications.TicketUpdatedAsync(ticket,
            "O cliente respondeu no chamado (por e-mail).", notifyRequester: false, ct);
        return new InboundEmailResult(true, "processed", null, ticket.Id);
    }

    public static string? ExtractEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var v = value.Trim();
        var lt = v.IndexOf('<');
        var gt = v.IndexOf('>');
        if (lt >= 0 && gt > lt)
            v = v[(lt + 1)..gt].Trim();
        return v.Contains('@') ? v.ToLowerInvariant() : null;
    }

    /// <summary>Remove histórico citado/assinatura: fica só a resposta nova.</summary>
    public static string StripQuotedHistory(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>();
        foreach (var line in lines)
        {
            var t = line.Trim();
            if (t.StartsWith('>'))
                break;
            if (t.StartsWith("-----Original Message-----", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("-----Mensagem original-----", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("Em ", StringComparison.OrdinalIgnoreCase) && t.Contains("escreveu:") ||
                t.StartsWith("On ", StringComparison.OrdinalIgnoreCase) && t.Contains("wrote:") ||
                t == "--" || t == "-- " ||
                t.Contains("responda acima desta linha", StringComparison.OrdinalIgnoreCase))
                break;
            kept.Add(line.TrimEnd());
        }
        return string.Join("\n", kept).Trim();
    }

    /// <summary>Assinatura HMAC-SHA256 do corpo cru (header X-VisoHelp-Signature: sha256=&lt;hex&gt;).</summary>
    public static bool SignatureOk(string secret, byte[] body, string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
            return false;
        var given = header.Trim();
        if (given.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
            given = given[7..];
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var expected = Convert.ToHexString(hmac.ComputeHash(body)).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given.ToLowerInvariant()));
    }
}
