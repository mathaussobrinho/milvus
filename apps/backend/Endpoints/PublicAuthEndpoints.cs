using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Contracts;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;
using VisoHelp.Api.Services;

namespace VisoHelp.Api.Endpoints;

public static class PublicAuthEndpoints
{
    public static void MapPublicV1Endpoints(this RouteGroupBuilder pub, IHostEnvironment env)
    {
        pub.MapPost("/auth/signup", SignupAsync).RequireRateLimiting("auth");
        pub.MapPost("/auth/login", LoginAsync).RequireRateLimiting("auth");
        pub.MapPost("/auth/forgot-password", ForgotPasswordAsync).RequireRateLimiting("auth");
        pub.MapPost("/auth/reset-password", ResetPasswordAsync).RequireRateLimiting("auth");
        pub.MapGet("/public/client-by-code", ClientByCodeAsync).RequireRateLimiting("public");
        pub.MapPost("/public/requester-access", RequesterAccessAsync).RequireRateLimiting("auth");
        pub.MapGet("/public/requester-profile", PublicRequesterProfileAsync).RequireRateLimiting("public");
        pub.MapPost("/public/tickets", PublicCreateTicketAsync).RequireRateLimiting("public");
        pub.MapGet("/public/my-tickets", PublicMyTicketsAsync).RequireRateLimiting("public");
        pub.MapGet("/public/tickets/{id:guid}", PublicTicketDetailForClientAsync).RequireRateLimiting("public");
        pub.MapPost("/public/tickets/{id:guid}/comments", PublicTicketCommentFromClientAsync).RequireRateLimiting("public");
        pub.MapPost("/agent/sync", AgentSyncAsync).RequireRateLimiting("agent");
    }

    private static string NormalizePublicCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? "" : code.Trim().ToUpperInvariant();

    private static string NormalizeEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? "" : email.Trim().ToLowerInvariant();

