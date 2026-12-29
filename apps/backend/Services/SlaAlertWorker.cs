using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;

namespace VisoHelp.Api.Services;

/// <summary>
/// Alerta de estouro de SLA: claim atômico por prazo (multi-instância não
/// duplica), só marca como alertado depois de enfileirar o e-mail na outbox;
/// sem SMTP/destinatário, não marca e tenta de novo na próxima varredura.
/// </summary>
public class SlaAlertWorker(IServiceScopeFactory scopeFactory, ILogger<SlaAlertWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await SweepAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Falha na varredura de SLA.");
            }
            try { await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().BypassFilters();
        var db = scope.ServiceProvider.GetRequiredService<VisoHelpDbContext>();
        var notifications = scope.ServiceProvider.GetRequiredService<TicketNotifications>();
        var email = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        if (!email.IsConfigured)
            return; // sem SMTP não marca alerta como enviado
        var now = DateTimeOffset.UtcNow;

        var candidates = await db.Tickets.AsNoTracking()
            .Where(t => t.Status != "resolved" && t.Status != "closed" &&
                        ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null &&
                          t.SlaFirstResponseDueAt < now && t.SlaFirstResponseAlertSentAt == null) ||
                         (t.ResolvedAt == null && t.SlaResolutionDueAt != null &&
                          t.SlaResolutionDueAt < now && t.SlaResolutionAlertSentAt == null)))
            .OrderBy(t => t.SlaResolutionDueAt ?? t.SlaFirstResponseDueAt)
            .Take(200)
            .ToListAsync(ct);

        foreach (var ticket in candidates)
        {
            if (SlaService.IsFirstResponseBreached(ticket, now) && ticket.SlaFirstResponseAlertSentAt is null)
            {
                var claimed = await db.Tickets
                    .Where(t => t.Id == ticket.Id && t.SlaFirstResponseAlertSentAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.SlaFirstResponseAlertSentAt, now), ct);
                if (claimed == 1)
                {
                    if (await notifications.SlaBreachAsync(ticket, "primeira resposta", ct))
                    {
                        var tracked = await db.Tickets.FirstAsync(t => t.Id == ticket.Id, ct);
                        TicketAudit.Add(db, tracked, "sla_breached", "Sistema", null,
                            "SLA de primeira resposta estourado (alerta enfileirado).", "system");
                        await db.SaveChangesAsync(ct);
                    }
                    else
                    {
                        await db.Tickets.Where(t => t.Id == ticket.Id)
                            .ExecuteUpdateAsync(s => s.SetProperty(t => t.SlaFirstResponseAlertSentAt, (DateTimeOffset?)null), ct);
                    }
                }
            }
            if (SlaService.IsResolutionBreached(ticket, now) && ticket.SlaResolutionAlertSentAt is null)
            {
                var claimed = await db.Tickets
                    .Where(t => t.Id == ticket.Id && t.SlaResolutionAlertSentAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.SlaResolutionAlertSentAt, now), ct);
                if (claimed == 1)
                {
                    if (await notifications.SlaBreachAsync(ticket, "resolução", ct))
                    {
                        var tracked = await db.Tickets.FirstAsync(t => t.Id == ticket.Id, ct);
                        TicketAudit.Add(db, tracked, "sla_breached", "Sistema", null,
                            "SLA de resolução estourado (alerta enfileirado).", "system");
                        await db.SaveChangesAsync(ct);
                    }
                    else
                    {
                        await db.Tickets.Where(t => t.Id == ticket.Id)
                            .ExecuteUpdateAsync(s => s.SetProperty(t => t.SlaResolutionAlertSentAt, (DateTimeOffset?)null), ct);
                    }
                }
            }
        }
    }
}
