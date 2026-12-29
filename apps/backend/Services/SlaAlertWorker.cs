using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>
/// Alerta de estouro de SLA: a cada 5 minutos procura chamados abertos com
/// prazo vencido, registra evento de auditoria e avisa por e-mail uma unica
/// vez por tipo de prazo (primeira resposta / resolucao).
/// </summary>
public class SlaAlertWorker(IServiceScopeFactory scopeFactory, ILogger<SlaAlertWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Espera a subida (migrations/bootstrap) antes da primeira varredura.
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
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
        var now = DateTimeOffset.UtcNow;

        var candidates = await db.Tickets
            .Where(t => t.Status != "resolved" && t.Status != "closed" &&
                        ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null &&
                          t.SlaFirstResponseDueAt < now && t.SlaFirstResponseAlertSentAt == null) ||
                         (t.ResolvedAt == null && t.SlaResolutionDueAt != null &&
                          t.SlaResolutionDueAt < now && t.SlaResolutionAlertSentAt == null)))
            .Take(200)
            .ToListAsync(ct);

        foreach (var ticket in candidates)
        {
            if (SlaService.IsFirstResponseBreached(ticket, now) && ticket.SlaFirstResponseAlertSentAt is null)
            {
                ticket.SlaFirstResponseAlertSentAt = now;
                TicketAudit.Add(db, ticket, "sla_breached", "Sistema", null, "SLA de primeira resposta estourado.");
                await db.SaveChangesAsync(ct);
                await notifications.SlaBreachAsync(ticket, "primeira resposta", ct);
            }
            if (SlaService.IsResolutionBreached(ticket, now) && ticket.SlaResolutionAlertSentAt is null)
            {
                ticket.SlaResolutionAlertSentAt = now;
                TicketAudit.Add(db, ticket, "sla_breached", "Sistema", null, "SLA de resolucao estourado.");
                await db.SaveChangesAsync(ct);
                await notifications.SlaBreachAsync(ticket, "resolucao", ct);
            }
        }
    }
}
