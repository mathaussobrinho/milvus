using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Services;

/// <summary>
/// SLA em horario comercial do tenant: soma minutos uteis (dias/horas
/// configurados no Tenant, fuso do tenant) a partir da abertura.
/// </summary>
public static class SlaService
{
    public static TimeZoneInfo ResolveTimeZone(string? id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(
                string.IsNullOrWhiteSpace(id) ? "America/Sao_Paulo" : id.Trim());
        }
        catch
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        }
    }

    /// <summary>Avanca <paramref name="businessMinutes"/> minutos uteis a partir de <paramref name="startUtc"/>.</summary>
    public static DateTimeOffset AddBusinessMinutes(DateTimeOffset startUtc, int businessMinutes, Tenant tenant)
    {
        var tz = ResolveTimeZone(tenant.TimeZoneId);
        var local = TimeZoneInfo.ConvertTime(startUtc, tz);
        var remaining = Math.Max(0, businessMinutes);

        // Normaliza para dentro do expediente.
        local = NextBusinessMoment(local, tenant);
        while (remaining > 0)
        {
            var endOfDay = new DateTimeOffset(local.Date.AddHours(tenant.BusinessEndHour), local.Offset);
            var available = (int)(endOfDay - local).TotalMinutes;
            if (available <= 0)
            {
                local = NextBusinessMoment(endOfDay, tenant);
                continue;
            }
            if (remaining <= available)
            {
                local = local.AddMinutes(remaining);
                remaining = 0;
            }
            else
            {
                remaining -= available;
                local = NextBusinessMoment(endOfDay, tenant);
            }
        }
        return local.ToUniversalTime();
    }

    private static DateTimeOffset NextBusinessMoment(DateTimeOffset local, Tenant tenant)
    {
        var cursor = local;
        for (var i = 0; i < 370; i++)
        {
            var start = new DateTimeOffset(cursor.Date.AddHours(tenant.BusinessStartHour), cursor.Offset);
            var end = new DateTimeOffset(cursor.Date.AddHours(tenant.BusinessEndHour), cursor.Offset);
            if (tenant.IsBusinessDay(cursor.DayOfWeek))
            {
                if (cursor < start) return start;
                if (cursor < end) return cursor;
            }
            cursor = new DateTimeOffset(cursor.Date.AddDays(1).AddHours(tenant.BusinessStartHour), cursor.Offset);
            // Reajusta o offset (horario de verao) para o novo dia.
            var tz = ResolveTimeZone(tenant.TimeZoneId);
            cursor = new DateTimeOffset(cursor.DateTime, tz.GetUtcOffset(cursor.DateTime));
        }
        return cursor;
    }

    /// <summary>Calcula e grava os prazos do chamado a partir da politica da prioridade.</summary>
    public static async Task ApplyDeadlinesAsync(VisoHelpDbContext db, Ticket ticket, CancellationToken ct = default, DateTimeOffset? resolutionFrom = null)
    {
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ticket.TenantId, ct)
                     ?? new Tenant { Id = ticket.TenantId };
        var policy = await db.SlaPolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == ticket.TenantId && p.Priority == ticket.Priority, ct);
        if (policy is null)
        {
            policy = SlaPolicy.DefaultsFor(ticket.TenantId).First(p => p.Priority == ticket.Priority);
        }
        var firstDue = AddBusinessMinutes(ticket.CreatedAt, policy.FirstResponseMinutes, tenant);
        var resolutionDue = AddBusinessMinutes(resolutionFrom ?? ticket.CreatedAt, policy.ResolutionMinutes, tenant);
        // Prazo mudou (ex.: prioridade nova): rearma o alerta daquele prazo.
        if (ticket.SlaFirstResponseDueAt != firstDue)
            ticket.SlaFirstResponseAlertSentAt = null;
        if (ticket.SlaResolutionDueAt != resolutionDue)
            ticket.SlaResolutionAlertSentAt = null;
        ticket.SlaFirstResponseDueAt = firstDue;
        ticket.SlaResolutionDueAt = resolutionDue;
    }

    public static bool IsFirstResponseBreached(Ticket t, DateTimeOffset now) =>
        t.FirstResponseAt is null && t.SlaFirstResponseDueAt is { } due && due < now && !TicketStatuses.IsTerminal(t.Status);

    public static bool IsResolutionBreached(Ticket t, DateTimeOffset now) =>
        t.ResolvedAt is null && t.SlaResolutionDueAt is { } due && due < now && !TicketStatuses.IsTerminal(t.Status);

    /// <summary>Estouro histórico (relatório): respondeu/resolveu depois do prazo, ou segue estourado.</summary>
    public static bool WasBreached(Ticket t, DateTimeOffset now) =>
        (t.SlaFirstResponseDueAt is { } fr && (t.FirstResponseAt ?? (TicketStatuses.IsTerminal(t.Status) ? t.ResolvedAt : now)) is { } frAt && frAt > fr) ||
        (t.SlaResolutionDueAt is { } res && (t.ResolvedAt ?? now) > res && (t.ResolvedAt is not null || !TicketStatuses.IsTerminal(t.Status)));

    /// <summary>Em risco: vence nas próximas 2 horas e ainda não estourou.</summary>
    public static bool IsAtRisk(Ticket t, DateTimeOffset now) =>
        !TicketStatuses.IsTerminal(t.Status) &&
        ((t.FirstResponseAt is null && t.SlaFirstResponseDueAt is { } fr && fr >= now && fr <= now.AddHours(2)) ||
         (t.ResolvedAt is null && t.SlaResolutionDueAt is { } res && res >= now && res <= now.AddHours(2)));
}
