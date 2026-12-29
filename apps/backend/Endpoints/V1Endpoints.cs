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

        // Autenticado: JWT de analista OU chave de serviço (escopo operacional).
        var v1 = app.MapGroup("/api/v1").RequireAuthorization().RequireRateLimiting("api");
        // AdminOnly: excluir, gerir analistas/tenant/chaves (chave de serviço nao passa).
        var admin = v1.MapGroup(string.Empty).RequireAuthorization("AdminOnly");
        v1.MapAccountEndpoints();
        v1.MapAdminEndpoints(admin);

        v1.MapGet("/dashboard/overview", async (VisoHelpDbContext db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var since = now - OnlineThreshold;
            var devices = await db.Devices.CountAsync(d => d.AdoptionStatus == "active", ct);
            var pendingDevices = await db.Devices.CountAsync(d => d.AdoptionStatus == "pending", ct);
            // Online de verdade: ultimo contato recente, nao a flag eterna.
            var online = await db.Devices.CountAsync(
                d => d.AdoptionStatus == "active" && d.IsOnline && d.LastSeenAt >= since, ct);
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
                pendingDevices,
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
            var duplicateClientNames = nameMap.Values.GroupBy(n => n).Where(g => g.Count() > 1)
                .Select(g => g.Key).ToHashSet();
            var byClient = clientGroups.Select(x =>
            {
                var name = x.ClientId == null ? "Sem cliente" : nameMap.GetValueOrDefault(x.ClientId.Value, "Desconhecido");
                if (x.ClientId is { } cid && duplicateClientNames.Contains(name))
                    name = $"{name} ({cid.ToString()[..8]})";
                return new { key = name, count = x.Count };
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
                key = x.AnalystId == null ? "Sem responsável" : analystNames.GetValueOrDefault(x.AnalystId.Value, "Desconhecido"),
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
                // Tempo de relógio (não horário comercial): não comparar direto com o SLA.
                avgResolutionNote = "tempo de relógio entre abertura e última resolução",
                timeZone = tz.Id
            });
        });

        // ---------- Chamados ----------

        v1.MapGet("/tickets", async (int? page, int? pageSize, string? status, string? priority,
            string? search, Guid? clientId, Guid? assigneeAnalystId, HttpContext http,
            VisoHelpDbContext db, CancellationToken ct) =>
        {
            if (Pagination.RejectUnknownQuery(http, "page", "pageSize", "status", "priority", "search", "clientId", "assigneeAnalystId") is { } bad)
                return bad;
            if (!string.IsNullOrWhiteSpace(status) && !TicketStatuses.IsValidStatus(status))
                return Validation.BadRequest("Status inválido. Use open, in_progress, waiting, resolved ou closed.");
            if (!string.IsNullOrWhiteSpace(priority) && !TicketStatuses.IsValidPriority(priority))
                return Validation.BadRequest("Prioridade inválida. Use low, medium, high ou critical.");
            var now = DateTimeOffset.UtcNow;
            var riskLimit = now.AddHours(2);
            IQueryable<Ticket> filtered = db.Tickets.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(status))
                filtered = filtered.Where(t => t.Status == status.Trim().ToLowerInvariant());
            if (!string.IsNullOrWhiteSpace(priority))
                filtered = filtered.Where(t => t.Priority == priority.Trim().ToLowerInvariant());
            if (clientId.HasValue)
                filtered = filtered.Where(t => t.ClientId == clientId.Value);
            if (assigneeAnalystId.HasValue)
                filtered = filtered.Where(t => t.AssigneeAnalystId == assigneeAnalystId.Value);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                var protocolTerm = term.TrimStart('#');
                var protocolNumber = long.TryParse(protocolTerm, out var pn) ? pn : -1L;
                filtered = filtered.Where(t => t.Title.ToLower().Contains(term) ||
                    (protocolNumber > 0 && t.ProtocolNumber == protocolNumber) ||
                    (t.RequesterName != null && t.RequesterName.ToLower().Contains(term)) ||
                    (t.RequesterEmail != null && t.RequesterEmail.ToLower().Contains(term)));
            }
            var query = filtered
                .OrderByDescending(t => t.UpdatedAt).ThenByDescending(t => t.Id)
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
                    t.Status != "resolved" && t.Status != "closed" &&
                        ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt >= now && t.SlaFirstResponseDueAt <= riskLimit) ||
                         (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt >= now && t.SlaResolutionDueAt <= riskLimit)),
                    t.ProtocolNumber > 0 ? "#" + t.ProtocolNumber : null));
            return await Pagination.ResultAsync(query, page, pageSize, http, ct);
        });

        v1.MapGet("/tickets/{id:guid}", async (Guid id, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var ticket = await db.Tickets.AsNoTracking()
                .Include(t => t.Client)
                .Include(t => t.AssigneeAnalyst)
                .FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Validation.NotFound("Chamado não encontrado.");

            var comments = await db.TicketComments.AsNoTracking()
                .Where(c => c.TicketId == id)
                .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
                .Take(500)
                .Select(c => new TicketCommentItemDto(
                    c.Id, c.Body, c.IsInternalOnly, c.AuthorName, c.IsFromClient, c.AuthorAnalystId, c.CreatedAt))
                .ToListAsync(ct);
            var events = await db.TicketEvents.AsNoTracking()
                .Where(e => e.TicketId == id)
                .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
                .Take(500)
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
                events,
                ticket.ProtocolNumber > 0 ? TicketProtocol.Format(ticket.ProtocolNumber) : null,
                ticket.RequesterEmployeeId));
        });

        v1.MapGet("/tickets/{id:guid}/events", async (Guid id, int? page, int? pageSize, HttpContext http, VisoHelpDbContext db, CancellationToken ct) =>
        {
            if (Pagination.RejectUnknownQuery(http, "page", "pageSize") is { } bad) return bad;
            if (!await db.Tickets.AnyAsync(t => t.Id == id, ct))
                return Validation.NotFound("Chamado não encontrado.");
            var query = db.TicketEvents.AsNoTracking()
                .Where(e => e.TicketId == id)
                .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
                .Select(e => new TicketEventDto(e.Id, e.Type, e.ActorName, e.Details, e.CreatedAt));
            return await Pagination.ResultAsync(query, page, pageSize, http, ct);
        });

        v1.MapPost("/tickets/{id:guid}/comments", async (
            Guid id, CreateTicketCommentRequest body, ClaimsPrincipal user,
            VisoHelpDbContext db, TicketNotifications notifications, CancellationToken ct) =>
        {
            var error = Validation.Required(body.Body, "Comentário", 4000);
            if (error is not null)
                return Validation.BadRequest(error);

            var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Validation.NotFound("Chamado não encontrado.");
            if (TicketStatuses.IsTerminal(ticket.Status))
                return Validation.BadRequest("Chamado encerrado; não é possível adicionar comentários.");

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
            var actorType = AuthHelperExtensions.ActorType(user);
            TicketAudit.Add(db, ticket, "comment_added", actor, analystId,
                body.IsInternalOnly ? "Nota interna adicionada." : "Comentário público adicionado.", actorType);
            // Resposta via chave de serviço (automação) não cumpre SLA de primeira resposta humana.
            if (!body.IsInternalOnly && ticket.FirstResponseAt is null && !AuthHelperExtensions.IsServiceKey(user))
            {
                ticket.FirstResponseAt = now;
                TicketAudit.Add(db, ticket, "first_response", actor, analystId, "Primeira resposta ao cliente.", actorType);
            }
            await db.SaveChangesAsync(ct);
            if (!body.IsInternalOnly)
                await notifications.TicketUpdatedAsync(ticket,
                    AuthHelperExtensions.IsServiceKey(user)
                        ? "Houve uma atualização no seu chamado."
                        : "Nossa equipe respondeu no seu chamado.", notifyRequester: true, ct,
                    commentBody: comment.Body);
            return Results.Created($"/api/v1/tickets/{id}", new { comment.Id });
        });

        v1.MapPost("/tickets", async (
            CreateTicketRequest body, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db,
            TenantContext tenantContext, TicketNotifications notifications, CancellationToken ct) =>
        {
            var internalNotes = body.InternalNotes ?? body.Description;
            var error = Validation.First(
                Validation.Required(body.Title, "Título", 200),
                Validation.Optional(body.ClientMessage, "Mensagem do cliente", 4000),
                Validation.Optional(internalNotes, "Notas internas", 4000),
                Validation.Optional(body.RequesterName, "Nome do solicitante", 200),
                string.IsNullOrWhiteSpace(body.RequesterEmail) ? null : Validation.Email(body.RequesterEmail, "E-mail do solicitante"),
                Validation.Optional(body.RequesterPhone, "Telefone do solicitante", 50),
                Validation.Optional(body.RequesterDepartment, "Setor do solicitante", 120),
                Validation.Optional(body.RequesterRole, "Cargo do solicitante", 120));
            if (error is not null)
                return Validation.BadRequest(error);
            if (body.ClientId is null || body.ClientId == Guid.Empty)
                return Validation.BadRequest("Solicitante (cliente) obrigatório.");
            if (!string.IsNullOrWhiteSpace(body.Priority) && !TicketStatuses.IsValidPriority(body.Priority))
                return Validation.BadRequest("Prioridade inválida. Use low, medium, high ou critical.");

            var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant não resolvido.");
            var idempotencyKey = http.Request.Headers["Idempotency-Key"].ToString().Trim();
            var idemScope = $"POST /tickets:{tenantId}";
            if (idempotencyKey.Length > 0)
            {
                var existing = await db.IdempotencyRecords.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Scope == idemScope && r.Key == idempotencyKey, ct);
                if (existing is not null)
                {
                    var existingProtocol = await db.Tickets.AsNoTracking()
                        .Where(t => t.Id == existing.ResourceId)
                        .Select(t => t.ProtocolNumber).FirstOrDefaultAsync(ct);
                    return Results.Created($"/api/v1/tickets/{existing.ResourceId}",
                        new { id = existing.ResourceId, protocol = TicketProtocol.Format(existingProtocol) });
                }
            }

            var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == body.ClientId.Value, ct);
            if (client is null)
                return Validation.BadRequest("Cliente inválido.");
            var deviceError = await ValidateDeviceAsync(db, body.DeviceId, client.Id, ct);
            if (deviceError is not null)
                return Validation.BadRequest(deviceError);
            if (body.AssigneeAnalystId is { } assigneeId &&
                (assigneeId == Guid.Empty || !await db.Analysts.AnyAsync(a => a.Id == assigneeId, ct)))
                return Validation.BadRequest("Analista responsável inválido.");
            ClientEmployee? requesterEmployee = null;
            if (body.RequesterEmployeeId is { } employeeId)
            {
                requesterEmployee = await db.ClientEmployees.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == employeeId && e.ClientId == client.Id, ct);
                if (requesterEmployee is null)
                    return Validation.BadRequest("Funcionário solicitante inválido para este cliente.");
            }

            var now = DateTimeOffset.UtcNow;
            var ticket = new Ticket
            {
                TenantId = tenantId,
                Title = body.Title.Trim(),
                ClientProvidedDescription = string.IsNullOrWhiteSpace(body.ClientMessage) ? null : body.ClientMessage.Trim(),
                Description = string.IsNullOrWhiteSpace(internalNotes) ? null : internalNotes.Trim(),
                Priority = string.IsNullOrWhiteSpace(body.Priority) ? "medium" : body.Priority.Trim().ToLowerInvariant(),
                Status = "open",
                ClientId = client.Id,
                DeviceId = body.DeviceId == Guid.Empty ? null : body.DeviceId,
                AssigneeAnalystId = body.AssigneeAnalystId,
                // Funcionário escolhido manda nos dados; senão, o digitado no painel.
                RequesterEmployeeId = requesterEmployee?.Id,
                RequesterName = requesterEmployee?.Name ?? NullIfBlank(body.RequesterName),
                RequesterEmail = requesterEmployee?.Email ?? NullIfBlank(body.RequesterEmail),
                RequesterPhone = requesterEmployee?.Phone ?? NullIfBlank(body.RequesterPhone),
                RequesterDepartment = requesterEmployee?.Department ?? NullIfBlank(body.RequesterDepartment),
                RequesterRole = requesterEmployee?.Role ?? NullIfBlank(body.RequesterRole),
                CreatedAt = now,
                UpdatedAt = now
            };
            await SlaService.ApplyDeadlinesAsync(db, ticket, ct);
            await using var protocolTx = await TicketProtocol.AssignAsync(db, ticket, ct);
            db.Tickets.Add(ticket);
            TicketAudit.Add(db, ticket, "created", AuthHelperExtensions.ActorName(user),
                AuthHelper.TryGetAnalystId(user, out var aid) && !AuthHelperExtensions.IsServiceKey(user) ? aid : null,
                "Chamado criado no painel.", AuthHelperExtensions.ActorType(user));
            if (idempotencyKey.Length > 0)
                db.IdempotencyRecords.Add(new IdempotencyRecord
                {
                    TenantId = tenantId, Scope = idemScope, Key = idempotencyKey,
                    RequestHash = SecretTokens.Hash(body.Title + body.ClientId),
                    ResourceId = ticket.Id, CreatedAt = now
                });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) when (idempotencyKey.Length > 0)
            {
                var existing = await db.IdempotencyRecords.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Scope == idemScope && r.Key == idempotencyKey, ct);
                if (existing is not null)
                    return Results.Created($"/api/v1/tickets/{existing.ResourceId}", new { id = existing.ResourceId });
                throw;
            }
            if (protocolTx is not null)
                await protocolTx.CommitAsync(ct);
            await notifications.TicketCreatedAsync(ticket, ct);
            return Results.Created($"/api/v1/tickets/{ticket.Id}",
                new { ticket.Id, protocol = TicketProtocol.Format(ticket.ProtocolNumber) });
        });

        v1.MapPatch("/tickets/{id:guid}", async (
            Guid id, PatchTicketRequest body, ClaimsPrincipal user, VisoHelpDbContext db,
            TicketNotifications notifications, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.PresentNotEmpty(body.Title, "Título", 200),
                Validation.Optional(body.Description, "Descrição", 4000));
            if (error is not null)
                return Validation.BadRequest(error);
            if (body.Priority is not null && !TicketStatuses.IsValidPriority(body.Priority))
                return Validation.BadRequest("Prioridade inválida. Use low, medium, high ou critical.");
            if (body.Status is not null && !TicketStatuses.IsValidStatus(body.Status))
                return Validation.BadRequest("Status inválido. Use open, in_progress, waiting, resolved ou closed.");

            var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Validation.NotFound("Chamado não encontrado.");

            var actor = AuthHelperExtensions.ActorName(user);
            var actorType = AuthHelperExtensions.ActorType(user);
            Guid? analystId = AuthHelper.TryGetAnalystId(user, out var aid) && !AuthHelperExtensions.IsServiceKey(user) ? aid : null;
            var previousStatus = ticket.Status;
            var previousPriority = ticket.Priority;
            var previousAssignee = ticket.AssigneeAnalystId;

            // Chamado terminal é somente leitura, exceto resolved -> closed.
            var wantsOtherChanges = body.Title is not null || body.Description is not null ||
                body.UpdateDescription == true || body.Priority is not null ||
                body.ClientId.HasValue || body.ClearClientId == true ||
                body.DeviceId.HasValue || body.ClearDeviceId == true ||
                body.AssigneeAnalystId.HasValue || body.UpdateAssignee == true;
            if (TicketStatuses.IsTerminal(previousStatus))
            {
                var onlyClose = !wantsOtherChanges &&
                    string.Equals(body.Status?.Trim(), "closed", StringComparison.OrdinalIgnoreCase) &&
                    previousStatus == "resolved";
                if (!onlyClose)
                    return Validation.BadRequest("Chamado encerrado é somente leitura (só resolved → closed é aceito).");
            }

            if (!string.IsNullOrWhiteSpace(body.Title))
                ticket.Title = body.Title.Trim();
            // Descrição presente aplica mesmo sem updateDescription (antes era descartada).
            if (body.UpdateDescription == true || body.Description is not null)
                ticket.Description = string.IsNullOrWhiteSpace(body.Description) ? null : body.Description.Trim();

            if (!string.IsNullOrWhiteSpace(body.Priority))
            {
                var p = body.Priority.Trim().ToLowerInvariant();
                if (p != ticket.Priority)
                {
                    ticket.Priority = p;
                    await SlaService.ApplyDeadlinesAsync(db, ticket, ct); // rearma alertas se o prazo mudou
                    TicketAudit.Add(db, ticket, "priority_changed", actor, analystId, $"{previousPriority} -> {p}", actorType);
                }
            }

            if (body.ClearClientId == true)
            {
                if (ticket.ClientId is not null)
                {
                    ticket.ClientId = null;
                    ticket.DeviceId = null;
                    TicketAudit.Add(db, ticket, "client_changed", actor, analystId, "Cliente removido.", actorType);
                }
            }
            else if (body.ClientId.HasValue)
            {
                if (body.ClientId.Value == Guid.Empty)
                    return Validation.BadRequest("Cliente inválido (use clearClientId para remover).");
                var clientOk = await db.Clients.AnyAsync(c => c.Id == body.ClientId.Value, ct);
                if (!clientOk)
                    return Validation.BadRequest("Cliente inválido.");
                if (ticket.ClientId != body.ClientId.Value)
                {
                    ticket.ClientId = body.ClientId.Value;
                    TicketAudit.Add(db, ticket, "client_changed", actor, analystId, null, actorType);
                    // Dispositivo precisa pertencer ao novo cliente.
                    if (ticket.DeviceId is not null)
                    {
                        var deviceError = await ValidateDeviceAsync(db, ticket.DeviceId, ticket.ClientId, ct);
                        if (deviceError is not null)
                            ticket.DeviceId = null;
                    }
                }
            }

            if (body.ClearDeviceId == true)
            {
                if (ticket.DeviceId is not null)
                {
                    ticket.DeviceId = null;
                    TicketAudit.Add(db, ticket, "device_changed", actor, analystId, "Dispositivo removido.", actorType);
                }
            }
            else if (body.DeviceId.HasValue)
            {
                if (body.DeviceId.Value == Guid.Empty)
                    return Validation.BadRequest("Dispositivo inválido (use clearDeviceId para remover).");
                var deviceError = await ValidateDeviceAsync(db, body.DeviceId, ticket.ClientId, ct);
                if (deviceError is not null)
                    return Validation.BadRequest(deviceError);
                if (ticket.DeviceId != body.DeviceId)
                {
                    ticket.DeviceId = body.DeviceId;
                    TicketAudit.Add(db, ticket, "device_changed", actor, analystId, null, actorType);
                }
            }

            // Assignee presente aplica mesmo sem updateAssignee; inexistente = 400 (nunca silêncio).
            if (body.UpdateAssignee == true || body.AssigneeAnalystId.HasValue)
            {
                if (!body.AssigneeAnalystId.HasValue || body.AssigneeAnalystId == Guid.Empty)
                {
                    if (body.UpdateAssignee == true)
                        ticket.AssigneeAnalystId = null;
                    else
                        return Validation.BadRequest("Analista inválido (use updateAssignee=true com assigneeAnalystId nulo para remover).");
                }
                else
                {
                    var analystOk = await db.Analysts.AnyAsync(a => a.Id == body.AssigneeAnalystId.Value, ct);
                    if (!analystOk)
                        return Validation.BadRequest("Analista inválido.");
                    ticket.AssigneeAnalystId = body.AssigneeAnalystId;
                }
                if (previousAssignee != ticket.AssigneeAnalystId)
                    TicketAudit.Add(db, ticket, "assigned", actor, analystId,
                        ticket.AssigneeAnalystId is null ? "Responsável removido." : "Responsável definido.", actorType);
            }

            var closedNow = false;
            if (!string.IsNullOrWhiteSpace(body.Status))
            {
                var s = body.Status.Trim().ToLowerInvariant();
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
                        actor, analystId, $"{previousStatus} -> {s}", actorType);
                }
            }

            ticket.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            if (closedNow)
                await notifications.TicketClosedAsync(ticket, ct);
            else if (ticket.Status != previousStatus)
                await notifications.TicketUpdatedAsync(ticket,
                    $"O status do chamado mudou para {TicketNotifications.StatusPt(ticket.Status)}.", notifyRequester: true, ct);
            return Results.NoContent();
        });


        v1.MapPost("/tickets/{id:guid}/reopen", async (
            Guid id, ClaimsPrincipal user, VisoHelpDbContext db,
            TicketNotifications notifications, CancellationToken ct) =>
        {
            var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Validation.NotFound("Chamado não encontrado.");
            Guid? analystId = AuthHelper.TryGetAnalystId(user, out var aid) && !AuthHelperExtensions.IsServiceKey(user)
                ? aid : null;
            var error = await TicketReopen.ApplyAsync(db, ticket,
                AuthHelperExtensions.ActorName(user), analystId,
                AuthHelperExtensions.ActorType(user), DateTimeOffset.UtcNow, ct);
            if (error is not null)
                return Validation.BadRequest(error);
            await db.SaveChangesAsync(ct);
            await notifications.TicketUpdatedAsync(ticket,
                "Seu chamado foi reaberto e voltou para a fila da equipe.", notifyRequester: true, ct);
            return Results.NoContent();
        });

        // Ranking gamificado: resolvidos no período por responsável, tempo
        // médio de resolução e % dentro do SLA de resolução.
        v1.MapGet("/reports/analyst-ranking", async (
            string? period, HttpContext http, VisoHelpDbContext db, CancellationToken ct) =>
        {
            if (Pagination.RejectUnknownQuery(http, "period") is { } bad)
                return bad;
            var days = (period ?? "30d").Trim().ToLowerInvariant() switch
            {
                "7d" => 7,
                "30d" => 30,
                "90d" => 90,
                _ => -1
            };
            if (days < 0)
                return Validation.BadRequest("Período inválido. Use 7d, 30d ou 90d.");
            var to = DateTimeOffset.UtcNow;
            var from = to.AddDays(-days);
            var resolved = await db.Tickets.AsNoTracking()
                .Where(t => t.ResolvedAt != null && t.ResolvedAt >= from && t.ResolvedAt <= to &&
                            t.AssigneeAnalystId != null)
                .Select(t => new
                {
                    t.AssigneeAnalystId, t.CreatedAt, t.ResolvedAt, t.SlaResolutionDueAt, t.FirstResponseAt
                })
                .ToListAsync(ct);
            var analysts = await db.Analysts.AsNoTracking()
                .Select(a => new { a.Id, a.Name }).ToListAsync(ct);
            var items = analysts.Select(a =>
            {
                var mine = resolved.Where(t => t.AssigneeAnalystId == a.Id).ToList();
                var withSla = mine.Where(t => t.SlaResolutionDueAt != null).ToList();
                return new AnalystRankingItemDto(
                    a.Id, a.Name, mine.Count,
                    mine.Count == 0 ? null
                        : Math.Round(mine.Average(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalMinutes), 1),
                    withSla.Count == 0 ? null
                        : Math.Round(100.0 * withSla.Count(t => t.ResolvedAt!.Value <= t.SlaResolutionDueAt!.Value) / withSla.Count, 1),
                    mine.Count(t => t.FirstResponseAt != null));
            })
            .OrderByDescending(i => i.ResolvedCount)
            .ThenBy(i => i.AvgResolutionMinutes ?? double.MaxValue)
            .ThenBy(i => i.AnalystName)
            .ToList();
            return Results.Ok(new AnalystRankingDto($"{days}d", from, to, items));
        });

        admin.MapDelete("/tickets/{id:guid}", async (Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket is null)
                return Validation.NotFound("Chamado não encontrado.");
            // Auditoria administrativa sobrevive à exclusão do chamado.
            AdminAudit.Add(db, ticket.TenantId, user, "ticket_deleted", "ticket", ticket.Id.ToString(),
                ticket.Title, http.Connection.RemoteIpAddress?.ToString());
            db.Tickets.Remove(ticket);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Validation.Conflict("Chamado em uso por outro registro; tente novamente."); }
            return Results.NoContent();
        });

        // ---------- Dispositivos ----------

        v1.MapGet("/devices", async (int? page, int? pageSize, string? search, Guid? clientId,
            HttpContext http, ClaimsPrincipal user, VisoHelpDbContext db, CancellationToken ct) =>
        {
            if (Pagination.RejectUnknownQuery(http, "page", "pageSize", "search", "clientId") is { } bad)
                return bad;
            var isAdmin = AuthHelperExtensions.IsAdmin(user);
            IQueryable<Device> filtered = db.Devices.AsNoTracking();
            if (clientId.HasValue)
                filtered = filtered.Where(d => d.ClientId == clientId.Value);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(d => d.Hostname.ToLower().Contains(term) ||
                    d.ClientName.ToLower().Contains(term) || d.Username.ToLower().Contains(term));
            }
            var total = await filtered.CountAsync(ct);
            http.Response.Headers["X-Total-Count"] = total.ToString();
            var (p, size) = Pagination.Requested(page, pageSize)
                ? Pagination.Normalize(page, pageSize)
                : (1, Pagination.DefaultCap);
            var devices = await filtered
                .OrderBy(d => d.ClientName).ThenBy(d => d.Hostname).ThenBy(d => d.Id)
                .Skip((int)Math.Min((long)(p - 1) * size, int.MaxValue - size)).Take(size)
                .ToListAsync(ct);
            if (!Pagination.Requested(page, pageSize) && total > devices.Count)
                http.Response.Headers["X-Truncated"] = "true";
            var ids = devices.Select(d => d.Id).ToList();
            var alertCounts = ids.Count == 0 ? new Dictionary<Guid, int>()
                : await db.DeviceAlerts.AsNoTracking()
                    .Where(a => !a.IsResolved && ids.Contains(a.DeviceId))
                    .GroupBy(a => a.DeviceId)
                    .Select(g => new { g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
            var ticketCounts = ids.Count == 0 ? new Dictionary<Guid, int>()
                : await db.Tickets.AsNoTracking()
                    .Where(x => x.DeviceId != null && ids.Contains(x.DeviceId.Value) &&
                                x.Status != "resolved" && x.Status != "closed")
                    .GroupBy(x => x.DeviceId!.Value)
                    .Select(g => new { g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
            var now = DateTimeOffset.UtcNow;
            var list = devices.Select(d => new DeviceListItemDto(
                    d.Id, d.ClientId, d.ClientName, d.Hostname, d.IpAddress,
                    isAdmin ? d.MacAddress : SecretTokens.Mask(d.MacAddress),
                    d.Username, d.OperatingSystem,
                    d.IsOnline && now - d.LastSeenAt <= OnlineThreshold,
                    alertCounts.GetValueOrDefault(d.Id, 0),
                    ticketCounts.GetValueOrDefault(d.Id, 0),
                    d.LastSeenAt, d.TotalRamMb, d.TotalDiskGb, d.AntivirusSummary,
                    d.CpuSummary, d.GpuSummary, d.LastOsBootAt, d.CpuTempC, d.AgentVersion,
                    d.FreeDiskGb, d.DiskSummary, d.AdoptionStatus, d.PossibleDuplicateOfDeviceId)).ToList();
            return Pagination.Requested(page, pageSize)
                ? Results.Ok(new { items = list, page = p, pageSize = size, total })
                : Results.Ok(list);
        });

        v1.MapGet("/devices/{id:guid}", async (Guid id, ClaimsPrincipal user, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var d = await db.Devices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (d is null)
                return Validation.NotFound("Dispositivo não encontrado.");
            var unresolved = await db.DeviceAlerts.AsNoTracking()
                .CountAsync(a => !a.IsResolved && a.DeviceId == id, ct);
            var openTk = await db.Tickets.AsNoTracking()
                .CountAsync(t => t.DeviceId == id && t.Status != "resolved" && t.Status != "closed", ct);
            return Results.Ok(new DeviceDetailDto(
                d.Id, d.ClientId, d.ClientName, d.Hostname, d.IpAddress,
                AuthHelperExtensions.IsAdmin(user) ? d.MacAddress : SecretTokens.Mask(d.MacAddress),
                d.Username, d.OperatingSystem,
                d.IsOnline && DateTimeOffset.UtcNow - d.LastSeenAt <= OnlineThreshold,
                unresolved, openTk, d.LastSeenAt, d.TotalRamMb, d.TotalDiskGb,
                d.AntivirusSummary, d.CpuSummary, d.GpuSummary, d.LastOsBootAt, d.CpuTempC, d.AgentVersion,
                d.Notes,
                // Chave do agente nunca volta: só o hash fica no banco.
                "****",
                d.CreatedAt, d.FreeDiskGb, d.DiskSummary, d.AdoptionStatus,
                d.PossibleDuplicateOfDeviceId));
        });

        admin.MapDelete("/devices/{id:guid}", async (Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var device = await db.Devices.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (device is null)
                return Validation.NotFound("Dispositivo não encontrado.");
            AdminAudit.Add(db, device.TenantId, user, "device_deleted", "device", device.Id.ToString(),
                device.Hostname, http.Connection.RemoteIpAddress?.ToString());
            await db.DeviceAlerts.Where(a => a.DeviceId == id).ExecuteDeleteAsync(ct);
            await db.DevicePortalTokens.Where(t => t.DeviceId == id).ExecuteDeleteAsync(ct);
            db.Devices.Remove(device);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        v1.MapPatch("/devices/{id:guid}", async (Guid id, PatchDeviceRequest body, ClaimsPrincipal user, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.PresentNotEmpty(body.ClientName, "Nome do cliente", 200),
                Validation.PresentNotEmpty(body.Hostname, "Hostname", 150),
                Validation.Optional(body.Username, "Username", 120),
                Validation.Optional(body.Notes, "Notas", 2000));
            if (error is not null)
                return Validation.BadRequest(error);

            var device = await db.Devices.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (device is null)
                return Validation.NotFound("Dispositivo não encontrado.");

            if (device.ClientId.HasValue)
            {
                // Vinculo pelo agente so muda com Admin (desvincular/transferir).
                var wantsChange = body.ClearClientId == true ||
                    (body.ClientId.HasValue && body.ClientId.Value != device.ClientId.Value);
                if (wantsChange && !AuthHelperExtensions.IsAdmin(user))
                    return Validation.BadRequest(
                        "Cliente vinculado pelo agente (KEY) só pode ser alterado por Admin.");
                if (wantsChange)
                {
                    if (body.ClearClientId == true)
                        device.ClientId = null;
                    else
                    {
                        var ok = await db.Clients.AnyAsync(c => c.Id == body.ClientId!.Value, ct);
                        if (!ok)
                            return Validation.BadRequest("Cliente inválido.");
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
                        return Validation.BadRequest("Cliente inválido.");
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
            device.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------- Clientes + funcionarios ----------

        v1.MapGet("/clients", async (int? page, int? pageSize, string? search, HttpContext http,
            ClaimsPrincipal user, VisoHelpDbContext db, CancellationToken ct) =>
        {
            if (Pagination.RejectUnknownQuery(http, "page", "pageSize", "search") is { } bad)
                return bad;
            var isAdmin = AuthHelperExtensions.IsAdmin(user);
            IQueryable<Client> filtered = db.Clients.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(c => c.Name.ToLower().Contains(term) ||
                    (c.Email != null && c.Email.ToLower().Contains(term)));
            }
            var query = filtered.OrderBy(c => c.Name).ThenBy(c => c.Id)
                .Select(c => new ClientListItemDto(c.Id, c.Name,
                    // Código público é credencial do portal: inteiro só p/ Admin.
                    isAdmin ? c.PublicCode ?? "" : "****",
                    c.Email, c.Phone, c.CreatedAt, c.UpdatedAt));
            return await Pagination.ResultAsync(query, page, pageSize, http, ct);
        });

        v1.MapGet("/clients/{id:guid}", async (Guid id, ClaimsPrincipal user, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
            if (client is null)
                return Validation.NotFound("Cliente não encontrado.");
            var now = DateTimeOffset.UtcNow;
            var riskLimit = now.AddHours(2);
            var tickets = await db.Tickets.AsNoTracking()
                .Where(t => t.ClientId == id)
                .OrderByDescending(t => t.UpdatedAt).ThenByDescending(t => t.Id)
                .Take(Pagination.DefaultCap)
                .Select(t => new TicketListItemDto(
                    t.Id, t.Title, t.ClientProvidedDescription, t.Status, t.Priority, t.ClientId,
                    t.Client != null ? t.Client.Name : null, t.AssigneeAnalystId,
                    t.AssigneeAnalyst != null ? t.AssigneeAnalyst.Name : null,
                    t.DeviceId, t.CreatedAt, t.UpdatedAt,
                    t.FirstResponseAt, t.ResolvedAt, t.SlaFirstResponseDueAt, t.SlaResolutionDueAt,
                    t.Status != "resolved" && t.Status != "closed" &&
                        ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt < now) ||
                         (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt < now)),
                    t.Status != "resolved" && t.Status != "closed" &&
                        ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt >= now && t.SlaFirstResponseDueAt <= riskLimit) ||
                         (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt >= now && t.SlaResolutionDueAt <= riskLimit)),
                    t.ProtocolNumber > 0 ? "#" + t.ProtocolNumber : null))
                .ToListAsync(ct);
            var employees = await db.ClientEmployees.AsNoTracking()
                .Where(e => e.ClientId == id)
                .OrderByDescending(e => e.IsPrimary).ThenBy(e => e.Name).ThenBy(e => e.Id)
                .Take(Pagination.DefaultCap)
                .Select(e => new ClientEmployeeDto(e.Id, e.Name, e.Department, e.Role, e.Email, e.Phone, e.IsPrimary, e.CreatedAt, e.UpdatedAt))
                .ToListAsync(ct);
            return Results.Ok(new ClientDetailDto(
                client.Id, client.Name,
                AuthHelperExtensions.IsAdmin(user) ? client.PublicCode ?? "" : "****",
                client.Email, client.Phone,
                client.CreatedAt, client.UpdatedAt, tickets, employees));
        });

        v1.MapPost("/clients", async (CreateClientRequest body, HttpContext http, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Required(body.Name, "Nome", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);

            var tenant = tenantContext.TenantId
                ?? throw new InvalidOperationException("Tenant não resolvido.");
            var idempotencyKey = http.Request.Headers["Idempotency-Key"].ToString().Trim();
            var idemScope = $"POST /clients:{tenant}";
            if (idempotencyKey.Length > 0)
            {
                var existing = await db.IdempotencyRecords.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Scope == idemScope && r.Key == idempotencyKey, ct);
                if (existing is not null)
                {
                    var existingClient = await db.Clients.AsNoTracking()
                        .FirstOrDefaultAsync(c => c.Id == existing.ResourceId, ct);
                    return Results.Created($"/api/v1/clients/{existing.ResourceId}",
                        new { id = existing.ResourceId, publicCode = existingClient?.PublicCode });
                }
            }
            if (!string.IsNullOrWhiteSpace(body.Email))
            {
                var emailNorm = body.Email.Trim().ToLowerInvariant();
                if (await db.Clients.AnyAsync(c => c.Email != null && c.Email.ToLower() == emailNorm, ct))
                    return Validation.Conflict("Já existe um cliente com este e-mail nesta empresa.");
            }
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
            if (idempotencyKey.Length > 0)
                db.IdempotencyRecords.Add(new IdempotencyRecord
                {
                    TenantId = tenant, Scope = idemScope, Key = idempotencyKey,
                    RequestHash = SecretTokens.Hash(body.Name + body.Email),
                    ResourceId = client.Id, CreatedAt = now
                });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                return Validation.Conflict("Conflito ao criar cliente (código ou e-mail duplicado). Tente novamente.");
            }
            return Results.Created($"/api/v1/clients/{client.Id}", new { client.Id, publicCode = client.PublicCode });
        });

        v1.MapPatch("/clients/{id:guid}", async (Guid id, PatchClientRequest body, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.PresentNotEmpty(body.Name, "Nome", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (client is null)
                return Validation.NotFound("Cliente não encontrado.");
            if (!string.IsNullOrWhiteSpace(body.Name))
                client.Name = body.Name.Trim();
            if (body.Email is not null)
            {
                if (!string.IsNullOrWhiteSpace(body.Email))
                {
                    var emailNorm = body.Email.Trim().ToLowerInvariant();
                    if (await db.Clients.AnyAsync(c => c.Id != id && c.Email != null && c.Email.ToLower() == emailNorm, ct))
                        return Validation.Conflict("Já existe um cliente com este e-mail nesta empresa.");
                }
                client.Email = string.IsNullOrWhiteSpace(body.Email) ? null : body.Email.Trim();
            }
            if (body.Phone is not null)
                client.Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim();
            client.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapDelete("/clients/{id:guid}", async (Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (client is null)
                return Validation.NotFound("Cliente não encontrado.");
            var ticketCount = await db.Tickets.CountAsync(t => t.ClientId == id, ct);
            if (ticketCount > 0)
                return Validation.Conflict(
                    $"Cliente possui {ticketCount} chamado(s) e não pode ser excluído. Encerre/transfira os chamados antes.");
            AdminAudit.Add(db, client.TenantId, user, "client_deleted", "client", client.Id.ToString(),
                client.Name, http.Connection.RemoteIpAddress?.ToString());
            db.Clients.Remove(client);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                return Validation.Conflict("Cliente passou a ter chamados/dispositivos vinculados; exclusão cancelada.");
            }
            return Results.NoContent();
        });

        v1.MapPost("/clients/{clientId:guid}/employees", async (Guid clientId, CreateClientEmployeeRequest body, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Required(body.Name, "Nome do funcionário", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Department, "Setor", 120),
                Validation.Optional(body.Role, "Cargo", 120),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct);
            if (client is null)
                return Validation.NotFound("Cliente não encontrado.");
            if (!string.IsNullOrWhiteSpace(body.Email))
            {
                var emailNorm = body.Email.Trim().ToLowerInvariant();
                if (await db.ClientEmployees.AnyAsync(e => e.ClientId == clientId && e.Email != null && e.Email.ToLower() == emailNorm, ct))
                    return Validation.Conflict("Já existe um funcionário com este e-mail neste cliente.");
            }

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
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                return Validation.Conflict("Conflito ao criar funcionário (principal/e-mail duplicado). Recarregue e tente novamente.");
            }
            return Results.Created($"/api/v1/clients/{clientId}/employees/{employee.Id}", new { employee.Id });
        });

        v1.MapPatch("/clients/{clientId:guid}/employees/{employeeId:guid}", async (Guid clientId, Guid employeeId, PatchClientEmployeeRequest body, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Optional(body.Name, "Nome do funcionário", 200),
                Validation.Email(body.Email, required: false),
                Validation.Optional(body.Department, "Setor", 120),
                Validation.Optional(body.Role, "Cargo", 120),
                Validation.Optional(body.Phone, "Telefone", 50));
            if (error is not null)
                return Validation.BadRequest(error);
            var employee = await db.ClientEmployees
                .FirstOrDefaultAsync(e => e.Id == employeeId && e.ClientId == clientId, ct);
            if (employee is null)
                return Validation.NotFound("Funcionário não encontrado.");
            if (body.Name is not null)
            {
                if (string.IsNullOrWhiteSpace(body.Name))
                    return Validation.BadRequest("Nome do funcionário obrigatório.");
                employee.Name = body.Name.Trim();
            }
            if (body.Department is not null)
                employee.Department = string.IsNullOrWhiteSpace(body.Department) ? null : body.Department.Trim();
            if (body.Role is not null)
                employee.Role = string.IsNullOrWhiteSpace(body.Role) ? null : body.Role.Trim();
            if (body.Email is not null)
            {
                if (!string.IsNullOrWhiteSpace(body.Email))
                {
                    var emailNorm = body.Email.Trim().ToLowerInvariant();
                    if (await db.ClientEmployees.AnyAsync(e => e.ClientId == clientId && e.Id != employeeId && e.Email != null && e.Email.ToLower() == emailNorm, ct))
                        return Validation.Conflict("Já existe um funcionário com este e-mail neste cliente.");
                }
                employee.Email = string.IsNullOrWhiteSpace(body.Email) ? null : body.Email.Trim();
            }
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
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                return Validation.Conflict("Conflito ao salvar funcionário. Recarregue e tente novamente.");
            }
            return Results.NoContent();
        });

        admin.MapDelete("/clients/{clientId:guid}/employees/{employeeId:guid}", async (Guid clientId, Guid employeeId, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var employee = await db.ClientEmployees
                .FirstOrDefaultAsync(e => e.Id == employeeId && e.ClientId == clientId, ct);
            if (employee is null)
                return Validation.NotFound("Funcionário não encontrado.");
            db.ClientEmployees.Remove(employee);
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct);
            if (client is not null)
                client.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------- Analistas (gestao so Admin) ----------

        v1.MapGet("/analysts", async (int? page, int? pageSize, string? search, HttpContext http,
            ClaimsPrincipal user, VisoHelpDbContext db, CancellationToken ct) =>
        {
            if (Pagination.RejectUnknownQuery(http, "page", "pageSize", "search") is { } bad)
                return bad;
            var isAdmin = AuthHelperExtensions.IsAdmin(user);
            IQueryable<Analyst> filtered = db.Analysts.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(a => a.Name.ToLower().Contains(term) || a.Email.ToLower().Contains(term));
            }
            var query = filtered.OrderBy(a => a.Name).ThenBy(a => a.Id)
                .Select(a => new AnalystListItemDto(
                    a.Id, a.Name, a.Email, isAdmin ? a.Phone : null, a.IsMaster, a.MustChangePassword,
                    isAdmin ? a.LastLoginAt : null, a.CreatedAt, a.UpdatedAt,
                    a.IsMaster || a.Role == AnalystRoles.Admin ? AnalystRoles.Admin : AnalystRoles.Analista));
            return await Pagination.ResultAsync(query, page, pageSize, http, ct);
        });

        admin.MapPost("/analysts", async (CreateAnalystRequest body, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.Required(body.Name, "Nome", 200),
                Validation.Email(body.Email),
                Validation.Password(body.Password),
                Validation.Optional(body.Phone, "Telefone", 50),
                string.IsNullOrWhiteSpace(body.Role) || AnalystRoles.IsValid(body.Role)
                    ? null : "Papel inválido. Use Admin ou Analista.");
            if (error is not null)
                return Validation.BadRequest(error);

            var tenant = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant não resolvido.");
            var email = body.Email.Trim().ToLowerInvariant();
            var exists = await db.Analysts.AnyAsync(a => a.Email.ToLower() == email, ct);
            if (exists)
                return Validation.Conflict("E-mail já cadastrado nesta empresa.");

            var now = DateTimeOffset.UtcNow;
            var analyst = new Analyst
            {
                TenantId = tenant,
                Name = body.Name.Trim(),
                Email = email,
                Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim(),
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.Password),
                // Senha definida pelo Admin: troca obrigatória por padrão.
                MustChangePassword = body.MustChangePasswordOnNextLogin ?? true,
                IsMaster = false,
                Role = string.Equals(body.Role, AnalystRoles.Admin, StringComparison.OrdinalIgnoreCase)
                    ? AnalystRoles.Admin : AnalystRoles.Analista,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Analysts.Add(analyst);
            AdminAudit.Add(db, tenant, user, "analyst_created", "analyst", analyst.Id.ToString(),
                $"role={analyst.Role}", http.Connection.RemoteIpAddress?.ToString());
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Validation.Conflict("E-mail já cadastrado nesta empresa."); }
            return Results.Created($"/api/v1/analysts/{analyst.Id}", new { analyst.Id });
        });

        admin.MapPatch("/analysts/{id:guid}", async (Guid id, PatchAnalystRequest body, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var error = Validation.First(
                Validation.PresentNotEmpty(body.Name, "Nome", 200),
                body.Email is null ? null : Validation.Email(body.Email),
                Validation.Optional(body.Phone, "Telefone", 50),
                body.Password is null ? null : Validation.Password(body.Password),
                body.Role is null || AnalystRoles.IsValid(body.Role)
                    ? null : "Papel inválido. Use Admin ou Analista.");
            if (error is not null)
                return Validation.BadRequest(error);

            var analyst = await db.Analysts.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (analyst is null)
                return Validation.NotFound("Analista não encontrado.");
            var changes = new List<string>();
            if (!string.IsNullOrWhiteSpace(body.Name))
                analyst.Name = body.Name.Trim();
            if (!string.IsNullOrWhiteSpace(body.Email))
            {
                var email = body.Email.Trim().ToLowerInvariant();
                var taken = await db.Analysts.AnyAsync(a => a.Id != id && a.Email.ToLower() == email, ct);
                if (taken)
                    return Validation.Conflict("E-mail já cadastrado nesta empresa.");
                analyst.Email = email;
            }
            if (!string.IsNullOrWhiteSpace(body.Password))
            {
                analyst.PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.Password);
                analyst.MustChangePassword = true;
                analyst.TokenVersion++; // revoga sessões do analista
                changes.Add("password_reset_by_admin");
            }
            if (body.MustChangePassword.HasValue)
                analyst.MustChangePassword = body.MustChangePassword.Value;
            if (body.Phone is not null)
                analyst.Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim();
            if (!string.IsNullOrWhiteSpace(body.Role))
            {
                var newRole = string.Equals(body.Role, AnalystRoles.Admin, StringComparison.OrdinalIgnoreCase)
                    ? AnalystRoles.Admin : AnalystRoles.Analista;
                if (analyst.IsMaster && newRole != AnalystRoles.Admin)
                    return Validation.BadRequest("O usuário master não pode perder o papel Admin.");
                if (newRole != AnalystRoles.Admin && AnalystRoles.ForAnalyst(analyst) == AnalystRoles.Admin)
                {
                    var admins = await db.Analysts.CountAsync(a => a.IsMaster || a.Role == AnalystRoles.Admin, ct);
                    if (admins <= 1)
                        return Validation.BadRequest("Não é possível rebaixar o último Admin da empresa.");
                }
                if (analyst.Role != newRole)
                {
                    changes.Add($"role:{analyst.Role}->{newRole}");
                    analyst.Role = newRole;
                    analyst.TokenVersion++; // papel novo vale já; token antigo morre
                }
            }
            analyst.UpdatedAt = DateTimeOffset.UtcNow;
            if (changes.Count > 0)
                AdminAudit.Add(db, analyst.TenantId, user, "analyst_updated", "analyst", analyst.Id.ToString(),
                    string.Join(',', changes), http.Connection.RemoteIpAddress?.ToString());
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Validation.Conflict("E-mail já cadastrado nesta empresa."); }
            return Results.NoContent();
        });

        admin.MapDelete("/analysts/{id:guid}", async (Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct) =>
        {
            var analyst = await db.Analysts.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (analyst is null)
                return Validation.NotFound("Analista não encontrado.");
            if (analyst.IsMaster)
                return Validation.BadRequest("Não é possível excluir o usuário master.");
            if (AuthHelper.TryGetAnalystId(user, out var selfId) && selfId == id)
                return Validation.BadRequest("Você não pode excluir o próprio usuário.");
            if (AnalystRoles.ForAnalyst(analyst) == AnalystRoles.Admin)
            {
                var admins = await db.Analysts.CountAsync(a => a.IsMaster || a.Role == AnalystRoles.Admin, ct);
                if (admins <= 1)
                    return Validation.BadRequest("Não é possível excluir o último Admin da empresa.");
            }
            AdminAudit.Add(db, analyst.TenantId, user, "analyst_deleted", "analyst", analyst.Id.ToString(),
                analyst.Email, http.Connection.RemoteIpAddress?.ToString());
            db.Analysts.Remove(analyst);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>DeviceId precisa existir no tenant e pertencer ao cliente do chamado.</summary>
    private static async Task<string?> ValidateDeviceAsync(
        VisoHelpDbContext db, Guid? deviceId, Guid? clientId, CancellationToken ct)
    {
        if (deviceId is null || deviceId == Guid.Empty)
            return null;
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId.Value, ct);
        if (device is null)
            return "Dispositivo inválido.";
        if (clientId.HasValue && device.ClientId != clientId.Value)
            return "Dispositivo não pertence a este cliente.";
        return null;
    }
}
