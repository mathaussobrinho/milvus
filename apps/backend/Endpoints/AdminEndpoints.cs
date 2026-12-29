using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Contracts;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;
using VisoHelp.Api.Services;

namespace VisoHelp.Api.Endpoints;

/// <summary>
/// Administracao do tenant, SLA, relatorios, rotacoes e chaves de servico.
/// Leitura operacional (tenant/SLA/alertas/relatorio) aceita analista e
/// chave de serviço; escrita sensivel exige Admin (grupo admin).
/// </summary>
public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this RouteGroupBuilder v1, RouteGroupBuilder admin)
    {
        v1.MapGet("/tenant", GetTenantAsync);
        admin.MapPatch("/tenant", PatchTenantAsync);
        v1.MapGet("/tenant/sla-policies", GetSlaPoliciesAsync);
        admin.MapPut("/tenant/sla-policies", PutSlaPoliciesAsync);
        v1.MapGet("/sla/alerts", SlaAlertsAsync);
        // Exportação com PII: só Admin (analista comum e chave de serviço não exportam).
        admin.MapGet("/reports/tickets.csv", ReportCsvAsync);
        admin.MapGet("/reports/tickets.pdf", ReportPdfAsync);
        admin.MapGet("/admin/audit-log", AuditLogAsync);

        admin.MapPost("/clients/{id:guid}/rotate-public-code", RotatePublicCodeAsync);
        admin.MapPost("/devices/{id:guid}/rotate-agent-key", RotateAgentKeyAsync);
        admin.MapPost("/devices/{id:guid}/approve-adoption", ApproveAdoptionAsync);
        admin.MapPost("/devices/{id:guid}/reject-adoption", RejectAdoptionAsync);

        admin.MapGet("/admin/service-keys", ListServiceKeysAsync);
        admin.MapPost("/admin/service-keys", CreateServiceKeyAsync);
        admin.MapPost("/admin/service-keys/{id:guid}/rotate", RotateServiceKeyAsync);
        admin.MapDelete("/admin/service-keys/{id:guid}", RevokeServiceKeyAsync);
    }

    private static async Task<IResult> GetTenantAsync(
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId, ct);
        if (tenant is null)
            return Validation.NotFound("Empresa não encontrada.");
        return Results.Ok(new
        {
            tenant.Id, tenant.Name, tenant.Status, tenant.Plan, tenant.TrialEndsAt,
            tenant.TimeZoneId, tenant.BusinessStartHour, tenant.BusinessEndHour, tenant.BusinessDays,
            tenant.CreatedAt
        });
    }

    private static async Task<IResult> PatchTenantAsync(
        PatchTenantRequest body, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var error = Validation.First(
            Validation.PresentNotEmpty(body.Name, "Nome", 200),
            Validation.PresentNotEmpty(body.TimeZoneId, "Fuso horário", 100),
            Validation.PresentNotEmpty(body.BusinessDays, "Dias úteis", 30));
        if (error is not null)
            return Validation.BadRequest(error);
        if (body.BusinessStartHour is < 0 or > 23 || body.BusinessEndHour is < 1 or > 24)
            return Validation.BadRequest("Horário comercial inválido.");
        if (body.BusinessStartHour.HasValue && body.BusinessEndHour.HasValue &&
            body.BusinessEndHour.Value <= body.BusinessStartHour.Value)
            return Validation.BadRequest("Fim do expediente deve ser depois do início.");
        if (!string.IsNullOrWhiteSpace(body.BusinessDays))
        {
            var days = body.BusinessDays.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (days.Length == 0 || days.Any(d => !int.TryParse(d, out var n) || n < 1 || n > 7))
                return Validation.BadRequest("Dias úteis inválidos. Use números de 1 (seg) a 7 (dom), separados por vírgula.");
        }
        if (!string.IsNullOrWhiteSpace(body.TimeZoneId))
        {
            try { _ = TimeZoneInfo.FindSystemTimeZoneById(body.TimeZoneId.Trim()); }
            catch { return Validation.BadRequest("Fuso horário inválido (use IANA, ex.: America/Sao_Paulo)."); }
        }

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId, ct);
        if (tenant is null)
            return Validation.NotFound("Empresa não encontrada.");
        if (!string.IsNullOrWhiteSpace(body.Name)) tenant.Name = body.Name.Trim();
        if (!string.IsNullOrWhiteSpace(body.TimeZoneId)) tenant.TimeZoneId = body.TimeZoneId.Trim();
        if (body.BusinessStartHour.HasValue) tenant.BusinessStartHour = body.BusinessStartHour.Value;
        if (body.BusinessEndHour.HasValue) tenant.BusinessEndHour = body.BusinessEndHour.Value;
        if (!string.IsNullOrWhiteSpace(body.BusinessDays))
            tenant.BusinessDays = string.Join(',', body.BusinessDays
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(int.Parse).Distinct().OrderBy(d => d));
        if (tenant.BusinessEndHour <= tenant.BusinessStartHour)
            return Validation.BadRequest("Fim do expediente deve ser depois do início.");
        tenant.UpdatedAt = DateTimeOffset.UtcNow;
        AdminAudit.Add(db, tenant.Id, user, "tenant_updated", "tenant", tenant.Id,
            null, http.Connection.RemoteIpAddress?.ToString());
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetSlaPoliciesAsync(
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var policies = await db.SlaPolicies.AsNoTracking()
            .Where(p => p.TenantId == tenantContext.TenantId)
            .ToListAsync(ct);
        var result = TicketStatuses.Priorities.Select(priority =>
        {
            var found = policies.FirstOrDefault(p => p.Priority == priority)
                        ?? SlaPolicy.DefaultsFor(tenantContext.TenantId ?? Tenant.DefaultId)
                            .First(p => p.Priority == priority);
            return new SlaPolicyDto(priority, found.FirstResponseMinutes, found.ResolutionMinutes);
        }).ToList();
        return Results.Ok(result);
    }

    private static async Task<IResult> PutSlaPoliciesAsync(
        UpdateSlaPoliciesRequest body, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (body.Policies is null || body.Policies.Count == 0)
            return Validation.BadRequest("Informe as políticas de SLA.");
        if (body.Policies.GroupBy(p => p.Priority.Trim().ToLowerInvariant()).Any(g => g.Count() > 1))
            return Validation.BadRequest("Prioridade repetida no payload de SLA.");
        foreach (var p in body.Policies)
        {
            if (!TicketStatuses.IsValidPriority(p.Priority))
                return Validation.BadRequest($"Prioridade inválida: {p.Priority}.");
            if (p.FirstResponseMinutes <= 0 || p.ResolutionMinutes <= 0 ||
                p.FirstResponseMinutes > 60 * 24 * 30 || p.ResolutionMinutes > 60 * 24 * 30)
                return Validation.BadRequest("Prazos de SLA devem ser positivos (minutos úteis).");
            if (p.FirstResponseMinutes > p.ResolutionMinutes)
                return Validation.BadRequest("Primeira resposta não pode ser maior que o prazo de resolução.");
        }

        var tenantId = tenantContext.TenantId
            ?? throw new InvalidOperationException("Tenant não resolvido.");
        var now = DateTimeOffset.UtcNow;
        foreach (var p in body.Policies)
        {
            var priority = p.Priority.Trim().ToLowerInvariant();
            var row = await db.SlaPolicies.FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.Priority == priority, ct);
            if (row is null)
            {
                db.SlaPolicies.Add(new SlaPolicy
                {
                    TenantId = tenantId, Priority = priority,
                    FirstResponseMinutes = p.FirstResponseMinutes,
                    ResolutionMinutes = p.ResolutionMinutes,
                    CreatedAt = now, UpdatedAt = now
                });
            }
            else
            {
                row.FirstResponseMinutes = p.FirstResponseMinutes;
                row.ResolutionMinutes = p.ResolutionMinutes;
                row.UpdatedAt = now;
            }
        }
        AdminAudit.Add(db, tenantId, user, "sla_policies_updated", "tenant", tenantId,
            "Políticas novas valem p/ chamados novos/prioridade alterada; abertos mantêm o prazo atual.",
            http.Connection.RemoteIpAddress?.ToString());
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Validation.Conflict("Conflito ao salvar políticas de SLA. Recarregue e tente novamente."); }
        return Results.NoContent();
    }

    private static async Task<IResult> AuditLogAsync(
        int? page, int? pageSize, HttpContext http, VisoHelpDbContext db, CancellationToken ct)
    {
        if (Pagination.RejectUnknownQuery(http, "page", "pageSize") is { } bad) return bad;
        var query = db.AdminAuditLogs.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id, x.ActorType, x.ActorId, x.ActorName, x.Action,
                x.TargetType, x.TargetId, x.Details, x.IpAddress, x.CreatedAt
            });
        return await Pagination.ResultAsync(query, page, pageSize, http, ct);
    }

    private static async Task<IResult> SlaAlertsAsync(
        int? page, int? pageSize, HttpContext http, VisoHelpDbContext db, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var riskLimit = now.AddHours(2);
        var query = db.Tickets.AsNoTracking()
            .Where(t => t.Status != "resolved" && t.Status != "closed" &&
                ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt <= riskLimit) ||
                 (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt <= riskLimit)))
            .OrderBy(t => t.SlaResolutionDueAt).ThenBy(t => t.Id)
            .Select(t => new
            {
                t.Id, t.Title, t.Status, t.Priority,
                ClientName = t.Client != null ? t.Client.Name : null,
                AssigneeName = t.AssigneeAnalyst != null ? t.AssigneeAnalyst.Name : null,
                t.SlaFirstResponseDueAt, t.SlaResolutionDueAt, t.FirstResponseAt,
                Breached = (t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt < now) ||
                           (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt < now)
            });
        return await Pagination.ResultAsync(query, page, pageSize, http, ct);
    }

    // ---------- Relatórios ----------

    private const int ReportLimit = 5000;

    private static async Task<(List<Ticket> Tickets, int Total)> ReportTicketsAsync(
        VisoHelpDbContext db, DateTimeOffset? from, DateTimeOffset? to, Guid? clientId, CancellationToken ct)
    {
        var query = db.Tickets.AsNoTracking().Include(t => t.Client).Include(t => t.AssigneeAnalyst)
            .AsQueryable();
        if (from.HasValue) query = query.Where(t => t.CreatedAt >= from.Value);
        if (to.HasValue)
        {
            // "to" só com data (meia-noite) inclui o dia inteiro.
            if (to.Value.TimeOfDay == TimeSpan.Zero)
            {
                var exclusive = to.Value.AddDays(1);
                query = query.Where(t => t.CreatedAt < exclusive);
            }
            else
                query = query.Where(t => t.CreatedAt <= to.Value);
        }
        if (clientId.HasValue) query = query.Where(t => t.ClientId == clientId.Value);
        var total = await query.CountAsync(ct);
        var tickets = await query.OrderBy(t => t.CreatedAt).ThenBy(t => t.Id)
            .Take(ReportLimit).ToListAsync(ct);
        return (tickets, total);
    }

    private static async Task<TimeZoneInfo> TenantTimeZoneAsync(
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == tenantContext.TenantId, ct);
        return SlaService.ResolveTimeZone(tenant?.TimeZoneId);
    }

    private static async Task<IResult> ReportCsvAsync(
        DateTimeOffset? from, DateTimeOffset? to, Guid? clientId, HttpContext http,
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var (tickets, total) = await ReportTicketsAsync(db, from, to, clientId, ct);
        http.Response.Headers["X-Total-Count"] = total.ToString();
        if (total > tickets.Count)
            http.Response.Headers["X-Truncated"] = "true";
        var tz = await TenantTimeZoneAsync(db, tenantContext, ct);
        string Fmt(DateTimeOffset? value) => value is { } v
            ? TimeZoneInfo.ConvertTime(v, tz).ToString("yyyy-MM-dd HH:mm:ss zzz") : "";
        var sb = new StringBuilder();
        sb.AppendLine("protocolo;id;titulo;status;prioridade;cliente;responsavel;solicitante;email_solicitante;aberto_em;primeira_resposta_em;resolvido_em;sla_resolucao_ate;sla_estourado");
        var now = DateTimeOffset.UtcNow;
        foreach (var ticket in tickets)
        {
            sb.AppendLine(string.Join(';',
                Csv(TicketProtocol.Format(ticket.ProtocolNumber)), Csv(ticket.Id.ToString()), Csv(ticket.Title), Csv(ticket.Status), Csv(ticket.Priority),
                Csv(ticket.Client?.Name), Csv(ticket.AssigneeAnalyst?.Name), Csv(ticket.RequesterName), Csv(ticket.RequesterEmail),
                Csv(Fmt(ticket.CreatedAt)), Csv(Fmt(ticket.FirstResponseAt)),
                Csv(Fmt(ticket.ResolvedAt)), Csv(Fmt(ticket.SlaResolutionDueAt)),
                Csv(SlaService.WasBreached(ticket, now) ? "sim" : "não")));
        }
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(sb.ToString());
        return Results.File(bytes, "text/csv; charset=utf-8", "chamados.csv");
    }

    private static string Csv(string? value)
    {
        var v = value ?? "";
        // Anti CSV-injection: célula que começa com = + - @ (ou tab/CR) vira texto.
        var trimmed = v.TrimStart();
        if (trimmed.Length > 0 && "=+-@\t\r".Contains(trimmed[0]))
            v = "'" + v;
        return v.Contains(';') || v.Contains('"') || v.Contains('\n') || v.Contains('\r')
            ? "\"" + v.Replace("\"", "\"\"") + "\""
            : v;
    }

    private static async Task<IResult> ReportPdfAsync(
        DateTimeOffset? from, DateTimeOffset? to, Guid? clientId, HttpContext http,
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var (tickets, total) = await ReportTicketsAsync(db, from, to, clientId, ct);
        http.Response.Headers["X-Total-Count"] = total.ToString();
        if (total > tickets.Count)
            http.Response.Headers["X-Truncated"] = "true";
        var tz = await TenantTimeZoneAsync(db, tenantContext, ct);
        var generated = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz);
        var lines = new List<string>
        {
            "VisoHelp - Relatório de chamados",
            $"Gerado em {generated:dd/MM/yyyy HH:mm} ({tz.Id}) - {tickets.Count} de {total} chamado(s)" +
            (total > tickets.Count ? $" (truncado em {ReportLimit}; refine o período)" : ""),
            ""
        };
        foreach (var ticket in tickets)
        {
            lines.AddRange(Wrap($"{TicketProtocol.Format(ticket.ProtocolNumber)} [{TicketNotifications.StatusPt(ticket.Status)}] ({TicketNotifications.PriorityPt(ticket.Priority)}) {ticket.Title}", 95));
            var opened = TimeZoneInfo.ConvertTime(ticket.CreatedAt, tz);
            var detail = $"  Cliente: {ticket.Client?.Name ?? "-"} | Responsável: {ticket.AssigneeAnalyst?.Name ?? "-"} | Aberto: {opened:dd/MM/yyyy HH:mm}" +
                         (ticket.ResolvedAt is { } r
                             ? $" | Resolvido: {TimeZoneInfo.ConvertTime(r, tz):dd/MM/yyyy HH:mm}"
                             : "");
            lines.AddRange(Wrap(detail, 95));
        }
        return Results.File(SimplePdf.Build(lines), "application/pdf", "chamados.pdf");
    }

    private static IEnumerable<string> Wrap(string value, int max)
    {
        var rest = value;
        while (rest.Length > max)
        {
            var cut = rest.LastIndexOf(' ', max);
            if (cut <= 0) cut = max;
            yield return rest[..cut];
            rest = "  " + rest[cut..].TrimStart();
        }
        yield return rest;
    }

    // ---------- Rotações ----------

    private static async Task<IResult> RotatePublicCodeAsync(
        Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct)
    {
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (client is null)
            return Validation.NotFound("Cliente não encontrado.");
        client.PublicCode = await ClientPublicCodeHelper.GenerateUniqueAsync(db, client.TenantId, ct);
        client.UpdatedAt = DateTimeOffset.UtcNow;
        AdminAudit.Add(db, client.TenantId, user, "public_code_rotated", "client", client.Id.ToString(),
            null, http.Connection.RemoteIpAddress?.ToString());
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Validation.Conflict("Conflito ao gerar código. Tente novamente."); }
        return Results.Ok(new { client.Id, publicCode = client.PublicCode });
    }

    private static async Task<IResult> RotateAgentKeyAsync(
        Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null)
            return Validation.NotFound("Dispositivo não encontrado.");
        // Chave gerada no servidor; valor inteiro só nesta resposta, banco guarda o hash.
        var agentKey = SecretTokens.NewAgentKey();
        device.AgentKeyHash = SecretTokens.Hash(agentKey);
        device.UpdatedAt = DateTimeOffset.UtcNow;
        AdminAudit.Add(db, device.TenantId, user, "agent_key_rotated", "device", device.Id.ToString(),
            null, http.Connection.RemoteIpAddress?.ToString());
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { device.Id, agentKey });
    }

    /// <summary>
    /// Quarentena de reinstalação: Admin aprova o dispositivo pendente como
    /// novo OU funde no existente (MergeIntoDeviceId): a chave nova passa a
    /// valer no dispositivo antigo, histórico/chamados ficam onde estão e o
    /// pendente some. MAC sozinho nunca faz isso — só decisão do Admin.
    /// </summary>
    private static async Task<IResult> ApproveAdoptionAsync(
        Guid id, ApproveAdoptionRequest body, ClaimsPrincipal user, HttpContext http,
        VisoHelpDbContext db, CancellationToken ct)
    {
        var pending = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (pending is null)
            return Validation.NotFound("Dispositivo não encontrado.");
        if (pending.AdoptionStatus != "pending")
            return Validation.Conflict("Dispositivo não está aguardando adoção.");
        var now = DateTimeOffset.UtcNow;
        if (body.MergeIntoDeviceId is { } targetId)
        {
            if (targetId == id)
                return Validation.BadRequest("Destino da fusão inválido.");
            var target = await db.Devices.FirstOrDefaultAsync(d => d.Id == targetId, ct);
            if (target is null || target.AdoptionStatus != "active" ||
                target.ClientId != pending.ClientId || target.TenantId != pending.TenantId)
                return Validation.BadRequest("Dispositivo de destino inválido para fusão.");
            // A chave do agente reinstalado passa a identificar o dispositivo
            // antigo; inventário mais recente (o do pendente) acompanha.
            target.AgentKeyHash = pending.AgentKeyHash;
            target.Hostname = pending.Hostname;
            target.Username = pending.Username;
            target.OperatingSystem = pending.OperatingSystem;
            if (pending.IpAddress.Length > 0) target.IpAddress = pending.IpAddress;
            if (pending.MacAddress.Length > 0) target.MacAddress = pending.MacAddress;
            target.TotalRamMb = pending.TotalRamMb ?? target.TotalRamMb;
            target.TotalDiskGb = pending.TotalDiskGb ?? target.TotalDiskGb;
            target.FreeDiskGb = pending.FreeDiskGb ?? target.FreeDiskGb;
            target.DiskSummary = pending.DiskSummary ?? target.DiskSummary;
            target.AntivirusSummary = pending.AntivirusSummary ?? target.AntivirusSummary;
            target.CpuSummary = pending.CpuSummary ?? target.CpuSummary;
            target.GpuSummary = pending.GpuSummary ?? target.GpuSummary;
            target.LastOsBootAt = pending.LastOsBootAt ?? target.LastOsBootAt;
            target.CpuTempC = pending.CpuTempC ?? target.CpuTempC;
            target.AgentVersion = pending.AgentVersion ?? target.AgentVersion;
            target.IsOnline = true;
            target.LastSeenAt = pending.LastSeenAt;
            target.UpdatedAt = now;
            await db.DevicePortalTokens.Where(t => t.DeviceId == pending.Id).ExecuteDeleteAsync(ct);
            await db.DeviceAlerts.Where(a => a.DeviceId == pending.Id).ExecuteDeleteAsync(ct);
            // Remove o pendente antes de gravar o hash no alvo (índice único).
            db.Devices.Remove(pending);
            AdminAudit.Add(db, target.TenantId, user, "device_adoption_merged", "device",
                target.Id.ToString(), pending.Hostname, http.Connection.RemoteIpAddress?.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { target.Id, adoptionStatus = "active", merged = true });
        }
        pending.AdoptionStatus = "active";
        pending.PossibleDuplicateOfDeviceId = null;
        pending.UpdatedAt = now;
        AdminAudit.Add(db, pending.TenantId, user, "device_adoption_approved", "device",
            pending.Id.ToString(), pending.Hostname, http.Connection.RemoteIpAddress?.ToString());
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { pending.Id, adoptionStatus = "active", merged = false });
    }

    private static async Task<IResult> RejectAdoptionAsync(
        Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct)
    {
        var pending = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (pending is null)
            return Validation.NotFound("Dispositivo não encontrado.");
        if (pending.AdoptionStatus != "pending")
            return Validation.Conflict("Dispositivo não está aguardando adoção.");
        AdminAudit.Add(db, pending.TenantId, user, "device_adoption_rejected", "device",
            pending.Id.ToString(), pending.Hostname, http.Connection.RemoteIpAddress?.ToString());
        await db.DevicePortalTokens.Where(t => t.DeviceId == pending.Id).ExecuteDeleteAsync(ct);
        await db.DeviceAlerts.Where(a => a.DeviceId == pending.Id).ExecuteDeleteAsync(ct);
        db.Devices.Remove(pending);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Chaves de servico (Muse) ----------

    private static async Task<IResult> ListServiceKeysAsync(VisoHelpDbContext db, CancellationToken ct)
    {
        var list = await db.ServiceApiKeys.AsNoTracking()
            .OrderByDescending(k => k.CreatedAt)
            .Select(k => new ServiceKeyDto(k.Id, k.Name, k.Prefix, k.Scopes, k.LastUsedAt, k.RevokedAt, k.CreatedAt, k.ExpiresAt))
            .ToListAsync(ct);
        return Results.Ok(list);
    }

    private static async Task<IResult> CreateServiceKeyAsync(
        CreateServiceKeyRequest body, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db,
        TenantContext tenantContext, CancellationToken ct)
    {
        var error = Validation.Required(body.Name, "Nome da chave", 200);
        if (error is not null)
            return Validation.BadRequest(error);
        var scopes = string.IsNullOrWhiteSpace(body.Scopes) ? "operational" : body.Scopes.Trim().ToLowerInvariant();
        if (scopes is not ("operational" or "read-only"))
            return Validation.BadRequest("Scope inválido. Use operational ou read-only.");
        if (body.ExpiresAt is { } exp && exp <= DateTimeOffset.UtcNow)
            return Validation.BadRequest("ExpiresAt deve ser no futuro.");
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant não resolvido.");
        var activeKeys = await db.ServiceApiKeys.CountAsync(k => k.RevokedAt == null, ct);
        if (activeKeys >= 20)
            return Validation.Conflict("Limite de 20 chaves de serviço ativas por empresa. Revogue uma antes.");
        var (key, prefix, hash) = SecretTokens.NewServiceKey();
        var now = DateTimeOffset.UtcNow;
        var row = new ServiceApiKey
        {
            TenantId = tenantId,
            Name = body.Name.Trim(),
            Prefix = prefix,
            KeyHash = hash,
            Scopes = scopes,
            ExpiresAt = body.ExpiresAt,
            CreatedByAnalystId = AuthHelper.TryGetAnalystId(user, out var aid) ? aid : null,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.ServiceApiKeys.Add(row);
        AdminAudit.Add(db, tenantId, user, "service_key_created", "service_key", row.Id.ToString(),
            $"scope={scopes}", http.Connection.RemoteIpAddress?.ToString());
        await db.SaveChangesAsync(ct);
        // Única vez que o valor aparece; guarde no cofre (nunca em código/log).
        return Results.Created($"/api/v1/admin/service-keys/{row.Id}",
            new { row.Id, row.Name, row.Prefix, row.Scopes, apiKey = key });
    }

    private static async Task<IResult> RotateServiceKeyAsync(
        Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct)
    {
        var row = await db.ServiceApiKeys.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (row is null)
            return Validation.NotFound("Chave de serviço não encontrada.");
        if (row.RevokedAt is not null)
            return Validation.Conflict("Chave revogada não pode ser rotacionada (não ressuscita). Crie uma nova.");
        var (key, prefix, hash) = SecretTokens.NewServiceKey();
        row.Prefix = prefix;
        row.KeyHash = hash;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        AdminAudit.Add(db, row.TenantId, user, "service_key_rotated", "service_key", row.Id.ToString(),
            null, http.Connection.RemoteIpAddress?.ToString());
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { row.Id, row.Name, row.Prefix, apiKey = key });
    }

    private static async Task<IResult> RevokeServiceKeyAsync(
        Guid id, ClaimsPrincipal user, HttpContext http, VisoHelpDbContext db, CancellationToken ct)
    {
        var row = await db.ServiceApiKeys.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (row is null)
            return Validation.NotFound("Chave de serviço não encontrada.");
        row.RevokedAt = DateTimeOffset.UtcNow;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        AdminAudit.Add(db, row.TenantId, user, "service_key_revoked", "service_key", row.Id.ToString(),
            null, http.Connection.RemoteIpAddress?.ToString());
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}

/// <summary>PDF simples de texto (sem dependencia), multi-pagina.</summary>
internal static class SimplePdf
{
    public static byte[] Build(IReadOnlyList<string> lines)
    {
        const int linesPerPage = 45;
        var pages = new List<List<string>>();
        for (var i = 0; i < Math.Max(1, lines.Count); i += linesPerPage)
            pages.Add(lines.Skip(i).Take(linesPerPage).ToList());
        if (pages.Count == 0) pages.Add([]);

        var objects = new List<byte[]>();
        // 1: catalogo, 2: paginas, 3: fonte; depois pagina+conteudo por pagina.
        var pageObjectNumbers = pages.Select((_, i) => 4 + i * 2).ToList();
        objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));
        objects.Add(Ascii($"<< /Type /Pages /Kids [{string.Join(' ', pageObjectNumbers.Select(n => $"{n} 0 R"))}] /Count {pages.Count} >>"));
        objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));

        foreach (var (page, index) in pages.Select((p, i) => (p, i)))
        {
            var contentNumber = 5 + index * 2;
            objects.Add(Ascii($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents {contentNumber} 0 R /Resources << /Font << /F1 3 0 R >> >> >>"));
            var sb = new StringBuilder();
            sb.Append("BT /F1 11 Tf 40 800 Td 14 TL\n");
            foreach (var line in page)
                sb.Append($"({Escape(line)}) Tj T*\n");
            sb.Append("ET");
            var stream = Ascii(sb.ToString());
            using var ms = new MemoryStream();
            ms.Write(Ascii($"<< /Length {stream.Length} >>\nstream\n"));
            ms.Write(stream);
            ms.Write(Ascii("\nendstream"));
            objects.Add(ms.ToArray());
        }

        using var output = new MemoryStream();
        output.Write(Ascii("%PDF-1.4\n"));
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Position);
            output.Write(Ascii($"{i + 1} 0 obj\n"));
            output.Write(objects[i]);
            output.Write(Ascii("\nendobj\n"));
        }
        var xref = output.Position;
        output.Write(Ascii($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
            output.Write(Ascii($"{offset:D10} 00000 n \n"));
        output.Write(Ascii($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF"));
        return output.ToArray();
    }

    // WinAnsi (Latin-1) preserva acentos do pt-BR; fora disso vira '?'.
    private static byte[] Ascii(string value) =>
        Encoding.Latin1.GetBytes(new string(value.Select(ch => ch <= 255 ? ch : '?').ToArray()));

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
}
