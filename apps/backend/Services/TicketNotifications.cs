using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>
/// Notificacoes por e-mail do chamado. Sem SMTP configurado vira no-op
/// (ver SmtpEmailSender) e nunca quebra o fluxo.
/// </summary>
public class TicketNotifications(VisoHelpDbContext db, IEmailSender email)
{
    private string AppUrl => Environment.GetEnvironmentVariable("APP_PUBLIC_URL")?.TrimEnd('/') ?? "";

    public async Task TicketCreatedAsync(Ticket ticket, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(ticket.RequesterEmail))
        {
            await email.SendAsync(ticket.RequesterEmail,
                $"Chamado aberto: {ticket.Title}",
                $"Ola{FirstName(ticket.RequesterName)},\n\nSeu chamado \"{ticket.Title}\" foi aberto e nossa equipe ja foi avisada." +
                (ticket.SlaResolutionDueAt is { } due ? $"\nPrazo de resolucao (SLA): {due:dd/MM/yyyy HH:mm} (UTC)." : "") +
                PortalHint(), ct);
        }
        foreach (var to in await TeamRecipientsAsync(ticket, ct))
        {
            await email.SendAsync(to,
                $"Novo chamado: {ticket.Title}",
                $"Um novo chamado foi aberto: \"{ticket.Title}\" (prioridade {ticket.Priority})." +
                (string.IsNullOrWhiteSpace(ticket.RequesterName) ? "" : $"\nSolicitante: {ticket.RequesterName} <{ticket.RequesterEmail}>."), ct);
        }
    }

    public async Task TicketUpdatedAsync(Ticket ticket, string what, bool notifyRequester, CancellationToken ct = default)
    {
        if (notifyRequester && !string.IsNullOrWhiteSpace(ticket.RequesterEmail))
        {
            await email.SendAsync(ticket.RequesterEmail,
                $"Atualizacao do chamado: {ticket.Title}",
                $"Ola{FirstName(ticket.RequesterName)},\n\n{what}\nChamado: \"{ticket.Title}\" (status {ticket.Status})." + PortalHint(), ct);
        }
        else if (!notifyRequester)
        {
            foreach (var to in await TeamRecipientsAsync(ticket, ct))
                await email.SendAsync(to, $"Chamado atualizado: {ticket.Title}", $"{what}\nChamado: \"{ticket.Title}\".", ct);
        }
    }

    public async Task TicketClosedAsync(Ticket ticket, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ticket.RequesterEmail))
            return;
        await email.SendAsync(ticket.RequesterEmail,
            $"Chamado encerrado: {ticket.Title}",
            $"Ola{FirstName(ticket.RequesterName)},\n\nSeu chamado \"{ticket.Title}\" foi {ticket.Status}. Obrigado pelo contato." + PortalHint(), ct);
    }

    public async Task SlaBreachAsync(Ticket ticket, string kind, CancellationToken ct = default)
    {
        foreach (var to in await TeamRecipientsAsync(ticket, ct))
        {
            await email.SendAsync(to,
                $"SLA estourado ({kind}): {ticket.Title}",
                $"O chamado \"{ticket.Title}\" estourou o SLA de {kind}. Prioridade {ticket.Priority}, status {ticket.Status}.", ct);
        }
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
