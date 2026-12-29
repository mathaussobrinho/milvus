using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Contracts;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;
using VisoHelp.Api.Services;

namespace VisoHelp.Api.Endpoints;

public static class V1Endpoints
{
    private static readonly TimeSpan OnlineThreshold = TimeSpan.FromMinutes(5);

    public static void MapV1Endpoints(this WebApplication app)
    {
        var pub = app.MapGroup("/api/v1");
        pub.MapPublicV1Endpoints(app.Environment);

        // Autenticado: JWT de analista OU chave de servico (escopo operacional).
        var v1 = app.MapGroup("/api/v1").RequireAuthorization().RequireRateLimiting("api");
        // AdminOnly: excluir, gerir analistas/tenant/chaves (chave de servico nao passa).
        var admin = v1.MapGroup(string.Empty).RequireAuthorization("AdminOnly");
        v1.MapAccountEndpoints();
        v1.MapAdminEndpoints(admin);

        v1.MapGet("/dashboard/overview", async (VisoHelpDbContext db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var since = now - OnlineThreshold;
            var devices = await db.Devices.CountAsync(ct);
            // Online de verdade: ultimo contato recente, nao a flag eterna.
            var online = await db.Devices.CountAsync(d => d.IsOnline && d.LastSeenAt >= since, ct);
            var alerts = await db.DeviceAlerts.CountAsync(d => !d.IsResolved, ct);
            // Resolvido nao e aberto.
            var open = await db.Tickets.CountAsync(
                t => t.Status != "resolved" && t.Status != "closed", ct);
            var slaBreached = await db.Tickets.CountAsync(t =>
                t.Status != "resolved" && t.Status != "closed" &&
                ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt < now) ||
                 (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt < now)), ct);
            var riskLimit = now.AddHours(2);
            var slaAtRisk = await db.Tickets.CountAsync(t =>
                t.Status != "resolved" && t.Status != "closed" &&
                ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null &&
                  t.SlaFirstResponseDueAt >= now && t.SlaFirstResponseDueAt <= riskLimit) ||
                 (t.ResolvedAt == null && t.SlaResolutionDueAt != null &&
                  t.SlaResolutionDueAt >= now && t.SlaResolutionDueAt <= riskLimit)), ct);

            return Results.Ok(new
            {
                devices,
                onlineDevices = online,
                activeAlerts = alerts,
                openTickets = open,
                slaBreached,
                slaAtRisk
            });
        });

        v1.MapGet("/dashboard/tickets-analytics", async (VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct) =>
        {
            var byStatus = await db.Tickets.AsNoTracking()
                .GroupBy(t => t.Status)
                .Select(g => new { key = g.Key, count = g.Count() })
                .ToListAsync(ct);
            var byPriority = await db.Tickets.AsNoTracking()
                .GroupBy(t => t.Priority)
                .Select(g => new { key = g.Key, count = g.Count() })
                .ToListAsync(ct);

            var clientGroups = await db.Tickets.AsNoTracking()
                .GroupBy(t => t.ClientId)
                .Select(g => new { ClientId = g.Key, Count = g.Count() })
                .ToListAsync(ct);
            var ids = clientGroups.Where(x => x.ClientId != null)
                .Select(x => x.ClientId!.Value).Distinct().ToList();
            var nameMap = ids.Count == 0
                ? new Dictionary<Guid, string>()
                : await db.Clients.AsNoTracking().Where(c => ids.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
            var byClient = clientGroups.Select(x => new
            {
                key = x.ClientId == null ? "Sem cliente" : nameMap.GetValueOrDefault(x.ClientId.Value, "Desconhecido"),
                count = x.Count
            }).ToList();

            // Carga por analista (abertos) + tempo medio de resolucao.
            var assigneeGroups = await db.Tickets.AsNoTracking()
                .Where(t => t.Status != "resolved" && t.Status != "closed")
                .GroupBy(t => t.AssigneeAnalystId)
                .Select(g => new { AnalystId = g.Key, Count = g.Count() })
                .ToListAsync(ct);
            var analystIds = assigneeGroups.Where(x => x.AnalystId != null)
                .Select(x => x.AnalystId!.Value).Distinct().ToList();
            var analystNames = analystIds.Count == 0
                ? new Dictionary<Guid, string>()
                : await db.Analysts.AsNoTracking().Where(a => analystIds.Contains(a.Id))
                    .ToDictionaryAsync(a => a.Id, a => a.Name, ct);
            var byAssignee = assigneeGroups.Select(x => new
            {
                key = x.AnalystId == null ? "Sem responsavel" : analystNames.GetValueOrDefault(x.AnalystId.Value, "Desconhecido"),
                count = x.Count
            }).ToList();

            var resolved = await db.Tickets.AsNoTracking()
                .Where(t => t.ResolvedAt != null)
                .Select(t => new { t.CreatedAt, t.ResolvedAt })
                .ToListAsync(ct);
            double? avgResolutionMinutes = resolved.Count == 0
                ? null
                : resolved.Average(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalMinutes);

            // Por dia no fuso do tenant (America/Sao_Paulo por padrao), nao UTC.
            var tenant = tenantContext.TenantId is null
                ? null
                : await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId, ct);
            var tz = SlaService.ResolveTimeZone(tenant?.TimeZoneId);
            var todayLocal = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).Date;
            var fromLocal = todayLocal.AddDays(-13);
            var fromUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(fromLocal, DateTimeKind.Unspecified), tz));
            var createdDates = await db.Tickets.AsNoTracking()
                .Where(t => t.CreatedAt >= fromUtc)
                .Select(t => t.CreatedAt)
                .ToListAsync(ct);
            var byDayDict = new Dictionary<string, int>();
            foreach (var d in createdDates)
            {
                var day = TimeZoneInfo.ConvertTime(d, tz).ToString("yyyy-MM-dd");
                byDayDict[day] = byDayDict.GetValueOrDefault(day, 0) + 1;
            }
            var byDay = Enumerable.Range(0, 14).Select(i =>
            {
                var key = fromLocal.AddDays(i).ToString("yyyy-MM-dd");
                return new { date = key, count = byDayDict.GetValueOrDefault(key, 0) };
            }).ToList();

            return Results.Ok(new
            {
                byStatus,
                byPriority,
                byClient,
                byDay,
                byAssignee,
                avgResolutionMinutes,
                timeZone = tz.Id
            });
        });

        // ---------- Chamados ----------

        v1.MapGet("/tickets", async (int? page, int? pageSize, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var query = db.Tickets.AsNoTracking()
                .OrderByDescending(t => t.UpdatedAt)
                .Select(t => new TicketListItemDto(
                    t.Id, t.Title,
                    // Nota interna fora da listagem: so o relato do cliente.
                    t.ClientProvidedDescription,
                    t.Status, t.Priority, t.ClientId,
                    t.Client != null ? t.Client.Name : null,
                    t.AssigneeAnalystId,
                    t.AssigneeAnalyst != null ? t.AssigneeAnalyst.Name : null,
                    t.DeviceId, t.CreatedAt, t.UpdatedAt,
                    t.FirstResponseAt, t.ResolvedAt, t.SlaFirstResponseDueAt, t.SlaResolutionDueAt,
                    t.Status != "resolved" && t.Status != "closed" &&
                        ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt < now) ||
                         (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt < now)),
                    false));
            return await Pagination.ResultAsync(query, page, pageSize, ct);
        });

        v1.MapGet("/tickets/{id:guid}", async (Guid id, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var ticket = await db.Tickets.AsNoTracking()
                .Include(t => t.Client)
                .Include(t => t.AssigneeAnalyst)
                .FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Results.NotFound();

            var comments = await db.TicketComments.AsNoTracking()
                .Where(c => c.TicketId == id)
                .OrderBy(c => c.CreatedAt)
                .Select(c => new TicketCommentItemDto(
                    c.Id, c.Body, c.IsInternalOnly, c.AuthorName, c.IsFromClient, c.AuthorAnalystId, c.CreatedAt))
                .ToListAsync(ct);
            var events = await db.TicketEvents.AsNoTracking()
                .Where(e => e.TicketId == id)
                .OrderBy(e => e.CreatedAt)
                .Select(e => new TicketEventDto(e.Id, e.Type, e.ActorName, e.Details, e.CreatedAt))
                .ToListAsync(ct);

            DeviceSummaryDto? device = null;
            if (ticket.DeviceId is { } deviceId)
            {
                var d = await db.Devices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == deviceId, ct);
                if (d is not null)
                    device = new DeviceSummaryDto(d.Id, d.Hostname, d.Username, d.OperatingSystem,
                        d.IsOnline && DateTimeOffset.UtcNow - d.LastSeenAt <= OnlineThreshold, d.LastSeenAt);
            }

            var now = DateTimeOffset.UtcNow;
            return Results.Ok(new TicketDetailDto(
                ticket.Id, ticket.Title, ticket.ClientProvidedDescription, ticket.Description,
                ticket.Status, ticket.Priority, ticket.ClientId,
                ticket.Client?.Name, ticket.AssigneeAnalystId, ticket.AssigneeAnalyst?.Name,
                ticket.DeviceId, ticket.CreatedAt, ticket.UpdatedAt, comments,
                ticket.RequesterName, ticket.RequesterEmail, ticket.RequesterPhone,
                ticket.RequesterDepartment, ticket.RequesterRole, device,
                ticket.FirstResponseAt, ticket.ResolvedAt,
                ticket.SlaFirstResponseDueAt, ticket.SlaResolutionDueAt,
                SlaService.IsFirstResponseBreached(ticket, now) || SlaService.IsResolutionBreached(ticket, now),
                SlaService.IsAtRisk(ticket, now),
                events));
        });

        v1.MapGet("/tickets/{id:guid}/events", async (Guid id, int? page, int? pageSize, VisoHelpDbContext db, CancellationToken ct) =>
        {
            if (!await db.Tickets.AnyAsync(t => t.Id == id, ct))
                return Results.NotFound();
            var query = db.TicketEvents.AsNoTracking()
                .Where(e => e.TicketId == id)
                .OrderBy(e => e.CreatedAt)
                .Select(e => new TicketEventDto(e.Id, e.Type, e.ActorName, e.Details, e.CreatedAt));
            return await Pagination.ResultAsync(query, page, pageSize, ct);
        });

        v1.MapPost("/tickets/{id:guid}/comments", async (
            Guid id, CreateTicketCommentRequest body, ClaimsPrincipal user,
            VisoHelpDbContext db, TicketNotifications notifications, CancellationToken ct) =>
        {
            var error = Validation.Required(body.Body, "Comentario", 4000);
            if (error is not null)
                return Validation.BadRequest(error);

            var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Results.NotFound();
            if (TicketStatuses.IsTerminal(ticket.Status))
                return Validation.BadRequest("Chamado encerrado; nao e possivel adicionar comentarios.");

            Guid? analystId = AuthHelper.TryGetAnalystId(user, out var aid) && !AuthHelperExtensions.IsServiceKey(user)
                ? aid : null;
            var actor = AuthHelperExtensions.ActorName(user);
            var now = DateTimeOffset.UtcNow;
            var comment = new TicketComment
            {
                TenantId = ticket.TenantId,
                TicketId = id,
                Body = body.Body.Trim(),
                IsInternalOnly = body.IsInternalOnly,
                AuthorAnalystId = analystId,
                AuthorName = actor,
                IsFromClient = false,
                CreatedAt = now
            };
            db.TicketComments.Add(comment);
            ticket.UpdatedAt = now;
            TicketAudit.Add(db, ticket, "comment_added", actor, analystId,
                body.IsInternalOnly ? "Nota interna adicionada." : "Comentario publico adicionado.");
            if (!body.IsInternalOnly && ticket.FirstResponseAt is null)
            {
                ticket.FirstResponseAt = now;
                TicketAudit.Add(db, ticket, "first_response", actor, analystId, "Primeira resposta ao cliente.");
            }
            await db.SaveChangesAsync(ct);
            if (!body.IsInternalOnly)
                await notifications.TicketUpdatedAsync(ticket, "Nossa equipe respondeu no seu chamado.", notifyRequester: true, ct);
            return Results.Created($"/api/v1/tickets/{id}/comments/{comment.Id}", new { comment.Id });
        });

        v1.MapPost("/tickets", async (
            CreateTicketRequest body, ClaimsPrincipal user, VisoHelpDbContext db,
            TenantContext tenantContext, TicketNotifications notifications, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Required(body.Title, "Titulo", 200),
                Validation.Optional(body.ClientMessage, "Mensagem do cliente", 4000),
                Validation.Optional(body.InternalNotes, "Notas internas", 4000));
            if (error is not null)
                return Validation.BadRequest(error);
            if (body.ClientId is null || body.ClientId == Guid.Empty)
                return Validation.BadRequest("Solicitante (cliente) obrigatorio.");
            if (!string.IsNullOrWhiteSpace(body.Priority) && !TicketStatuses.IsValidPriority(body.Priority))
                return Validation.BadRequest("Prioridade invalida. Use low, medium, high ou critical.");

            var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == body.ClientId.Value, ct);
            if (client is null)
                return Validation.BadRequest("Cliente invalido.");
            var deviceError = await ValidateDeviceAsync(db, body.DeviceId, client.Id, ct);
            if (deviceError is not null)
                return Validation.BadRequest(deviceError);

            var now = DateTimeOffset.UtcNow;
            var ticket = new Ticket
            {
                TenantId = tenantContext.TenantId ?? client.TenantId,
                Title = body.Title.Trim(),
                ClientProvidedDescription = string.IsNullOrWhiteSpace(body.ClientMessage) ? null : body.ClientMessage.Trim(),
                Description = string.IsNullOrWhiteSpace(body.InternalNotes) ? null : body.InternalNotes.Trim(),
                Priority = string.IsNullOrWhiteSpace(body.Priority) ? "medium" : body.Priority.Trim().ToLowerInvariant(),
                Status = "open",
                ClientId = client.Id,
                DeviceId = body.DeviceId == Guid.Empty ? null : body.DeviceId,
                CreatedAt = now,
                UpdatedAt = now
            };
            await SlaService.ApplyDeadlinesAsync(db, ticket, ct);
            db.Tickets.Add(ticket);
            TicketAudit.Add(db, ticket, "created", AuthHelperExtensions.ActorName(user),
                AuthHelper.TryGetAnalystId(user, out var aid) && !AuthHelperExtensions.IsServiceKey(user) ? aid : null,
                "Chamado criado no painel.");
            await db.SaveChangesAsync(ct);
            await notifications.TicketCreatedAsync(ticket, ct);
            return Results.Created($"/api/v1/tickets/{ticket.Id}", new { ticket.Id });
        });

        v1.MapPatch("/tickets/{id:guid}", async (
            Guid id, PatchTicketRequest body, ClaimsPrincipal user, VisoHelpDbContext db,
            TicketNotifications notifications, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Optional(body.Title, "Titulo", 200),
                Validation.Optional(body.Description, "Descricao", 4000));
            if (error is not null)
                return Validation.BadRequest(error);
            if (!string.IsNullOrWhiteSpace(body.Priority) && !TicketStatuses.IsValidPriority(body.Priority))
                return Validation.BadRequest("Prioridade invalida. Use low, medium, high ou critical.");
            if (!string.IsNullOrWhiteSpace(body.Status) && !TicketStatuses.IsValidStatus(body.Status))
                return Validation.BadRequest("Status invalido. Use open, in_progress, waiting, resolved ou closed.");

            var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Results.NotFound();

            var actor = AuthHelperExtensions.ActorName(user);
            Guid? analystId = AuthHelper.TryGetAnalystId(user, out var aid) && !AuthHelperExtensions.IsServiceKey(user) ? aid : null;
            var previousStatus = ticket.Status;
            var previousPriority = ticket.Priority;
            var previousAssignee = ticket.AssigneeAnalystId;

            if (!string.IsNullOrWhiteSpace(body.Title))
                ticket.Title = body.Title.Trim();
            if (body.UpdateDescription == true)
                ticket.Description = string.IsNullOrWhiteSpace(body.Description) ? null : body.Description.Trim();

            if (!string.IsNullOrWhiteSpace(body.Priority))
            {
                var p = body.Priority.Trim().ToLowerInvariant();
                if (p != ticket.Priority)
                {
                    ticket.Priority = p;
                    // Prazo recalculado da abertura com a nova prioridade.
                    await SlaService.ApplyDeadlinesAsync(db, ticket, ct);
                    TicketAudit.Add(db, ticket, "priority_changed", actor, analystId, $"{previousPriority} -> {p}");
                }
            }

            if (body.ClientId.HasValue)
            {
                if (body.ClientId.Value == Guid.Empty)
                    return Validation.BadRequest("Cliente invalido.");
                var clientOk = await db.Clients.AnyAsync(c => c.Id == body.ClientId.Value, ct);
                if (!clientOk)
                    return Validation.BadRequest("Cliente invalido.");
                if (ticket.ClientId != body.ClientId.Value)
                {
                    ticket.ClientId = body.ClientId.Value;
                    TicketAudit.Add(db, ticket, "client_changed", actor, analystId, null);
                }
            }

            if (body.DeviceId.HasValue)
            {
                var newDeviceId = body.DeviceId.Value == Guid.Empty ? null : body.DeviceId;
                var deviceError = await ValidateDeviceAsync(db, newDeviceId, ticket.ClientId, ct);
                if (deviceError is not null)
                    return Validation.BadRequest(deviceError);
                if (ticket.DeviceId != newDeviceId)
                {
                    ticket.DeviceId = newDeviceId;
                    TicketAudit.Add(db, ticket, "device_changed", actor, analystId, null);
                }
            }

            if (body.UpdateAssignee == true)
            {
                if (!body.AssigneeAnalystId.HasValue || body.AssigneeAnalystId == Guid.Empty)
                {
                    ticket.AssigneeAnalystId = null;
                }
                else
                {
                    var analystOk = await db.Analysts.AnyAsync(a => a.Id == body.AssigneeAnalystId.Value, ct);
                    if (!analystOk)
                        return Validation.BadRequest("Analista invalido.");
                    ticket.AssigneeAnalystId = body.AssigneeAnalystId;
                }
                if (previousAssignee != ticket.AssigneeAnalystId)
                    TicketAudit.Add(db, ticket, "assigned", actor, analystId,
                        ticket.AssigneeAnalystId is null ? "Responsavel removido." : "Responsavel definido.");
            }

            var closedNow = false;
            if (!string.IsNullOrWhiteSpace(body.Status))
            {
                var s = body.Status.Trim().ToLowerInvariant();
                if (TicketStatuses.IsTerminal(previousStatus) && !TicketStatuses.IsTerminal(s))
                    return Validation.BadRequest("Chamado encerrado nao pode ser reaberto.");
                if (TicketStatuses.IsTerminal(s) && !TicketStatuses.IsTerminal(previousStatus))
                {
                    var block = await TicketCloseValidation.GetBlockingReasonAsync(ticket, db, ct);
                    if (block is not null)
                        return Validation.BadRequest(block);
                    ticket.ResolvedAt = DateTimeOffset.UtcNow;
                    closedNow = true;
                }
                if (s != previousStatus)
                {
                    ticket.Status = s;
                    TicketAudit.Add(db, ticket, s == "closed" ? "closed" : s == "resolved" ? "resolved" : "status_changed",
                        actor, analystId, $"{previousStatus} -> {s}");
                }
            }

            ticket.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            if (closedNow)
                await notifications.TicketClosedAsync(ticket, ct);
            else if (ticket.Status != previousStatus)
                await notifications.TicketUpdatedAsync(ticket,
                    $"O status do chamado mudou para {ticket.Status}.", notifyRequester: true, ct);
            return Results.NoContent();
        });

        admin.MapDelete("/tickets/{id:guid}", async (Guid id, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Results.NotFound();
            db.Tickets.Remove(ticket);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------- Dispositivos ----------

        v1.MapGet("/devices", async (int? page, int? pageSize, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var devices = await db.Devices.AsNoTracking().ToListAsync(ct);
            var alertCounts = (await db.DeviceAlerts.AsNoTracking()
                    .Where(a => !a.IsResolved).Select(a => a.DeviceId).ToListAsync(ct))
                .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var ticketCounts = (await db.Tickets.AsNoTracking()
                    .Where(t => t.DeviceId != null && t.Status != "resolved" && t.Status != "closed")
                    .Select(t => t.DeviceId!.Value).ToListAsync(ct))
                .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var now = DateTimeOffset.UtcNow;
            var list = devices.Select(d => new DeviceListItemDto(
                    d.Id, d.ClientId, d.ClientName, d.Hostname, d.IpAddress, d.MacAddress,
                    d.Username, d.OperatingSystem,
                    d.IsOnline && now - d.LastSeenAt <= OnlineThreshold,
                    alertCounts.GetValueOrDefault(d.Id, 0),
                    ticketCounts.GetValueOrDefault(d.Id, 0),
                    d.LastSeenAt, d.TotalRamMb, d.TotalDiskGb, d.AntivirusSummary,
                    d.CpuSummary, d.GpuSummary, d.LastOsBootAt, d.CpuTempC))
                .OrderBy(d => d.ClientName).ThenBy(d => d.Hostname).ToList();
            return Pagination.Result(list, page, pageSize);
        });

        v1.MapGet("/devices/{id:guid}", async (Guid id, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var d = await db.Devices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (d is null)
                return Results.NotFound();
            var unresolved = await db.DeviceAlerts.AsNoTracking()
                .CountAsync(a => !a.IsResolved && a.DeviceId == id, ct);
            var openTk = await db.Tickets.AsNoTracking()
                .CountAsync(t => t.DeviceId == id && t.Status != "resolved" && t.Status != "closed", ct);
            return Results.Ok(new DeviceDetailDto(
                d.Id, d.ClientId, d.ClientName, d.Hostname, d.IpAddress, d.MacAddress,
                d.Username, d.OperatingSystem,
                d.IsOnline && DateTimeOffset.UtcNow - d.LastSeenAt <= OnlineThreshold,
                unresolved, openTk, d.LastSeenAt, d.TotalRamMb, d.TotalDiskGb,
                d.AntivirusSummary, d.CpuSummary, d.GpuSummary, d.LastOsBootAt, d.CpuTempC,
                d.Notes,
                // Chave do agente mascarada: valor inteiro so na rotacao (Admin).
                SecretTokens.Mask(d.AgentKey),
                d.CreatedAt));
        });

        admin.MapDelete("/devices/{id:guid}", async (Guid id, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var device = await db.Devices.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (device is null)
                return Results.NotFound();
            await db.DeviceAlerts.Where(a => a.DeviceId == id).ExecuteDeleteAsync(ct);
            db.Devices.Remove(device);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        v1.MapPatch("/devices/{id:guid}", async (Guid id, PatchDeviceRequest body, ClaimsPrincipal user, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Optional(body.ClientName, "Nome do cliente", 200),
                Validation.Optional(body.Hostname, "Hostname", 150),
                Validation.Optional(body.Username, "Username", 120),
                Validation.Optional(body.Notes, "Notas", 2000));
            if (error is not null)
                return Validation.BadRequest(error);

            var device = await db.Devices.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (device is null)
                return Results.NotFound();

            if (device.ClientId.HasValue)
            {
                // Vinculo pelo agente so muda com Admin (desvincular/transferir).
                var wantsChange = body.ClearClientId == true ||
                    (body.ClientId.HasValue && body.ClientId.Value != device.ClientId.Value);
                if (wantsChange && !AuthHelperExtensions.IsAdmin(user))
                    return Validation.BadRequest(
                        "Cliente vinculado pelo agente (KEY) so pode ser alterado por Admin.");
                if (wantsChange)
                {
                    if (body.ClearClientId == true)
                        device.ClientId = null;
                    else
                    {
                        var ok = await db.Clients.AnyAsync(c => c.Id == body.ClientId!.Value, ct);
                        if (!ok)
                            return Validation.BadRequest("Cliente invalido.");
                        device.ClientId = body.ClientId;
                    }
                }
            }
            else
            {
                if (body.ClearClientId == true)
                    device.ClientId = null;
                else if (body.ClientId.HasValue)
                {
                    var ok = await db.Clients.AnyAsync(c => c.Id == body.ClientId.Value, ct);
                    if (!ok)
                        return Validation.BadRequest("Cliente invalido.");
                    device.ClientId = body.ClientId;
                }
            }

            if (body.ClientName != null && !string.IsNullOrWhiteSpace(body.ClientName))
                device.ClientName = body.ClientName.Trim();
            if (body.Hostname != null && !string.IsNullOrWhiteSpace(body.Hostname))
                device.Hostname = body.Hostname.Trim();
            if (body.Username != null)
                device.Username = body.Username.Trim();
            if (body.Notes != null)
                device.Notes = string.IsNullOrWhiteSpace(body.Notes) ? null : body.Notes.Trim();

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------- Clientes + funcionarios ----------

        v1.MapGet("/clients", async (int? page, int? pageSize, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var query = db.Clients.AsNoTracking().OrderBy(c => c.Name)
                .Select(c => new ClientListItemDto(c.Id, c.Name, c.PublicCode ?? "", c.Email, c.Phone, c.CreatedAt, c.UpdatedAt));
            return await Pagination.ResultAsync(query, page, pageSize, ct);
        });

        v1.MapGet("/clients/{id:guid}", async (Guid id, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
            if (client is null)
                return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var tickets = await db.Tickets.AsNoTracking()
                .Where(t => t.ClientId == id)
                .OrderByDescending(t => t.UpdatedAt)
                .Select(t => new TicketListItemDto(
                    t.Id, t.Title, t.ClientProvidedDescription, t.Status, t.Priority, t.ClientId,
                    t.Client != null ? t.Client.Name : null, t.AssigneeAnalystId,
                    t.AssigneeAnalyst != null ? t.AssigneeAnalyst.Name : null,
                    t.DeviceId, t.CreatedAt, t.UpdatedAt,
                    t.FirstResponseAt, t.ResolvedAt, t.SlaFirstResponseDueAt, t.SlaResolutionDueAt,
                    t.Status != "resolved" && t.Status != "closed" &&
                        ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt < now) ||
                         (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt < now)),
                    false))
                .ToListAsync(ct);
            var employees = await db.ClientEmployees.AsNoTracking()
                .Where(e => e.ClientId == id)
                .OrderByDescending(e => e.IsPrimary).ThenBy(e => e.Name)
                .Select(e => new ClientEmployeeDto(e.Id, e.Name, e.Department, e.Role, e.Email, e.Phone, e.IsPrimary, e.CreatedAt, e.UpdatedAt))
                .ToListAsync(ct);
            return Results.Ok(new ClientDetailDto(
                client.Id, client.Name, client.PublicCode ?? "", client.Email, client.Phone,
                client.CreatedAt, client.UpdatedAt, tickets, employees));
        });

        v1.MapPost("/clients", async (CreateClientRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Required(body.Name, "Nome", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);

            var tenant = tenantContext.TenantId
                ?? throw new InvalidOperationException("Tenant nao resolvido.");
            var now = DateTimeOffset.UtcNow;
            var client = new Client
            {
                TenantId = tenant,
                Name = body.Name.Trim(),
                PublicCode = await ClientPublicCodeHelper.GenerateUniqueAsync(db, tenant, ct),
                Email = string.IsNullOrWhiteSpace(body.Email) ? null : body.Email.Trim(),
                Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim(),
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Clients.Add(client);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/clients/{client.Id}", new { client.Id, publicCode = client.PublicCode });
        });

        v1.MapPatch("/clients/{id:guid}", async (Guid id, PatchClientRequest body, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Optional(body.Name, "Nome", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (client is null)
                return Results.NotFound();
            if (!string.IsNullOrWhiteSpace(body.Name))
                client.Name = body.Name.Trim();
            if (body.Email is not null)
                client.Email = string.IsNullOrWhiteSpace(body.Email) ? null : body.Email.Trim();
            if (body.Phone is not null)
                client.Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim();
            client.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapDelete("/clients/{id:guid}", async (Guid id, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (client is null)
                return Results.NotFound();
            var ticketCount = await db.Tickets.CountAsync(t => t.ClientId == id, ct);
            if (ticketCount > 0)
                return Validation.Conflict(
                    $"Cliente possui {ticketCount} chamado(s) e nao pode ser excluido. Encerre/transfira os chamados antes.");
            db.Clients.Remove(client);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        v1.MapPost("/clients/{clientId:guid}/employees", async (Guid clientId, CreateClientEmployeeRequest body, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Required(body.Name, "Nome do funcionario", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Department, "Setor", 120),
                Validation.Optional(body.Role, "Cargo", 120),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct);
            if (client is null)
                return Results.NotFound(new { error = "Cliente nao encontrado." });

            var now = DateTimeOffset.UtcNow;
            var employee = new ClientEmployee
            {
                TenantId = client.TenantId,
                ClientId = clientId,
                Name = body.Name.Trim(),
                Department = string.IsNullOrWhiteSpace(body.Department) ? null : body.Department.Trim(),
                Role = string.IsNullOrWhiteSpace(body.Role) ? null : body.Role.Trim(),
                Email = string.IsNullOrWhiteSpace(body.Email) ? null : body.Email.Trim(),
                Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim(),
                IsPrimary = body.IsPrimary == true,
                CreatedAt = now,
                UpdatedAt = now
            };
            if (employee.IsPrimary)
            {
                var currentPrimary = await db.ClientEmployees
                    .Where(e => e.ClientId == clientId && e.IsPrimary).ToListAsync(ct);
                foreach (var item in currentPrimary)
                {
                    item.IsPrimary = false;
                    item.UpdatedAt = now;
                }
            }
            db.ClientEmployees.Add(employee);
            client.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/clients/{clientId}/employees/{employee.Id}", new { employee.Id });
        });

        v1.MapPatch("/clients/{clientId:guid}/employees/{employeeId:guid}", async (Guid clientId, Guid employeeId, PatchClientEmployeeRequest body, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Optional(body.Name, "Nome do funcionario", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Department, "Setor", 120),
                Validation.Optional(body.Role, "Cargo", 120),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);
            var employee = await db.ClientEmployees
                .FirstOrDefaultAsync(e => e.Id == employeeId && e.ClientId == clientId, ct);
            if (employee is null)
                return Results.NotFound(new { error = "Funcionario nao encontrado." });
            if (body.Name is not null)
            {
                if (string.IsNullOrWhiteSpace(body.Name))
                    return Validation.BadRequest("Nome do funcionario obrigatorio.");
                employee.Name = body.Name.Trim();
            }
            if (body.Department is not null)
                employee.Department = string.IsNullOrWhiteSpace(body.Department) ? null : body.Department.Trim();
            if (body.Role is not null)
                employee.Role = string.IsNullOrWhiteSpace(body.Role) ? null : body.Role.Trim();
            if (body.Email is not null)
                employee.Email = string.IsNullOrWhiteSpace(body.Email) ? null : body.Email.Trim();
            if (body.Phone is not null)
                employee.Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim();

            var now = DateTimeOffset.UtcNow;
            if (body.IsPrimary.HasValue)
            {
                employee.IsPrimary = body.IsPrimary.Value;
                if (employee.IsPrimary)
                {
                    var others = await db.ClientEmployees
                        .Where(e => e.ClientId == clientId && e.Id != employeeId && e.IsPrimary)
                        .ToListAsync(ct);
                    foreach (var other in others)
                    {
                        other.IsPrimary = false;
                        other.UpdatedAt = now;
                    }
                }
            }
            employee.UpdatedAt = now;
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct);
            if (client is not null)
                client.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapDelete("/clients/{clientId:guid}/employees/{employeeId:guid}", async (Guid clientId, Guid employeeId, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var employee = await db.ClientEmployees
                .FirstOrDefaultAsync(e => e.Id == employeeId && e.ClientId == clientId, ct);
            if (employee is null)
                return Results.NotFound();
            db.ClientEmployees.Remove(employee);
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct);
            if (client is not null)
                client.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------- Analistas (gestao so Admin) ----------

        v1.MapGet("/analysts", async (int? page, int? pageSize, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var query = db.Analysts.AsNoTracking().OrderBy(a => a.Name)
                .Select(a => new AnalystListItemDto(
                    a.Id, a.Name, a.Email, a.Phone, a.IsMaster, a.MustChangePassword,
                    a.LastLoginAt, a.CreatedAt, a.UpdatedAt,
                    a.IsMaster || a.Role == AnalystRoles.Admin ? AnalystRoles.Admin : AnalystRoles.Analista));
            return await Pagination.ResultAsync(query, page, pageSize, ct);
        });

        admin.MapPost("/analysts", async (CreateAnalystRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Required(body.Name, "Nome", 200),
                Validation.Email(body.Email),
                Validation.Password(body.Password),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);

            var tenant = tenantContext.TenantId ?? Tenant.DefaultId;
            var email = body.Email.Trim().ToLowerInvariant();
            var exists = await db.Analysts.AnyAsync(a => a.Email.ToLower() == email, ct);
            if (exists)
                return Validation.Conflict("E-mail ja cadastrado nesta empresa.");

            var now = DateTimeOffset.UtcNow;
            var analyst = new Analyst
            {
                TenantId = tenant,
                Name = body.Name.Trim(),
                Email = body.Email.Trim(),
                Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim(),
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.Password.Trim()),
                MustChangePassword = body.MustChangePasswordOnNextLogin == true,
                IsMaster = false,
                Role = AnalystRoles.Analista,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Analysts.Add(analyst);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/analysts/{analyst.Id}", new { analyst.Id });
        });

        admin.MapPatch("/analysts/{id:guid}", async (Guid id, PatchAnalystRequest body, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Optional(body.Name, "Nome", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Phone, "Telefone", 50),
                string.IsNullOrWhiteSpace(body.Password) ? null : Validation.Password(body.Password),
                string.IsNullOrWhiteSpace(body.Role) || AnalystRoles.IsValid(body.Role)
                    ? null : "Papel invalido. Use Admin ou Analista.");
            if (error is not null)
                return Validation.BadRequest(error);

            var analyst = await db.Analysts.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (analyst is null)
                return Results.NotFound();
            if (!string.IsNullOrWhiteSpace(body.Name))
                analyst.Name = body.Name.Trim();
            if (!string.IsNullOrWhiteSpace(body.Email))
            {
                var email = body.Email.Trim().ToLowerInvariant();
                var taken = await db.Analysts.AnyAsync(a => a.Id != id && a.Email.ToLower() == email, ct);
                if (taken)
                    return Validation.Conflict("E-mail ja cadastrado nesta empresa.");
                analyst.Email = body.Email.Trim();
            }
            if (!string.IsNullOrWhiteSpace(body.Password))
            {
                analyst.PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.Password.Trim());
                analyst.MustChangePassword = false;
            }
            if (body.MustChangePassword.HasValue)
                analyst.MustChangePassword = body.MustChangePassword.Value;
            if (body.Phone is not null)
                analyst.Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim();
            if (!string.IsNullOrWhiteSpace(body.Role))
            {
                if (analyst.IsMaster && !string.Equals(body.Role, AnalystRoles.Admin, StringComparison.OrdinalIgnoreCase))
                    return Validation.BadRequest("O usuario master nao pode perder o papel Admin.");
                analyst.Role = string.Equals(body.Role, AnalystRoles.Admin, StringComparison.OrdinalIgnoreCase)
                    ? AnalystRoles.Admin : AnalystRoles.Analista;
            }
            analyst.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapDelete("/analysts/{id:guid}", async (Guid id, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var analyst = await db.Analysts.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (analyst is null)
                return Results.NotFound();
            if (analyst.IsMaster)
                return Validation.BadRequest("Nao e possivel excluir o usuario master.");
            db.Analysts.Remove(analyst);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>DeviceId precisa existir no tenant e pertencer ao cliente do chamado.</summary>
    private static async Task<string?> ValidateDeviceAsync(
        VisoHelpDbContext db, Guid? deviceId, Guid? clientId, CancellationToken ct)
    {
        if (deviceId is null || deviceId == Guid.Empty)
            return null;
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId.Value, ct);
        if (device is null)
            return "Dispositivo invalido.";
        if (clientId.HasValue && device.ClientId.HasValue && device.ClientId.Value != clientId.Value)
            return "Dispositivo pertence a outro cliente.";
        return null;
    }
}
