using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>Notificações por e-mail do chamado (via outbox; nunca quebra o fluxo).</summary>
public class TicketNotifications(VisoHelpDbContext db, IEmailSender email, EmailReplyTokens replyTokens)
{
    private string AppUrl => Environment.GetEnvironmentVariable("APP_PUBLIC_URL")?.TrimEnd('/') ?? "";

    private static string Proto(Ticket ticket) =>
        ticket.ProtocolNumber > 0 ? $" [{TicketProtocol.Format(ticket.ProtocolNumber)}]" : "";

    private async Task<(string Hint, string? ReplyTo)> ReplyHintAsync(Ticket ticket, CancellationToken ct)
    {
        var replyTo = await replyTokens.ReplyToForAsync(ticket, ct);
        return replyTo is null
            ? ("", null)
            : ("\n\nResponda a este e-mail para comentar no chamado (escreva acima desta linha).", replyTo);
    }

    public static string StatusPt(string status) => status switch
    {
        "open" => "aberto",
        "in_progress" => "em atendimento",
        "waiting" => "aguardando retorno",
        "resolved" => "resolvido",
        "closed" => "fechado",
        _ => status
    };

    public static string PriorityPt(string priority) => priority switch
    {
        "low" => "baixa", "medium" => "média", "high" => "alta", "critical" => "crítica",
        _ => priority
    };

