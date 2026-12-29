using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>
/// Protocolo humano sequencial por tenant (#1042). O contador vive no Tenant
/// e é incrementado dentro de transação: quem chama segura a transação até o
/// SaveChanges do chamado e comita — sem duplicidade sob concorrência e sem
/// queimar número em rollback.
/// </summary>
public static class TicketProtocol
{
    public static string Format(long number) => number > 0 ? $"#{number}" : "";

    public static async Task<IDbContextTransaction?> AssignAsync(
        VisoHelpDbContext db, Ticket ticket, CancellationToken ct = default)
    {
        IDbContextTransaction? tx = null;
        if (db.Database.CurrentTransaction is null)
            tx = await db.Database.BeginTransactionAsync(ct);

        var updated = await db.Tenants
            .Where(t => t.Id == ticket.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(
                t => t.NextTicketProtocol, t => t.NextTicketProtocol + 1), ct);
        if (updated == 0)
        {
            // Tenant sem linha (legado): cai para max+1 dentro da transação.
            var max = await db.Tickets.AsNoTracking()
                .Where(t => t.TenantId == ticket.TenantId)
                .MaxAsync(t => (long?)t.ProtocolNumber, ct) ?? 0;
            ticket.ProtocolNumber = max + 1;
            return tx;
        }

        var next = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == ticket.TenantId)
            .Select(t => t.NextTicketProtocol)
            .FirstAsync(ct);
        ticket.ProtocolNumber = next - 1;
        return tx;
    }
}

/// <summary>Reabertura de chamado encerrado (painel e portal, mesma regra).</summary>
public static class TicketReopen
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    /// <summary>Devolve o erro a exibir, ou null e já aplica a reabertura (sem salvar).</summary>
    public static async Task<string?> ApplyAsync(
        VisoHelpDbContext db, Ticket ticket, string actorName, Guid? actorAnalystId,
        string actorType, DateTimeOffset now, CancellationToken ct = default)
    {
        if (!TicketStatuses.IsTerminal(ticket.Status))
            return "Este chamado não está encerrado.";
        if (ticket.ResolvedAt is { } resolvedAt && now - resolvedAt > Window)
            return "Prazo de reabertura encerrado (7 dias após a resolução). Abra um novo chamado.";

        var previous = ticket.Status;
        ticket.Status = ticket.AssigneeAnalystId is not null ? "in_progress" : "open";
        ticket.ResolvedAt = null;
        ticket.SlaResolutionAlertSentAt = null;
        ticket.UpdatedAt = now;
        // SLA de resolução recalculado a partir da reabertura.
        await SlaService.ApplyDeadlinesAsync(db, ticket, ct, resolutionFrom: now);
        TicketAudit.Add(db, ticket, "reopened", actorName, actorAnalystId,
            $"Chamado reaberto ({previous} -> {ticket.Status}).", actorType);
        return null;
    }
}