    private static string NormalizeMacForCompare(string? mac)
    {
        if (string.IsNullOrWhiteSpace(mac))
            return "";
        return new string(mac.Trim().Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    }

    public static string Slugify(string value)
    {
        var normalized = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(ch))
                sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != '-')
                sb.Append('-');
        }
        var slug = sb.ToString().Trim('-');
        return slug.Length > 60 ? slug[..60].Trim('-') : slug;
    }

    // ---------- Cadastro self-service + login (tenant resolvido pelo usuario) ----------

    private static async Task<IResult> SignupAsync(
        SignupRequest body, VisoHelpDbContext db, TenantContext tenantContext,
        JwtTokenIssuer jwt, IEmailSender email, CancellationToken ct)
    {
        var error = Validation.First(
            Validation.Required(body.CompanyName, "Nome da empresa", 200),
            Validation.Required(body.AdminName, "Nome do administrador", 200),
            Validation.Email(body.Email),
            Validation.Password(body.Password),
            Validation.Optional(body.Slug, "Slug", 60));
        if (error is not null)
            return Validation.BadRequest(error);

        var slug = Slugify(string.IsNullOrWhiteSpace(body.Slug) ? body.CompanyName : body.Slug);
        if (slug.Length < 3)
            return Validation.BadRequest("Informe um nome de empresa (ou slug) com pelo menos 3 caracteres validos.");
        if (slug == Tenant.DefaultId)
            return Validation.Conflict("Este slug e reservado.");

        tenantContext.BypassFilters();
        if (await db.Tenants.AnyAsync(t => t.Id == slug, ct))
            return Validation.Conflict("Ja existe uma empresa com este slug. Escolha outro.");

        var emailNorm = NormalizeEmail(body.Email);
        var now = DateTimeOffset.UtcNow;
        var tenant = new Tenant
        {
            Id = slug,
            Name = body.CompanyName.Trim(),
            Status = "trial",
            Plan = "trial",
            TrialEndsAt = now.AddDays(7),
            CreatedAt = now,
            UpdatedAt = now
        };
        var admin = new Analyst
        {
            TenantId = slug,
            Name = body.AdminName.Trim(),
            Email = body.Email.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.Password.Trim()),
            MustChangePassword = false,
            IsMaster = true,
            Role = AnalystRoles.Admin,
            LastLoginAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
        var team = new Team { TenantId = slug, Name = "Administradores", CreatedAt = now };

        db.Tenants.Add(tenant);
        db.Analysts.Add(admin);
        db.Teams.Add(team);
        db.AnalystTeams.Add(new AnalystTeam { TenantId = slug, AnalystId = admin.Id, TeamId = team.Id });
        db.SlaPolicies.AddRange(SlaPolicy.DefaultsFor(slug));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Validation.Conflict("Ja existe uma empresa com este slug. Escolha outro.");
        }

        await email.SendAsync(admin.Email,
            "Bem-vindo ao VisoHelp",
            $"Ola {admin.Name.Split(' ')[0]},\n\nSua empresa \"{tenant.Name}\" foi criada no VisoHelp (trial de 7 dias, ate {tenant.TrialEndsAt:dd/MM/yyyy}).\n" +
            $"Slug da empresa: {slug}\nLogin: {emailNorm}", ct);

        tenantContext.SetTenant(slug);
        var token = jwt.CreateAccessToken(admin, out var expiresIn);
        return Results.Created($"/api/v1/tenants/{slug}",
            new LoginResponse(token, expiresIn, ToMe(admin, ["Administradores"]), ToTenantDto(tenant)));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest body, VisoHelpDbContext db, TenantContext tenantContext,
        JwtTokenIssuer jwt, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Password))
            return Validation.BadRequest("E-mail e senha obrigatorios.");

        var analyst = await ResolveAnalystAsync(db, tenantContext, body.Email, body.TenantSlug, ct);
        if (analyst is null)
            return Results.Unauthorized();
        if (analyst == AmbiguousAnalyst)
            return Validation.Conflict("Este e-mail existe em mais de uma empresa. Informe o slug da empresa (tenantSlug).");

        if (!BCrypt.Net.BCrypt.Verify(body.Password.Trim(), analyst.PasswordHash))
            return Results.Unauthorized();

        tenantContext.BypassFilters();
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == analyst.TenantId, ct);
        if (tenant is { Status: "suspended" })
            return Results.Json(new { error = "Empresa suspensa. Fale com o suporte." }, statusCode: StatusCodes.Status403Forbidden);

        tenantContext.SetTenant(analyst.TenantId);
        var now = DateTimeOffset.UtcNow;
        await db.Analysts.Where(a => a.Id == analyst.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.LastLoginAt, now), ct);

        var token = jwt.CreateAccessToken(analyst, out var expiresIn);
        var groups = await GroupsAsync(db, analyst.Id, ct);
        return Results.Ok(new LoginResponse(token, expiresIn, ToMe(analyst, groups),
            tenant is null ? null : ToTenantDto(tenant)));
    }

    private static readonly Analyst AmbiguousAnalyst = new() { Id = Guid.Empty };

    /// <summary>Resolve o analista por e-mail (+ slug opcional) sem vazar tenant.</summary>
    private static async Task<Analyst?> ResolveAnalystAsync(
        VisoHelpDbContext db, TenantContext tenantContext, string email, string? tenantSlug, CancellationToken ct)
    {
        tenantContext.BypassFilters();
        var emailNorm = NormalizeEmail(email);
        var query = db.Analysts.AsNoTracking().Where(a => a.Email.ToLower() == emailNorm);
        if (!string.IsNullOrWhiteSpace(tenantSlug))
        {
            var slug = tenantSlug.Trim().ToLowerInvariant();
            query = query.Where(a => a.TenantId == slug);
        }
        var matches = await query.Take(2).ToListAsync(ct);
        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => AmbiguousAnalyst
        };
    }

    private static async Task<List<string>> GroupsAsync(VisoHelpDbContext db, Guid analystId, CancellationToken ct) =>
        await db.AnalystTeams.AsNoTracking()
            .Where(at => at.AnalystId == analystId)
            .Join(db.Teams.AsNoTracking(), at => at.TeamId, t => t.Id, (at, t) => t.Name)
            .OrderBy(n => n)
            .ToListAsync(ct);

    internal static MeAnalystDto ToMe(Analyst a, IReadOnlyList<string> groups) => new(
        a.Id, a.Name, a.Email, a.Phone, a.AvatarDataUrl, a.IsMaster, a.MustChangePassword,
        groups, a.TenantId, AnalystRoles.ForAnalyst(a));

    internal static TenantDto ToTenantDto(Tenant t) => new(t.Id, t.Name, t.Status, t.Plan, t.TrialEndsAt);

    private static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordRequest body, VisoHelpDbContext db, TenantContext tenantContext,
        IEmailSender email, IHostEnvironment env, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Email))
            return Validation.BadRequest("E-mail obrigatorio.");

        var message = "Se o e-mail estiver cadastrado, voce podera redefinir a senha com o link enviado.";
        var found = await ResolveAnalystAsync(db, tenantContext, body.Email, body.TenantSlug, ct);
        if (found is null || found == AmbiguousAnalyst)
            return Results.Ok(new { message });

        tenantContext.SetTenant(found.TenantId);
        var analyst = await db.Analysts.FirstAsync(a => a.Id == found.Id, ct);
        var rawToken = SecretTokens.NewToken();
        await db.PasswordResetTokens.Where(t => t.AnalystId == analyst.Id).ExecuteDeleteAsync(ct);
        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            TenantId = analyst.TenantId,
            AnalystId = analyst.Id,
            TokenHash = SecretTokens.Hash(rawToken),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(ct);

        var appUrl = Environment.GetEnvironmentVariable("APP_PUBLIC_URL")?.TrimEnd('/');
        var link = string.IsNullOrWhiteSpace(appUrl)
            ? $"Token de redefinicao (vale 1 hora): {rawToken}"
            : $"Redefina sua senha (vale 1 hora): {appUrl}/reset-password?email={Uri.EscapeDataString(analyst.Email)}&tenant={analyst.TenantId}&token={rawToken}";
        await email.SendAsync(analyst.Email, "Redefinicao de senha - VisoHelp",
            $"Ola {analyst.Name.Split(' ')[0]},\n\n{link}\n\nSe nao foi voce, ignore este e-mail.", ct);

        if (env.IsDevelopment())
            return Results.Ok(new { message, devResetToken = rawToken });
        return Results.Ok(new { message });
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Token) ||
            string.IsNullOrWhiteSpace(body.NewPassword))
            return Validation.BadRequest("E-mail, token e nova senha sao obrigatorios.");
        var passwordError = Validation.Password(body.NewPassword);
        if (passwordError is not null)
            return Validation.BadRequest(passwordError);

        var found = await ResolveAnalystAsync(db, tenantContext, body.Email, body.TenantSlug, ct);
        if (found is null || found == AmbiguousAnalyst)
            return Validation.BadRequest("Token invalido ou expirado.");

        tenantContext.SetTenant(found.TenantId);
        var analyst = await db.Analysts.FirstAsync(a => a.Id == found.Id, ct);
        var hash = SecretTokens.Hash(body.Token.Trim());
        var now = DateTimeOffset.UtcNow;
        var tokenRow = await db.PasswordResetTokens
            .Where(t => t.AnalystId == analyst.Id && t.TokenHash == hash && t.ExpiresAt > now)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (tokenRow is null)
            return Validation.BadRequest("Token invalido ou expirado.");

        analyst.PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.NewPassword.Trim());
        analyst.MustChangePassword = false;
        analyst.UpdatedAt = DateTimeOffset.UtcNow;
        db.PasswordResetTokens.Remove(tokenRow);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Portal publico (codigo do cliente resolve tenant+cliente) ----------

    /// <summary>Resolve cliente+tenant pelo codigo publico e fixa o tenant da requisicao.</summary>
    private static async Task<Client?> ResolveClientByCodeAsync(
        VisoHelpDbContext db, TenantContext tenantContext, string? code, CancellationToken ct = default)
    {
        var normalized = NormalizePublicCode(code);
        if (normalized.Length == 0)
            return null;
        tenantContext.BypassFilters();
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.PublicCode == normalized, ct);
        if (client is not null)
            tenantContext.SetTenant(client.TenantId);
        return client;
    }

    private static async Task<IResult> ClientByCodeAsync(
        string? code, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Codigo obrigatorio.");
        var client = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (client is null)
            return Results.NotFound();
        return Results.Ok(new PublicClientByCodeDto(client.Id, client.Name, client.PublicCode ?? ""));
    }

    /// <summary>
    /// Emite o token do solicitante e envia ao e-mail dele. Resposta sempre
    /// generica (nao revela se o e-mail existe). Em Development devolve o
    /// token para teste local (mesmo padrao do devResetToken).
    /// </summary>
    private static async Task<IResult> RequesterAccessAsync(
        RequesterAccessRequest body, VisoHelpDbContext db, TenantContext tenantContext,
        IEmailSender email, IHostEnvironment env, CancellationToken ct)
    {
        var message = "Se o e-mail estiver cadastrado neste cliente, enviamos um codigo de acesso para ele.";
        if (NormalizePublicCode(body.PublicCode).Length == 0)
            return Validation.BadRequest("Codigo publico obrigatorio.");
        if (Validation.Email(body.Email) is { } emailError)
            return Validation.BadRequest(emailError);

        var client = await ResolveClientByCodeAsync(db, tenantContext, body.PublicCode, ct);
        if (client is null)
            return Results.Ok(new { message });

        var emailNorm = NormalizeEmail(body.Email);
        var known = await db.ClientEmployees.AsNoTracking().AnyAsync(
                        e => e.ClientId == client.Id && e.Email != null && e.Email.ToLower() == emailNorm, ct)
                    || await db.Tickets.AsNoTracking().AnyAsync(
                        t => t.ClientId == client.Id && t.RequesterEmail != null &&
                             t.RequesterEmail.ToLower() == emailNorm, ct);
        if (!known)
            return Results.Ok(new { message });

        var rawToken = SecretTokens.NewToken();
        var now = DateTimeOffset.UtcNow;
        await db.RequesterAccessTokens
            .Where(t => t.ClientId == client.Id && t.Email == emailNorm)
            .ExecuteDeleteAsync(ct);
        db.RequesterAccessTokens.Add(new RequesterAccessToken
        {
            TenantId = client.TenantId,
            ClientId = client.Id,
            Email = emailNorm,
            TokenHash = SecretTokens.Hash(rawToken),
            ExpiresAt = now.AddHours(24),
            CreatedAt = now
        });
        await db.SaveChangesAsync(ct);

        await email.SendAsync(emailNorm, "Seu codigo de acesso aos chamados - VisoHelp",
            $"Use este codigo no portal para ver e responder seus chamados (vale 24 horas):\n\n{rawToken}\n\nSe nao foi voce, ignore este e-mail.", ct);

        if (env.IsDevelopment())
            return Results.Ok(new { message, devRequesterToken = rawToken });
        return Results.Ok(new { message });
    }

    /// <summary>Valida o token do solicitante; devolve o e-mail dono do token.</summary>
    private static async Task<string?> ResolveRequesterTokenAsync(
        VisoHelpDbContext db, Client client, string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;
        var hash = SecretTokens.Hash(token.Trim());
        var now = DateTimeOffset.UtcNow;
        var row = await db.RequesterAccessTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.ClientId == client.Id && t.TokenHash == hash &&
                                      t.ExpiresAt > now, ct);
        return row?.Email;
    }

    private static async Task<IResult> PublicRequesterProfileAsync(
        string? code, string? agentKey, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Codigo obrigatorio.");
        var key = agentKey?.Trim() ?? "";
        if (key.Length == 0)
            return Validation.BadRequest("AgentKey obrigatorio.");

        var client = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (client is null)
            return Validation.BadRequest("Codigo invalido.");

        var device = await db.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.AgentKey == key && d.ClientId == client.Id, ct);
        if (device is null)
            return Validation.BadRequest("Agente invalido ou nao pertence a este cliente.");

        var ticket = await db.Tickets.AsNoTracking()
            .Where(t => t.ClientId == client.Id && t.DeviceId == device.Id)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (ticket is null || string.IsNullOrWhiteSpace(ticket.RequesterEmail) ||
            string.IsNullOrWhiteSpace(ticket.RequesterName))
            return Results.NotFound();

        return Results.Ok(new PublicRequesterProfileDto(
            ticket.RequesterName.Trim(), ticket.RequesterEmail.Trim(),
            string.IsNullOrWhiteSpace(ticket.RequesterPhone) ? null : ticket.RequesterPhone.Trim(),
            string.IsNullOrWhiteSpace(ticket.RequesterDepartment) ? null : ticket.RequesterDepartment.Trim(),
            string.IsNullOrWhiteSpace(ticket.RequesterRole) ? null : ticket.RequesterRole.Trim()));
    }

    private static async Task<IResult> PublicCreateTicketAsync(
        PublicCreateTicketRequest body, VisoHelpDbContext db, TenantContext tenantContext,
        TicketNotifications notifications, CancellationToken ct)
    {
        if (NormalizePublicCode(body.PublicCode).Length == 0)
            return Validation.BadRequest("Codigo publico obrigatorio.");
        var error = Validation.First(
            Validation.Required(body.Title, "Titulo", 200),
            Validation.Required(body.ClientMessage, "Mensagem", 4000),
            Validation.Required(body.RequesterName, "Nome do solicitante", 200),
            Validation.Email(body.RequesterEmail, "E-mail do solicitante"),
            Validation.Optional(body.RequesterPhone, "Telefone", 50),
            Validation.Optional(body.RequesterDepartment, "Setor", 120),
            Validation.Optional(body.RequesterRole, "Cargo", 120));
        if (error is not null)
            return Validation.BadRequest(error);

        var client = await ResolveClientByCodeAsync(db, tenantContext, body.PublicCode, ct);
        if (client is null)
            return Validation.BadRequest("Codigo invalido.");

        Guid? deviceId = null;
        var agentKey = body.AgentKey?.Trim();
        if (!string.IsNullOrEmpty(agentKey))
        {
            var dev = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.AgentKey == agentKey, ct);
            if (dev != null && dev.ClientId == client.Id)
                deviceId = dev.Id;
        }

        var now = DateTimeOffset.UtcNow;
        var ticket = new Ticket
        {
            TenantId = client.TenantId,
            Title = body.Title.Trim(),
            ClientProvidedDescription = body.ClientMessage!.Trim(),
            Description = null,
            Priority = "medium",
            Status = "open",
            ClientId = client.Id,
            DeviceId = deviceId,
            RequesterName = body.RequesterName!.Trim(),
            RequesterEmail = body.RequesterEmail!.Trim(),
            RequesterPhone = string.IsNullOrWhiteSpace(body.RequesterPhone) ? null : body.RequesterPhone.Trim(),
            RequesterDepartment = string.IsNullOrWhiteSpace(body.RequesterDepartment) ? null : body.RequesterDepartment.Trim(),
            RequesterRole = string.IsNullOrWhiteSpace(body.RequesterRole) ? null : body.RequesterRole.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };
        await SlaService.ApplyDeadlinesAsync(db, ticket, ct);
        db.Tickets.Add(ticket);
        TicketAudit.Add(db, ticket, "created", ticket.RequesterName, null, "Chamado aberto pelo portal.");
        await UpsertClientEmployeeFromPortalAsync(db, client, ticket, now, ct);
        await db.SaveChangesAsync(ct);
        await notifications.TicketCreatedAsync(ticket, ct);
        return Results.Created($"/api/v1/tickets/{ticket.Id}", new { ticket.Id });
    }

    /// <summary>
    /// Lista chamados do portal. Autorizacao: token do solicitante (enviado
    /// por e-mail) OU agentKey do dispositivo. E-mail digitado sozinho NAO
    /// autoriza mais (era leitura de chamado alheio).
    /// </summary>
    private static async Task<IResult> PublicMyTicketsAsync(
        string? code, string? agentKey, string? email, string? requesterToken,
        int? page, int? pageSize,
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Codigo obrigatorio.");
        var client = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (client is null)
            return Validation.BadRequest("Codigo invalido.");

        var (device, requesterEmail, authError) = await ResolvePortalAuthAsync(
            db, client, agentKey, requesterToken, ct);
        if (authError is not null)
            return authError;

        IQueryable<Ticket> query = db.Tickets.AsNoTracking().Where(t => t.ClientId == client.Id);
        if (device is not null && requesterEmail is not null)
        {
            var devId = device.Id;
            query = query.Where(t => t.DeviceId == devId ||
                (t.RequesterEmail != null && t.RequesterEmail.ToLower() == requesterEmail));
        }
        else if (device is not null)
        {
            query = query.Where(t => t.DeviceId == device.Id);
        }
        else
        {
            query = query.Where(t => t.RequesterEmail != null && t.RequesterEmail.ToLower() == requesterEmail);
        }

        var projected = query.OrderByDescending(t => t.UpdatedAt)
            .Select(t => new PublicMyTicketItemDto(t.Id, t.Title, t.Status, t.CreatedAt, t.UpdatedAt));
        return await Pagination.ResultAsync(projected, page, pageSize, ct);
    }

    private static async Task<(Device? Device, string? RequesterEmail, IResult? Error)> ResolvePortalAuthAsync(
        VisoHelpDbContext db, Client client, string? agentKey, string? requesterToken, CancellationToken ct)
    {
        Device? device = null;
        var key = agentKey?.Trim() ?? "";
        if (key.Length > 0)
        {
            device = await db.Devices.AsNoTracking()
                .FirstOrDefaultAsync(d => d.AgentKey == key && d.ClientId == client.Id, ct);
            if (device is null)
                return (null, null, Validation.BadRequest("Agente invalido ou nao pertence a este cliente."));
        }

        var requesterEmail = await ResolveRequesterTokenAsync(db, client, requesterToken, ct);
        if (!string.IsNullOrWhiteSpace(requesterToken) && requesterEmail is null && device is null)
            return (null, null, Validation.BadRequest("Codigo de acesso invalido ou expirado. Peca um novo pelo e-mail."));

        if (device is null && requesterEmail is null)
            return (null, null, Validation.BadRequest(
                "Informe o codigo de acesso enviado ao seu e-mail ou abra pelo atalho VisoHelp (agente)."));

        return (device, requesterEmail, null);
    }

    private static async Task<Ticket?> FindPortalTicketAsync(
        VisoHelpDbContext db, Client client, Guid id, Device? device, string? requesterEmail,
        bool tracking, CancellationToken ct)
    {
        var query = tracking ? db.Tickets : db.Tickets.AsNoTracking();
        Ticket? ticket = null;
        if (device is not null)
            ticket = await query.FirstOrDefaultAsync(
                t => t.Id == id && t.ClientId == client.Id && t.DeviceId == device.Id, ct);
        if (ticket is null && requesterEmail is not null)
            ticket = await query.FirstOrDefaultAsync(
                t => t.Id == id && t.ClientId == client.Id &&
                     t.RequesterEmail != null && t.RequesterEmail.ToLower() == requesterEmail, ct);
        return ticket;
    }

    private static async Task<IResult> PublicTicketDetailForClientAsync(
        Guid id, string? code, string? agentKey, string? email, string? requesterToken,
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Codigo obrigatorio.");
        var client = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (client is null)
            return Validation.BadRequest("Codigo invalido.");

        var (device, requesterEmail, authError) = await ResolvePortalAuthAsync(db, client, agentKey, requesterToken, ct);
        if (authError is not null)
            return authError;

        var ticket = await FindPortalTicketAsync(db, client, id, device, requesterEmail, tracking: false, ct);
        if (ticket is null)
            return Results.NotFound();

        var comments = await db.TicketComments.AsNoTracking()
            .Where(c => c.TicketId == id && !c.IsInternalOnly)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new PublicTicketCommentForClientDto(c.Id, c.Body, c.IsFromClient, c.AuthorName, c.CreatedAt))
            .ToListAsync(ct);

        return Results.Ok(new PublicTicketDetailForClientDto(
            ticket.Id, ticket.Title, ticket.ClientProvidedDescription, ticket.Status,
            ticket.Priority, ticket.RequesterName, ticket.CreatedAt, ticket.UpdatedAt, comments));
    }

    private static async Task<IResult> PublicTicketCommentFromClientAsync(
        Guid id, PublicTicketCommentCreateRequest body, VisoHelpDbContext db,
        TenantContext tenantContext, TicketNotifications notifications, CancellationToken ct)
    {
        if (NormalizePublicCode(body.PublicCode).Length == 0)
            return Validation.BadRequest("Codigo publico obrigatorio.");
        var error = Validation.Required(body.Body, "Mensagem", 4000);
        if (error is not null)
            return Validation.BadRequest(error);

        var client = await ResolveClientByCodeAsync(db, tenantContext, body.PublicCode, ct);
        if (client is null)
            return Validation.BadRequest("Codigo invalido.");

        var (device, requesterEmail, authError) = await ResolvePortalAuthAsync(
            db, client, body.AgentKey, body.RequesterToken, ct);
        if (authError is not null)
            return authError;

        var ticket = await FindPortalTicketAsync(db, client, id, device, requesterEmail, tracking: true, ct);
        if (ticket is null)
            return Results.NotFound();
        if (TicketStatuses.IsTerminal(ticket.Status))
            return Validation.BadRequest("Este chamado esta encerrado e nao aceita mais mensagens.");

        var now = DateTimeOffset.UtcNow;
        var author = string.IsNullOrWhiteSpace(ticket.RequesterName) ? "Cliente" : ticket.RequesterName.Trim();
        var comment = new TicketComment
        {
            TenantId = client.TenantId,
            TicketId = id,
            Body = body.Body.Trim(),
            IsInternalOnly = false,
            AuthorName = author,
            IsFromClient = true,
            CreatedAt = now
        };
        db.TicketComments.Add(comment);
        ticket.UpdatedAt = now;
        TicketAudit.Add(db, ticket, "client_comment", author, null, "Cliente respondeu pelo portal.");
        await db.SaveChangesAsync(ct);
        await notifications.TicketUpdatedAsync(ticket, "O cliente respondeu no chamado.", notifyRequester: false, ct);
        return Results.Created($"/api/v1/public/tickets/{id}", new { comment.Id });
    }

    private static async Task UpsertClientEmployeeFromPortalAsync(
        VisoHelpDbContext db, Client client, Ticket ticket, DateTimeOffset now, CancellationToken ct)
    {
        var emailLower = NormalizeEmail(ticket.RequesterEmail);
        var existing = await db.ClientEmployees.FirstOrDefaultAsync(e =>
            e.ClientId == client.Id && e.Email != null && e.Email.ToLower() == emailLower, ct);
        if (existing is not null)
        {
            existing.Name = ticket.RequesterName!.Trim();
            existing.Phone = ticket.RequesterPhone;
            existing.Department = ticket.RequesterDepartment;
            existing.Role = ticket.RequesterRole;
            existing.UpdatedAt = now;
            return;
        }
        db.ClientEmployees.Add(new ClientEmployee
        {
            TenantId = client.TenantId,
            ClientId = client.Id,
            Name = ticket.RequesterName!.Trim(),
            Email = ticket.RequesterEmail!.Trim(),
            Phone = ticket.RequesterPhone,
            Department = ticket.RequesterDepartment,
            Role = ticket.RequesterRole,
            IsPrimary = false,
            CreatedAt = now,
            UpdatedAt = now
        });
    }

    // ---------- Agente Windows ----------

    private static async Task<IResult> AgentSyncAsync(
        AgentSyncRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var error = Validation.First(
            Validation.Required(body.AgentKey, "AgentKey", 80),
            Validation.Required(body.Hostname, "Hostname", 150),
            Validation.Optional(body.Username, "Username", 120),
            Validation.Optional(body.OperatingSystem, "Sistema operacional", 120),
            Validation.Optional(body.IpAddress, "IP", 100),
            Validation.Optional(body.MacAddress, "MAC", 80),
            Validation.Optional(body.ClientName, "Nome do cliente", 200),
            Validation.Optional(body.AntivirusSummary, "Antivirus", 200),
            Validation.Optional(body.CpuSummary, "CPU", 300),
            Validation.Optional(body.GpuSummary, "GPU", 500));
        if (error is not null)
            return Validation.BadRequest(error);

        var key = body.AgentKey.Trim();
        var now = DateTimeOffset.UtcNow;
        var mac = string.IsNullOrWhiteSpace(body.MacAddress) ? "" : body.MacAddress.Trim();
        var macNorm = NormalizeMacForCompare(mac);

        tenantContext.BypassFilters();
        var device = await db.Devices.FirstOrDefaultAsync(d => d.AgentKey == key, ct);

        Client? linkedClient = null;
        var codeNormalized = NormalizePublicCode(body.ClientPublicCode);
        if (codeNormalized.Length > 0)
        {
            linkedClient = await db.Clients.AsNoTracking()
                .FirstOrDefaultAsync(c => c.PublicCode == codeNormalized, ct);
            if (linkedClient is null)
                return Validation.BadRequest("Codigo publico do cliente invalido.");
        }

        // Sync nunca move dispositivo de cliente/tenant: codigo de outro
        // cliente com agentKey ja vinculada e conflito, nao transferencia.
        if (device is not null && linkedClient is not null)
        {
            if (device.TenantId != linkedClient.TenantId ||
                (device.ClientId.HasValue && device.ClientId.Value != linkedClient.Id))
                return Validation.Conflict(
                    "Este agente ja esta vinculado a outro cliente. Rotacione a chave ou desvincule pelo painel (Admin).");
        }

        if (device is null && linkedClient is not null && macNorm.Length >= 12)
        {
            var sameMac = await db.Devices.Where(d => d.ClientId == linkedClient.Id).ToListAsync(ct);
            device = sameMac.FirstOrDefault(d => NormalizeMacForCompare(d.MacAddress) == macNorm);
            if (device is not null && device.AgentKey != key)
            {
                // Mesmo hardware reinstalado: adota a nova chave (mesmo cliente/tenant).
                device.AgentKey = key;
            }
        }

        if (device is null)
        {
            if (linkedClient is null)
                return Validation.BadRequest(
                    "Informe o codigo publico do cliente no primeiro sync para vincular o dispositivo a empresa certa.");
            tenantContext.SetTenant(linkedClient.TenantId);
            device = new Device
            {
                AgentKey = key,
                TenantId = linkedClient.TenantId,
                ClientId = linkedClient.Id,
                ClientName = linkedClient.Name.Trim(),
                Hostname = body.Hostname.Trim(),
                OperatingSystem = string.IsNullOrWhiteSpace(body.OperatingSystem) ? "Desconhecido" : body.OperatingSystem.Trim(),
                Username = string.IsNullOrWhiteSpace(body.Username) ? "" : body.Username.Trim(),
                IpAddress = string.IsNullOrWhiteSpace(body.IpAddress) ? "" : body.IpAddress.Trim(),
                MacAddress = mac,
                IsOnline = true,
                LastSeenAt = now,
                CreatedAt = now
            };
            ApplyInventory(device, body);
            db.Devices.Add(device);
        }
        else
        {
            tenantContext.SetTenant(device.TenantId);
            if (linkedClient is not null && device.ClientId is null)
            {
                device.ClientId = linkedClient.Id;
                device.ClientName = linkedClient.Name.Trim();
            }
            else if (device.ClientId is null && !string.IsNullOrWhiteSpace(body.ClientName))
            {
                device.ClientName = body.ClientName.Trim();
            }
            device.Hostname = body.Hostname.Trim();
            if (!string.IsNullOrWhiteSpace(body.OperatingSystem)) device.OperatingSystem = body.OperatingSystem.Trim();
            if (!string.IsNullOrWhiteSpace(body.Username)) device.Username = body.Username.Trim();
            if (!string.IsNullOrWhiteSpace(body.IpAddress)) device.IpAddress = body.IpAddress.Trim();
            if (!string.IsNullOrWhiteSpace(mac)) device.MacAddress = mac;
            device.IsOnline = true;
            device.LastSeenAt = now;
            ApplyInventory(device, body);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { device.Id, syncedAt = now });
    }

    private static void ApplyInventory(Device device, AgentSyncRequest body)
    {
        if (body.TotalRamMb.HasValue) device.TotalRamMb = body.TotalRamMb;
        if (body.TotalDiskGb.HasValue) device.TotalDiskGb = body.TotalDiskGb;
        if (!string.IsNullOrWhiteSpace(body.AntivirusSummary)) device.AntivirusSummary = body.AntivirusSummary.Trim();
        if (!string.IsNullOrWhiteSpace(body.CpuSummary)) device.CpuSummary = body.CpuSummary.Trim();
        if (!string.IsNullOrWhiteSpace(body.GpuSummary)) device.GpuSummary = body.GpuSummary.Trim();
        if (body.LastOsBootAt.HasValue) device.LastOsBootAt = body.LastOsBootAt;
        if (body.CpuTempC.HasValue) device.CpuTempC = body.CpuTempC;
    }
}