    /// <param name="notifyRequester">
    /// false quando o solicitante não foi verificado (portal com e-mail digitado):
    /// evita usar o SMTP como relay de spam para endereço arbitrário.
    /// </param>
    public async Task TicketCreatedAsync(Ticket ticket, CancellationToken ct = default, bool notifyRequester = true)
    {
        if (notifyRequester && !string.IsNullOrWhiteSpace(ticket.RequesterEmail))
        {
            var dueText = "";
            if (ticket.SlaResolutionDueAt is { } due)
            {
                var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ticket.TenantId, ct);
                var local = TimeZoneInfo.ConvertTime(due, SlaService.ResolveTimeZone(tenant?.TimeZoneId));
                dueText = $"\nPrazo de resolução (SLA): {local:dd/MM/yyyy HH:mm}.";
            }
            var (hint, replyTo) = await ReplyHintAsync(ticket, ct);
            await email.SendAsync(ticket.RequesterEmail,
                $"Chamado aberto{Proto(ticket)}: {ticket.Title}",
                $"Olá{FirstName(ticket.RequesterName)},\n\nSeu chamado {TicketProtocol.Format(ticket.ProtocolNumber)} \"{ticket.Title}\" foi aberto e nossa equipe já foi avisada." +
                dueText + hint + PortalHint(), ct,
                dedupeKey: $"ticket-created-requester:{ticket.Id}", tenantId: ticket.TenantId, replyTo: replyTo);
        }
        foreach (var to in await TeamRecipientsAsync(ticket, ct))
        {
            await email.SendAsync(to,
                $"Novo chamado{Proto(ticket)}: {ticket.Title}",
                $"Um novo chamado foi aberto: \"{ticket.Title}\" (prioridade {PriorityPt(ticket.Priority)})." +
                (string.IsNullOrWhiteSpace(ticket.RequesterName) ? "" : $"\nSolicitante: {ticket.RequesterName} <{ticket.RequesterEmail}>."), ct,
                dedupeKey: $"ticket-created-team:{ticket.Id}:{to.ToLowerInvariant()}", tenantId: ticket.TenantId);
        }
    }

    public async Task TicketUpdatedAsync(Ticket ticket, string what, bool notifyRequester, CancellationToken ct = default, string? commentBody = null)
    {
        var stamp = ticket.UpdatedAt.UtcTicks;
        if (notifyRequester && !string.IsNullOrWhiteSpace(ticket.RequesterEmail))
        {
            var (hint, replyTo) = await ReplyHintAsync(ticket, ct);
            var quoted = string.IsNullOrWhiteSpace(commentBody) ? "" : $"\n\n\"{commentBody.Trim()}\"";
            await email.SendAsync(ticket.RequesterEmail,
                $"Atualização do chamado{Proto(ticket)}: {ticket.Title}",
                $"Olá{FirstName(ticket.RequesterName)},\n\n{what}{quoted}\nChamado {TicketProtocol.Format(ticket.ProtocolNumber)}: \"{ticket.Title}\" (status {StatusPt(ticket.Status)})." + hint + PortalHint(), ct,
                dedupeKey: $"ticket-updated-requester:{ticket.Id}:{stamp}", tenantId: ticket.TenantId, replyTo: replyTo);
        }
        else if (!notifyRequester)
        {
            foreach (var to in await TeamRecipientsAsync(ticket, ct))
                await email.SendAsync(to, $"Chamado atualizado{Proto(ticket)}: {ticket.Title}",
                    $"{what}\nChamado: \"{ticket.Title}\".", ct,
                    dedupeKey: $"ticket-updated-team:{ticket.Id}:{stamp}:{to.ToLowerInvariant()}", tenantId: ticket.TenantId);
        }
    }

    public async Task TicketClosedAsync(Ticket ticket, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ticket.RequesterEmail))
            return;
        await email.SendAsync(ticket.RequesterEmail,
            $"Chamado encerrado{Proto(ticket)}: {ticket.Title}",
            $"Olá{FirstName(ticket.RequesterName)},\n\nSeu chamado {TicketProtocol.Format(ticket.ProtocolNumber)} \"{ticket.Title}\" foi {StatusPt(ticket.Status)}. Obrigado pelo contato. Se o problema voltar em até 7 dias, reabra pelo portal." + PortalHint(), ct,
            dedupeKey: $"ticket-closed:{ticket.Id}:{ticket.ResolvedAt?.UtcTicks}", tenantId: ticket.TenantId);
    }

    /// <summary>Devolve true só se o alerta foi enfileirado (ou já estava) p/ algum destinatário.</summary>
    public async Task<bool> SlaBreachAsync(Ticket ticket, string kind, CancellationToken ct = default)
    {
        var recipients = await TeamRecipientsAsync(ticket, ct);
        if (recipients.Count == 0)
            return false;
        var due = kind.Contains("primeira") ? ticket.SlaFirstResponseDueAt : ticket.SlaResolutionDueAt;
        var queued = false;
        foreach (var to in recipients)
        {
            queued |= await email.SendAsync(to,
                $"SLA estourado ({kind}){Proto(ticket)}: {ticket.Title}",
                $"O chamado \"{ticket.Title}\" estourou o SLA de {kind}. Prioridade {PriorityPt(ticket.Priority)}, status {StatusPt(ticket.Status)}.", ct,
                dedupeKey: $"sla-breach:{ticket.Id}:{kind}:{due?.UtcTicks}:{to.ToLowerInvariant()}",
                tenantId: ticket.TenantId);
        }
        return queued;
    }

    private async Task<List<string>> TeamRecipientsAsync(Ticket ticket, CancellationToken ct)
    {
        if (ticket.AssigneeAnalystId is { } assigneeId)
        {
            var assigneeEmail = await db.Analysts.AsNoTracking()
                .Where(a => a.Id == assigneeId && a.TenantId == ticket.TenantId)
                .Select(a => a.Email)
                .FirstOrDefaultAsync(ct);
            if (!string.IsNullOrWhiteSpace(assigneeEmail))
                return [assigneeEmail];
        }
        return await db.Analysts.AsNoTracking()
            .Where(a => a.TenantId == ticket.TenantId && (a.IsMaster || a.Role == AnalystRoles.Admin))
            .Select(a => a.Email)
            .ToListAsync(ct);
    }

    private string PortalHint() => AppUrl.Length > 0 ? $"\n\nAcompanhe pelo portal: {AppUrl}" : "";
    private static string FirstName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "" : $" {name.Trim().Split(' ')[0]}";
}
