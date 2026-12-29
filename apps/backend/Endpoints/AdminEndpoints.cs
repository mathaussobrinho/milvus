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
/// chave de servico; escrita sensivel exige Admin (grupo admin).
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
        v1.MapGet("/reports/tickets.csv", ReportCsvAsync);
        v1.MapGet("/reports/tickets.pdf", ReportPdfAsync);

        admin.MapPost("/clients/{id:guid}/rotate-public-code", RotatePublicCodeAsync);
        admin.MapPost("/devices/{id:guid}/rotate-agent-key", RotateAgentKeyAsync);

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
            return Results.NotFound();
        return Results.Ok(new
        {
            tenant.Id, tenant.Name, tenant.Status, tenant.Plan, tenant.TrialEndsAt,
            tenant.TimeZoneId, tenant.BusinessStartHour, tenant.BusinessEndHour, tenant.BusinessDays,
            tenant.CreatedAt
        });
    }

    private static async Task<IResult> PatchTenantAsync(
        PatchTenantRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var error = Validation.First(
            Validation.Optional(body.Name, "Nome", 200),
            Validation.Optional(body.TimeZoneId, "Fuso horario", 100),
            Validation.Optional(body.BusinessDays, "Dias uteis", 30));
        if (error is not null)
            return Validation.BadRequest(error);
        if (body.BusinessStartHour is < 0 or > 23 || body.BusinessEndHour is < 1 or > 24)
            return Validation.BadRequest("Horario comercial invalido.");
        if (body.BusinessStartHour.HasValue && body.BusinessEndHour.HasValue &&
            body.BusinessEndHour.Value <= body.BusinessStartHour.Value)
            return Validation.BadRequest("Fim do expediente deve ser depois do inicio.");
        if (!string.IsNullOrWhiteSpace(body.BusinessDays))
        {
            var days = body.BusinessDays.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (days.Length == 0 || days.Any(d => !int.TryParse(d, out var n) || n < 1 || n > 7))
                return Validation.BadRequest("Dias uteis invalidos. Use numeros de 1 (seg) a 7 (dom), separados por virgula.");
        }
        if (!string.IsNullOrWhiteSpace(body.TimeZoneId))
        {
            try { _ = TimeZoneInfo.FindSystemTimeZoneById(body.TimeZoneId.Trim()); }
            catch { return Validation.BadRequest("Fuso horario invalido (use IANA, ex.: America/Sao_Paulo)."); }
        }

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId, ct);
        if (tenant is null)
            return Results.NotFound();
        if (!string.IsNullOrWhiteSpace(body.Name)) tenant.Name = body.Name.Trim();
        if (!string.IsNullOrWhiteSpace(body.TimeZoneId)) tenant.TimeZoneId = body.TimeZoneId.Trim();
        if (body.BusinessStartHour.HasValue) tenant.BusinessStartHour = body.BusinessStartHour.Value;
        if (body.BusinessEndHour.HasValue) tenant.BusinessEndHour = body.BusinessEndHour.Value;
        if (!string.IsNullOrWhiteSpace(body.BusinessDays)) tenant.BusinessDays = body.BusinessDays.Trim();
        if (tenant.BusinessEndHour <= tenant.BusinessStartHour)
            return Validation.BadRequest("Fim do expediente deve ser depois do inicio.");
        tenant.UpdatedAt = DateTimeOffset.UtcNow;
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
        UpdateSlaPoliciesRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (body.Policies is null || body.Policies.Count == 0)
            return Validation.BadRequest("Informe as politicas de SLA.");
        foreach (var p in body.Policies)
        {
            if (!TicketStatuses.IsValidPriority(p.Priority))
                return Validation.BadRequest($"Prioridade invalida: {p.Priority}.");
            if (p.FirstResponseMinutes <= 0 || p.ResolutionMinutes <= 0 ||
                p.FirstResponseMinutes > 60 * 24 * 30 || p.ResolutionMinutes > 60 * 24 * 30)
                return Validation.BadRequest("Prazos de SLA devem ser positivos (minutos uteis).");
        }

        var tenantId = tenantContext.TenantId ?? Tenant.DefaultId;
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
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SlaAlertsAsync(
        int? page, int? pageSize, VisoHelpDbContext db, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var riskLimit = now.AddHours(2);
        var query = db.Tickets.AsNoTracking()
            .Where(t => t.Status != "resolved" && t.Status != "closed" &&
                ((t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt <= riskLimit) ||
                 (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt <= riskLimit)))
            .OrderBy(t => t.SlaResolutionDueAt)
            .Select(t => new
            {
                t.Id, t.Title, t.Status, t.Priority,
                ClientName = t.Client != null ? t.Client.Name : null,
                AssigneeName = t.AssigneeAnalyst != null ? t.AssigneeAnalyst.Name : null,
                t.SlaFirstResponseDueAt, t.SlaResolutionDueAt, t.FirstResponseAt,
                Breached = (t.FirstResponseAt == null && t.SlaFirstResponseDueAt != null && t.SlaFirstResponseDueAt < now) ||
                           (t.ResolvedAt == null && t.SlaResolutionDueAt != null && t.SlaResolutionDueAt < now)
            });
        return await Pagination.ResultAsync(query, page, pageSize, ct);
    }

    // ---------- Relatorios ----------

    private static async Task<List<Ticket>> ReportTicketsAsync(
        VisoHelpDbContext db, DateTimeOffset? from, DateTimeOffset? to, Guid? clientId, CancellationToken ct)
    {
        var query = db.Tickets.AsNoTracking().Include(t => t.Client).Include(t => t.AssigneeAnalyst)
            .AsQueryable();
        if (from.HasValue) query = query.Where(t => t.CreatedAt >= from.Value);
        if (to.HasValue) query = query.Where(t => t.CreatedAt <= to.Value);
        if (clientId.HasValue) query = query.Where(t => t.ClientId == clientId.Value);
        return await query.OrderBy(t => t.CreatedAt).Take(5000).ToListAsync(ct);
    }

    private static async Task<IResult> ReportCsvAsync(
        DateTimeOffset? from, DateTimeOffset? to, Guid? clientId, VisoHelpDbContext db, CancellationToken ct)
    {
        var tickets = await ReportTicketsAsync(db, from, to, clientId, ct);
        var sb = new StringBuilder();
        sb.AppendLine("id;titulo;status;prioridade;cliente;responsavel;solicitante;email_solicitante;aberto_em;primeira_resposta_em;resolvido_em;sla_resolucao_ate;sla_estourado");
        var now = DateTimeOffset.UtcNow;
        foreach (var t in tickets)
        {
            sb.AppendLine(string.Join(';',
                Csv(t.Id.ToString()), Csv(t.Title), Csv(t.Status), Csv(t.Priority),
                Csv(t.Client?.Name), Csv(t.AssigneeAnalyst?.Name), Csv(t.RequesterName), Csv(t.RequesterEmail),
                Csv(t.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss")),
                Csv(t.FirstResponseAt?.ToString("yyyy-MM-dd HH:mm:ss")),
                Csv(t.ResolvedAt?.ToString("yyyy-MM-dd HH:mm:ss")),
                Csv(t.SlaResolutionDueAt?.ToString("yyyy-MM-dd HH:mm:ss")),
                Csv(SlaService.IsResolutionBreached(t, now) || SlaService.IsFirstResponseBreached(t, now) ? "sim" : "nao")));
        }
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(sb.ToString());
        return Results.File(bytes, "text/csv; charset=utf-8", "chamados.csv");
    }

    private static string Csv(string? value)
    {
        var v = value ?? "";
        return v.Contains(';') || v.Contains('"') || v.Contains('\n')
            ? "\"" + v.Replace("\"", "\"\"") + "\""
            : v;
    }

    private static async Task<IResult> ReportPdfAsync(
        DateTimeOffset? from, DateTimeOffset? to, Guid? clientId, VisoHelpDbContext db, CancellationToken ct)
    {
        var tickets = await ReportTicketsAsync(db, from, to, clientId, ct);
        var lines = new List<string>
        {
            "VisoHelp - Relatorio de chamados",
            $"Gerado em {DateTimeOffset.UtcNow:dd/MM/yyyy HH:mm} UTC - {tickets.Count} chamado(s)",
            ""
        };
        foreach (var t in tickets)
        {
            lines.Add($"[{t.Status}] ({t.Priority}) {Truncate(t.Title, 70)}");
            lines.Add($"  Cliente: {t.Client?.Name ?? "-"} | Responsavel: {t.AssigneeAnalyst?.Name ?? "-"} | Aberto: {t.CreatedAt:dd/MM/yyyy HH:mm}" +
                      (t.ResolvedAt is { } r ? $" | Resolvido: {r:dd/MM/yyyy HH:mm}" : ""));
        }
        return Results.File(SimplePdf.Build(lines), "application/pdf", "chamados.pdf");
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "...";

    // ---------- Rotacoes ----------

    private static async Task<IResult> RotatePublicCodeAsync(
        Guid id, VisoHelpDbContext db, CancellationToken ct)
    {
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (client is null)
            return Results.NotFound();
        client.PublicCode = await ClientPublicCodeHelper.GenerateUniqueAsync(db, client.TenantId, ct);
        client.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { client.Id, publicCode = client.PublicCode });
    }

    private static async Task<IResult> RotateAgentKeyAsync(
        Guid id, VisoHelpDbContext db, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null)
            return Results.NotFound();
        // Valor inteiro aparece so nesta resposta; depois fica mascarado.
        device.AgentKey = SecretTokens.NewToken(24);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { device.Id, agentKey = device.AgentKey });
    }

    // ---------- Chaves de servico (Muse) ----------

    private static async Task<IResult> ListServiceKeysAsync(VisoHelpDbContext db, CancellationToken ct)
    {
        var list = await db.ServiceApiKeys.AsNoTracking()
            .OrderByDescending(k => k.CreatedAt)
            .Select(k => new ServiceKeyDto(k.Id, k.Name, k.Prefix, k.Scopes, k.LastUsedAt, k.RevokedAt, k.CreatedAt))
            .ToListAsync(ct);
        return Results.Ok(list);
    }

    private static async Task<IResult> CreateServiceKeyAsync(
        CreateServiceKeyRequest body, ClaimsPrincipal user, VisoHelpDbContext db,
        TenantContext tenantContext, CancellationToken ct)
    {
        var error = Validation.Required(body.Name, "Nome da chave", 200);
        if (error is not null)
            return Validation.BadRequest(error);
        var (key, prefix, hash) = SecretTokens.NewServiceKey();
        var now = DateTimeOffset.UtcNow;
        var row = new ServiceApiKey
        {
            TenantId = tenantContext.TenantId ?? Tenant.DefaultId,
            Name = body.Name.Trim(),
            Prefix = prefix,
            KeyHash = hash,
            Scopes = string.IsNullOrWhiteSpace(body.Scopes) ? "operational" : body.Scopes.Trim(),
            CreatedByAnalystId = AuthHelper.TryGetAnalystId(user, out var aid) ? aid : null,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.ServiceApiKeys.Add(row);
        await db.SaveChangesAsync(ct);
        // Unica vez que o valor aparece; guarde no cofre (nunca em codigo/log).
        return Results.Created($"/api/v1/admin/service-keys/{row.Id}",
            new { row.Id, row.Name, row.Prefix, row.Scopes, apiKey = key });
    }

    private static async Task<IResult> RotateServiceKeyAsync(
        Guid id, VisoHelpDbContext db, CancellationToken ct)
    {
        var row = await db.ServiceApiKeys.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (row is null)
            return Results.NotFound();
        var (key, prefix, hash) = SecretTokens.NewServiceKey();
        row.Prefix = prefix;
        row.KeyHash = hash;
        row.RevokedAt = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { row.Id, row.Name, row.Prefix, apiKey = key });
    }

    private static async Task<IResult> RevokeServiceKeyAsync(
        Guid id, VisoHelpDbContext db, CancellationToken ct)
    {
        var row = await db.ServiceApiKeys.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (row is null)
            return Results.NotFound();
        row.RevokedAt = DateTimeOffset.UtcNow;
        row.UpdatedAt = DateTimeOffset.UtcNow;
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
        objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"));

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

    private static byte[] Ascii(string value) =>
        Encoding.ASCII.GetBytes(new string(value.Select(ch => ch < 128 ? ch : '?').ToArray()));

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
}
