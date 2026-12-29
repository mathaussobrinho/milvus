using System.Globalization;
using System.Text.Json;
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
        pub.MapPost("/auth/verify-email", VerifyEmailAsync).RequireRateLimiting("auth");
        pub.MapPost("/auth/login", LoginAsync).RequireRateLimiting("auth");
        pub.MapPost("/auth/forgot-password", ForgotPasswordAsync).RequireRateLimiting("auth");
        pub.MapPost("/auth/reset-password", ResetPasswordAsync).RequireRateLimiting("auth");
        pub.MapGet("/public/client-by-code", ClientByCodeAsync).RequireRateLimiting("public");
        pub.MapGet("/public/employees", PublicEmployeesAsync).RequireRateLimiting("public");
        pub.MapPost("/public/requester-access", RequesterAccessAsync).RequireRateLimiting("auth");
        pub.MapGet("/public/requester-profile", PublicRequesterProfileAsync).RequireRateLimiting("public");
        pub.MapPost("/public/tickets", PublicCreateTicketAsync).RequireRateLimiting("public");
        pub.MapGet("/public/my-tickets", PublicMyTicketsAsync).RequireRateLimiting("public");
        pub.MapGet("/public/tickets/{id:guid}", PublicTicketDetailForClientAsync).RequireRateLimiting("public");
        pub.MapPost("/public/tickets/{id:guid}/comments", PublicTicketCommentFromClientAsync).RequireRateLimiting("public");
        pub.MapPost("/public/tickets/{id:guid}/reopen", PublicReopenTicketAsync).RequireRateLimiting("public");
        pub.MapPost("/inbound/email", InboundEmailAsync).RequireRateLimiting("public");
        pub.MapPost("/agent/sync", AgentSyncAsync).RequireRateLimiting("agent");
        pub.MapPost("/agent/portal-link", AgentPortalLinkAsync).RequireRateLimiting("agent");
        pub.MapPost("/public/device-portal-session", DevicePortalSessionAsync).RequireRateLimiting("public");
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
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
                sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != '-')
                sb.Append('-');
        }
        var slug = sb.ToString().Trim('-');
        return slug.Length > 60 ? slug[..60].Trim('-') : slug;
    }

    // ---------- Cadastro self-service + login (tenant resolvido pelo usuario) ----------

    private static readonly HashSet<string> ReservedSlugs = new(StringComparer.Ordinal)
    {
        "default", "sysmath", "suporte", "admin", "administrador", "visohelp", "api", "app",
        "www", "login", "signup", "cadastro", "portal", "ajuda", "help", "support",
        "billing", "financeiro", "root", "system", "sistema", "master", "dizparo"
    };

    /// <summary>Captcha opcional: só exige quando Turnstile:SecretKey está configurado (front precisa enviar o token).</summary>
    private static async Task<bool> CaptchaOkAsync(IConfiguration config, string? token, HttpContext http, CancellationToken ct)
    {
        var secret = config["Turnstile:SecretKey"]?.Trim();
        if (string.IsNullOrWhiteSpace(secret))
            return true;
        if (string.IsNullOrWhiteSpace(token))
            return false;
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var response = await client.PostAsync("https://challenges.cloudflare.com/turnstile/v0/siteverify",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["secret"] = secret, ["response"] = token,
                    ["remoteip"] = http.Connection.RemoteIpAddress?.ToString() ?? ""
                }), ct);
            var json = await response.Content.ReadAsStringAsync(ct);
            return json.Contains("\"success\":true") || json.Contains("\"success\": true");
        }
        catch { return false; }
    }

    private static async Task<IResult> SignupAsync(
        SignupRequest body, HttpContext http, IConfiguration config, VisoHelpDbContext db, TenantContext tenantContext,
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
            return Validation.BadRequest("Informe um nome de empresa (ou slug) com pelo menos 3 caracteres válidos.");
        if (ReservedSlugs.Contains(slug))
            return Validation.Conflict("Este slug é reservado.");
        if (!await CaptchaOkAsync(config, body.CaptchaToken, http, ct))
            return Validation.BadRequest("Verificação anti-robô falhou. Tente novamente.");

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
            TermsAcceptedAt = body.AcceptTerms == true ? now : null,
            TermsAcceptedIp = body.AcceptTerms == true ? http.Connection.RemoteIpAddress?.ToString() : null,
            CreatedAt = now,
            UpdatedAt = now
        };
        var admin = new Analyst
        {
            TenantId = slug,
            Name = body.AdminName.Trim(),
            Email = emailNorm,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.Password),
            MustChangePassword = false,
            // Admin de tenant não é master (master é só o do tenant default).
            IsMaster = false,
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
        var verifyToken = SecretTokens.NewToken();
        db.EmailVerificationTokens.Add(new EmailVerificationToken
        {
            TenantId = slug, AnalystId = admin.Id, TokenHash = SecretTokens.Hash(verifyToken),
            ExpiresAt = now.AddDays(7), CreatedAt = now
        });
        AdminAudit.Add(db, slug, null, "tenant_signup", "tenant", slug,
            body.AcceptTerms == true ? "Signup com aceite de termos." : "Signup sem aceite de termos registrado.",
            http.Connection.RemoteIpAddress?.ToString(), actorTypeOverride: "anonymous", actorNameOverride: admin.Email);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Validation.Conflict("Ja existe uma empresa com este slug. Escolha outro.");
        }

        var appUrl = Environment.GetEnvironmentVariable("APP_PUBLIC_URL")?.TrimEnd('/');
        var verifyText = string.IsNullOrWhiteSpace(appUrl)
            ? $"Código de verificação de e-mail (vale 7 dias): {verifyToken}"
            : $"Confirme seu e-mail (vale 7 dias): {appUrl}/verify-email?email={Uri.EscapeDataString(emailNorm)}&tenant={slug}&token={Uri.EscapeDataString(verifyToken)}";
        await email.SendAsync(admin.Email,
            "Confirme seu e-mail - VisoHelp",
            $"Olá {admin.Name.Split(' ')[0]},\n\nSua empresa \"{tenant.Name}\" foi criada no VisoHelp (teste de 7 dias, até {tenant.TrialEndsAt:dd/MM/yyyy}).\n" +
            $"{verifyText}\nSlug da empresa: {slug}", ct, tenantId: slug);

        tenantContext.SetTenant(slug);
        var token = jwt.CreateAccessToken(admin, out var expiresIn);
        return Results.Created($"/api/v1/tenants/{slug}",
            new LoginResponse(token, expiresIn, ToMe(admin, ["Administradores"]), ToTenantDto(tenant)));
    }

    private static async Task<IResult> VerifyEmailAsync(
        VerifyEmailRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Token))
            return Validation.BadRequest("E-mail e token são obrigatórios.");
        var matches = await ResolveAnalystsAsync(db, tenantContext, body.Email, body.TenantSlug, ct);
        var hash = SecretTokens.Hash(body.Token.Trim());
        var now = DateTimeOffset.UtcNow;
        foreach (var match in matches)
        {
            tenantContext.SetTenant(match.TenantId);
            var row = await db.EmailVerificationTokens
                .Where(x => x.AnalystId == match.Id && x.TokenHash == hash && x.ExpiresAt > now)
                .FirstOrDefaultAsync(ct);
            if (row is null) continue;
            var tenant = await db.Tenants.FirstOrDefaultAsync(x => x.Id == match.TenantId, ct);
            if (tenant is not null && tenant.EmailVerifiedAt is null)
            {
                tenant.EmailVerifiedAt = now;
                tenant.UpdatedAt = now;
            }
            db.EmailVerificationTokens.Remove(row);
            AdminAudit.Add(db, match.TenantId, null, "email_verified", "tenant", match.TenantId,
                null, null, actorTypeOverride: "anonymous", actorNameOverride: match.Email);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "E-mail verificado. Obrigado!" });
        }
        return Validation.BadRequest("Token inválido ou expirado.");
    }

    // Hash dummy p/ igualar o tempo de resposta quando o e-mail não existe.
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword("dummy-password-para-timing");

    private static async Task<IResult> LoginAsync(
        LoginRequest body, HttpContext http, VisoHelpDbContext db, TenantContext tenantContext,
        JwtTokenIssuer jwt, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Password))
            return Validation.BadRequest("E-mail e senha obrigatórios.");

        var matches = await ResolveAnalystsAsync(db, tenantContext, body.Email, body.TenantSlug, ct);
        if (matches.Count == 0)
        {
            _ = BCrypt.Net.BCrypt.Verify(body.Password, DummyHash);
            return Results.Unauthorized();
        }

        var now = DateTimeOffset.UtcNow;
        var passwordMatches = matches
            .Where(a => Validation.VerifyPassword(body.Password, a.PasswordHash)).ToList();
        if (passwordMatches.Count == 0)
        {
            // Lockout progressivo por conta (só quando há um único candidato).
            if (matches.Count == 1)
            {
                tenantContext.SetTenant(matches[0].TenantId);
                var row = await db.Analysts.FirstOrDefaultAsync(a => a.Id == matches[0].Id, ct);
                if (row is not null)
                {
                    row.FailedLoginCount++;
                    if (row.FailedLoginCount >= 10)
                    {
                        row.LockedUntil = now.AddMinutes(15);
                        row.FailedLoginCount = 0;
                    }
                    await db.SaveChangesAsync(ct);
                }
            }
            return Results.Unauthorized();
        }
        // Ambiguidade só é revelada depois da senha correta.
        if (passwordMatches.Count > 1)
            return Validation.Conflict("Este e-mail existe em mais de uma empresa. Informe o slug da empresa (tenantSlug).");

        var analyst = passwordMatches[0];
        if (analyst.LockedUntil is { } locked && locked > now)
            return Results.Json(new { error = "Conta temporariamente bloqueada por tentativas inválidas. Tente novamente em alguns minutos.", code = "account_locked" },
                statusCode: StatusCodes.Status429TooManyRequests);

        tenantContext.BypassFilters();
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == analyst.TenantId, ct);
        if (TenantAccess.BlockedResult(tenant, now) is { } blocked)
            return blocked;

        tenantContext.SetTenant(analyst.TenantId);
        await db.Analysts.Where(a => a.Id == analyst.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.LastLoginAt, now)
                .SetProperty(a => a.FailedLoginCount, 0)
                .SetProperty(a => a.LockedUntil, (DateTimeOffset?)null), ct);
        AdminAudit.Add(db, analyst.TenantId, null, "login", "analyst", analyst.Id.ToString(),
            null, http.Connection.RemoteIpAddress?.ToString(),
            actorTypeOverride: "analyst", actorNameOverride: analyst.Name);
        await db.SaveChangesAsync(ct);

        var token = jwt.CreateAccessToken(analyst, out var expiresIn);
        var groups = await GroupsAsync(db, analyst.Id, ct);
        return Results.Ok(new LoginResponse(token, expiresIn, ToMe(analyst, groups),
            tenant is null ? null : ToTenantDto(tenant)));
    }

    private static readonly Analyst AmbiguousAnalyst = new() { Id = Guid.Empty };

    private static async Task<List<Analyst>> ResolveAnalystsAsync(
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
        return await query.Take(5).ToListAsync(ct);
    }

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
            return Validation.BadRequest("E-mail obrigatório.");

        var message = "Se o e-mail estiver cadastrado, você poderá redefinir a senha com o link enviado.";
        var found = await ResolveAnalystAsync(db, tenantContext, body.Email, body.TenantSlug, ct);
        if (found is null || found == AmbiguousAnalyst)
            return Results.Ok(new { message });

        tenantContext.SetTenant(found.TenantId);
        var analyst = await db.Analysts.FirstAsync(a => a.Id == found.Id, ct);
        // Cooldown por e-mail: pedido repetido não invalida o token vigente nem bombardeia a caixa.
        var cooldownNow = DateTimeOffset.UtcNow;
        var recent = await db.PasswordResetTokens.AsNoTracking()
            .Where(x => x.AnalystId == analyst.Id && x.ExpiresAt > cooldownNow)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (recent is not null && recent.CreatedAt > cooldownNow.AddMinutes(-2) && !env.IsDevelopment())
            return Results.Ok(new { message });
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
            ? $"Token de redefinição (vale 1 hora): {rawToken}"
        // Token no fragmento (#), não na query: não vai pra log de proxy.
            : $"Redefina sua senha (vale 1 hora): {appUrl}/reset-password#email={Uri.EscapeDataString(analyst.Email)}&tenant={analyst.TenantId}&token={rawToken}";
        await email.SendAsync(analyst.Email, "Redefinição de senha - VisoHelp",
            $"Olá {analyst.Name.Split(' ')[0]},\n\n{link}\n\nSe não foi você, ignore este e-mail.", ct, tenantId: analyst.TenantId);

        if (env.IsDevelopment())
            return Results.Ok(new { message, devResetToken = rawToken });
        return Results.Ok(new { message });
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Token) ||
            string.IsNullOrWhiteSpace(body.NewPassword))
            return Validation.BadRequest("E-mail, token e nova senha são obrigatórios.");
        var passwordError = Validation.Password(body.NewPassword);
        if (passwordError is not null)
            return Validation.BadRequest(passwordError);

        var found = await ResolveAnalystAsync(db, tenantContext, body.Email, body.TenantSlug, ct);
        if (found is null || found == AmbiguousAnalyst)
            return Validation.BadRequest("Token inválido ou expirado.");

        tenantContext.SetTenant(found.TenantId);
        var analyst = await db.Analysts.FirstAsync(a => a.Id == found.Id, ct);
        var hash = SecretTokens.Hash(body.Token.Trim());
        var now = DateTimeOffset.UtcNow;
        var tokenRow = await db.PasswordResetTokens
            .Where(t => t.AnalystId == analyst.Id && t.TokenHash == hash && t.ExpiresAt > now)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (tokenRow is null)
            return Validation.BadRequest("Token inválido ou expirado.");

        // Consumo atômico do token: corrida com o mesmo token só passa uma vez.
        var consumed = await db.PasswordResetTokens.Where(x => x.Id == tokenRow.Id).ExecuteDeleteAsync(ct);
        if (consumed == 0)
            return Validation.BadRequest("Token inválido ou expirado.");
        analyst.PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.NewPassword);
        analyst.MustChangePassword = false;
        analyst.TokenVersion++; // revoga JWTs emitidos
        analyst.FailedLoginCount = 0;
        analyst.LockedUntil = null;
        analyst.UpdatedAt = DateTimeOffset.UtcNow;
        await db.PasswordResetTokens.Where(x => x.AnalystId == analyst.Id).ExecuteDeleteAsync(ct);
        AdminAudit.Add(db, analyst.TenantId, null, "password_reset", "analyst", analyst.Id.ToString(),
            null, null, actorTypeOverride: "anonymous", actorNameOverride: analyst.Email);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------- Portal publico (codigo do cliente resolve tenant+cliente) ----------

    /// <summary>Resolve cliente+tenant pelo código público, fixa o tenant e impõe suspensão/trial.</summary>
    private static async Task<(Client? Client, IResult? Blocked)> ResolveClientByCodeAsync(
        VisoHelpDbContext db, TenantContext tenantContext, string? code, CancellationToken ct = default)
    {
        var normalized = NormalizePublicCode(code);
        if (normalized.Length == 0 || normalized.Length > 20)
            return (null, null);
        tenantContext.BypassFilters();
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.PublicCode == normalized, ct);
        if (client is null)
            return (null, null);
        tenantContext.SetTenant(client.TenantId);
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == client.TenantId, ct);
        return (client, TenantAccess.BlockedResult(tenant, DateTimeOffset.UtcNow));
    }

    /// <summary>Credencial do portal só em header (query vai pra log de proxy).</summary>
    private static (string? AgentKey, string? RequesterToken, string? DeviceSession, IResult? Error) PortalCredentials(HttpContext http)
    {
        if (http.Request.Query.ContainsKey("agentKey") || http.Request.Query.ContainsKey("requesterToken") ||
            http.Request.Query.ContainsKey("deviceSession") || http.Request.Query.ContainsKey("deviceToken"))
            return (null, null, null, Validation.BadRequest(
                "Envie a credencial do portal nos headers X-Agent-Key / X-Requester-Token / X-Device-Session, não na URL."));
        var agentKey = http.Request.Headers["X-Agent-Key"].ToString().Trim();
        var token = http.Request.Headers["X-Requester-Token"].ToString().Trim();
        var session = http.Request.Headers["X-Device-Session"].ToString().Trim();
        return (agentKey.Length > 0 ? agentKey : null,
            token.Length > 0 ? token : null,
            session.Length > 0 ? session : null, null);
    }

    /// <summary>Dispositivo p/ portal: só ativo (quarentena não abre chamado nem lê chamados).</summary>
    private static async Task<Device?> FindDeviceByAgentKeyAsync(
        VisoHelpDbContext db, string agentKey, CancellationToken ct)
    {
        var hash = SecretTokens.Hash(agentKey.Trim());
        return await db.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.AgentKeyHash == hash && d.AdoptionStatus == "active", ct);
    }

    private static async Task<Device?> FindDeviceByPortalSessionAsync(
        VisoHelpDbContext db, string session, CancellationToken ct)
    {
        var hash = SecretTokens.Hash(session.Trim());
        var now = DateTimeOffset.UtcNow;
        var row = await db.DevicePortalTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Kind == "session" && t.TokenHash == hash && t.ExpiresAt > now, ct);
        if (row is null)
            return null;
        return await db.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == row.DeviceId && d.AdoptionStatus == "active", ct);
    }

    private static async Task<IResult> ClientByCodeAsync(
        string? code, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Código obrigatório.");
        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.NotFound("Código inválido.");
        return Results.Ok(new PublicClientByCodeDto(client.Id, client.Name, client.PublicCode ?? ""));
    }

    /// <summary>
    /// Funcionários do cliente para escolher no portal (PC compartilhado:
    /// cada pessoa se identifica por chamado, nada fica salvo no PC).
    /// E-mail mascarado: o front confirma o endereço na tela.
    /// </summary>
    private static async Task<IResult> PublicEmployeesAsync(
        string? code, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Código obrigatório.");
        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.NotFound("Código inválido.");
        var rows = await db.ClientEmployees.AsNoTracking()
            .Where(e => e.ClientId == client.Id)
            .OrderBy(e => e.Name)
            .Take(500)
            .Select(e => new { e.Id, e.Name, e.Department, e.Role, e.Email })
            .ToListAsync(ct);
        return Results.Ok(rows.Select(e => new PublicEmployeeDto(
            e.Id, e.Name, e.Department, e.Role,
            e.Email == null ? null : MaskEmail(e.Email))).ToList());
    }

    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 1) return "***" + (at >= 0 ? email[at..] : "");
        return email[..1] + "***" + email[at..];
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
        var message = "Se o e-mail estiver cadastrado neste cliente, enviamos um código de acesso para ele.";
        if (NormalizePublicCode(body.PublicCode).Length == 0)
            return Validation.BadRequest("Código público obrigatório.");
        if (Validation.Email(body.Email) is { } emailError)
            return Validation.BadRequest(emailError);

        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, body.PublicCode, ct);
        if (client is null || blocked is not null)
            return Results.Ok(new { message }); // genérico também p/ tenant suspenso

        var emailNorm = NormalizeEmail(body.Email);
        var known = await db.ClientEmployees.AsNoTracking().AnyAsync(
                        e => e.ClientId == client.Id && e.Email != null && e.Email.ToLower() == emailNorm, ct)
                    || await db.Tickets.AsNoTracking().AnyAsync(
                        t => t.ClientId == client.Id && t.RequesterEmail != null &&
                             t.RequesterEmail.ToLower() == emailNorm, ct);
        if (!known)
            return Results.Ok(new { message });

        // Cooldown por e-mail sem invalidar o token vigente.
        var cooldownNow = DateTimeOffset.UtcNow;
        var recent = await db.RequesterAccessTokens.AsNoTracking()
            .Where(x => x.ClientId == client.Id && x.Email == emailNorm && x.ExpiresAt > cooldownNow)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (recent is not null && recent.CreatedAt > cooldownNow.AddMinutes(-2) && !env.IsDevelopment())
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

        await email.SendAsync(emailNorm, "Seu código de acesso aos chamados - VisoHelp",
            $"Use este código no portal para ver e responder seus chamados (vale 24 horas):\n\n{rawToken}\n\nSe não foi você, ignore este e-mail.", ct, tenantId: client.TenantId);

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
        string? code, HttpContext http, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Código obrigatório.");
        var (agentKey, _, deviceSession, credError) = PortalCredentials(http);
        if (credError is not null) return credError;
        if (string.IsNullOrWhiteSpace(agentKey) && string.IsNullOrWhiteSpace(deviceSession))
            return Validation.BadRequest("Identificação do dispositivo obrigatória (abra pelo atalho VisoHelp).");

        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.BadRequest("Código inválido.");

        var device = !string.IsNullOrWhiteSpace(deviceSession)
            ? await FindDeviceByPortalSessionAsync(db, deviceSession, ct)
            : await FindDeviceByAgentKeyAsync(db, agentKey!, ct);
        if (device is null || device.ClientId != client.Id)
            return Validation.BadRequest("Agente inválido ou não pertence a este cliente.");

        var ticket = await db.Tickets.AsNoTracking()
            .Where(t => t.ClientId == client.Id && t.DeviceId == device.Id)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (ticket is null || string.IsNullOrWhiteSpace(ticket.RequesterEmail) ||
            string.IsNullOrWhiteSpace(ticket.RequesterName))
            return Validation.NotFound("Sem perfil anterior neste dispositivo.");

        // Só nome/e-mail p/ pré-preencher: telefone/setor/cargo não vazam em PC compartilhado.
        return Results.Ok(new PublicRequesterProfileDto(
            ticket.RequesterName.Trim(), ticket.RequesterEmail.Trim(), null, null, null));
    }

    private static async Task<IResult> PublicCreateTicketAsync(
        PublicCreateTicketRequest body, HttpContext http, IConfiguration config, VisoHelpDbContext db, TenantContext tenantContext,
        TicketNotifications notifications, CancellationToken ct)
    {
        if (NormalizePublicCode(body.PublicCode).Length == 0)
            return Validation.BadRequest("Código público obrigatório.");
        if (!await CaptchaOkAsync(config, body.CaptchaToken, http, ct))
            return Validation.BadRequest("Verificação anti-robô falhou. Tente novamente.");
        var error = Validation.First(
            Validation.Required(body.Title, "Título", 200),
            Validation.Required(body.ClientMessage, "Mensagem", 4000),
            Validation.Required(body.RequesterName, "Nome do solicitante", 200),
            Validation.Email(body.RequesterEmail, "E-mail do solicitante"),
            Validation.Optional(body.RequesterPhone, "Telefone", 50),
            Validation.Optional(body.RequesterDepartment, "Setor", 120),
            Validation.Optional(body.RequesterRole, "Cargo", 120));
        if (error is not null)
            return Validation.BadRequest(error);

        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, body.PublicCode, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.BadRequest("Código inválido.");

        // Idempotência: retry com a mesma Idempotency-Key devolve o mesmo chamado.
        var idempotencyKey = http.Request.Headers["Idempotency-Key"].ToString().Trim();
        var idemScope = $"POST /public/tickets:{client.Id}";
        if (idempotencyKey.Length > 0)
        {
            var existing = await db.IdempotencyRecords.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Scope == idemScope && r.Key == idempotencyKey, ct);
            if (existing is not null)
            {
                var existingProtocol = await db.Tickets.AsNoTracking()
                    .Where(t => t.Id == existing.ResourceId)
                    .Select(t => t.ProtocolNumber).FirstOrDefaultAsync(ct);
                return Results.Created($"/api/v1/public/tickets/{existing.ResourceId}",
                    new { id = existing.ResourceId, protocol = TicketProtocol.Format(existingProtocol) });
            }
        }

        Guid? deviceId = null;
        var agentKey = body.AgentKey?.Trim();
        if (!string.IsNullOrWhiteSpace(body.DeviceSession))
        {
            var dev = await FindDeviceByPortalSessionAsync(db, body.DeviceSession, ct);
            if (dev != null && dev.ClientId == client.Id)
                deviceId = dev.Id;
        }
        else if (!string.IsNullOrEmpty(agentKey))
        {
            var dev = await FindDeviceByAgentKeyAsync(db, agentKey, ct);
            if (dev != null && dev.ClientId == client.Id)
                deviceId = dev.Id;
        }

        // Funcionário escolhido na lista manda nos dados do solicitante
        // (divergência do payload é ignorada); pessoa nova cadastra na hora.
        ClientEmployee? chosenEmployee = null;
        if (body.RequesterEmployeeId is { } employeeId)
        {
            chosenEmployee = await db.ClientEmployees.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == employeeId && e.ClientId == client.Id, ct);
            if (chosenEmployee is null)
                return Validation.BadRequest("Funcionário inválido para este cliente.");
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
            RequesterEmployeeId = chosenEmployee?.Id,
            RequesterName = chosenEmployee?.Name ?? body.RequesterName!.Trim(),
            // E-mail confirmado na tela vale (cadastro pode estar sem e-mail);
            // sem confirmação, usa o do cadastro.
            RequesterEmail = !string.IsNullOrWhiteSpace(body.RequesterEmail)
                ? body.RequesterEmail.Trim() : chosenEmployee?.Email,
            RequesterPhone = chosenEmployee?.Phone ??
                (string.IsNullOrWhiteSpace(body.RequesterPhone) ? null : body.RequesterPhone.Trim()),
            RequesterDepartment = chosenEmployee?.Department ??
                (string.IsNullOrWhiteSpace(body.RequesterDepartment) ? null : body.RequesterDepartment.Trim()),
            RequesterRole = chosenEmployee?.Role ??
                (string.IsNullOrWhiteSpace(body.RequesterRole) ? null : body.RequesterRole.Trim()),
            CreatedAt = now,
            UpdatedAt = now
        };
        await SlaService.ApplyDeadlinesAsync(db, ticket, ct);
        await using var protocolTx = await TicketProtocol.AssignAsync(db, ticket, ct);
        db.Tickets.Add(ticket);
        TicketAudit.Add(db, ticket, "created", ticket.RequesterName, null, "Chamado aberto pelo portal.", "portal");
        var knownRequester = chosenEmployee is not null ||
            await EnsureClientEmployeeFromPortalAsync(db, client, ticket, now, ct);
        if (chosenEmployee is not null && ticket.RequesterEmployeeId is null)
            ticket.RequesterEmployeeId = chosenEmployee.Id;
        if (idempotencyKey.Length > 0)
            db.IdempotencyRecords.Add(new IdempotencyRecord
            {
                TenantId = client.TenantId, Scope = idemScope, Key = idempotencyKey,
                RequestHash = SecretTokens.Hash(body.Title + body.RequesterEmail),
                ResourceId = ticket.Id, CreatedAt = now
            });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (idempotencyKey.Length > 0)
        {
            var existing = await db.IdempotencyRecords.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Scope == idemScope && r.Key == idempotencyKey, ct);
            if (existing is not null)
                return Results.Created($"/api/v1/public/tickets/{existing.ResourceId}", new { id = existing.ResourceId });
            throw;
        }
        if (protocolTx is not null)
            await protocolTx.CommitAsync(ct);
        // E-mail p/ solicitante só se já conhecido ou via dispositivo: sem relay p/ endereço arbitrário.
        await notifications.TicketCreatedAsync(ticket, ct, notifyRequester: knownRequester || deviceId is not null);
        return Results.Created($"/api/v1/public/tickets/{ticket.Id}",
            new { ticket.Id, protocol = TicketProtocol.Format(ticket.ProtocolNumber) });
    }

    /// <summary>
    /// Lista chamados do portal. Autorizacao: token do solicitante (enviado
    /// por e-mail) OU agentKey do dispositivo. E-mail digitado sozinho NAO
    /// autoriza mais (era leitura de chamado alheio).
    /// </summary>
    private static async Task<IResult> PublicMyTicketsAsync(
        string? code, int? page, int? pageSize, HttpContext http,
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Código obrigatório.");
        var (agentKey, requesterToken, deviceSession, credError) = PortalCredentials(http);
        if (credError is not null) return credError;
        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.BadRequest("Código inválido.");

        var (device, requesterEmail, authError) = await ResolvePortalAuthAsync(
            db, client, agentKey, requesterToken, deviceSession, ct);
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

        var projected = query.OrderByDescending(t => t.UpdatedAt).ThenByDescending(t => t.Id)
            .Select(t => new PublicMyTicketItemDto(t.Id, t.Title, t.Status, t.CreatedAt, t.UpdatedAt,
                t.ProtocolNumber > 0 ? "#" + t.ProtocolNumber : null));
        return await Pagination.ResultAsync(projected, page, pageSize, http, ct);
    }

    private static async Task<(Device? Device, string? RequesterEmail, IResult? Error)> ResolvePortalAuthAsync(
        VisoHelpDbContext db, Client client, string? agentKey, string? requesterToken,
        string? deviceSession, CancellationToken ct)
    {
        Device? device = null;
        if (!string.IsNullOrWhiteSpace(deviceSession))
        {
            device = await FindDeviceByPortalSessionAsync(db, deviceSession, ct);
            if (device is null || device.ClientId != client.Id)
                return (null, null, Validation.BadRequest(
                    "Sessão do dispositivo expirada. Abra o chamado pelo atalho VisoHelp novamente."));
        }
        var key = agentKey?.Trim() ?? "";
        if (device is null && key.Length > 0)
        {
            device = await FindDeviceByAgentKeyAsync(db, key, ct);
            if (device is null || device.ClientId != client.Id)
                return (null, null, Validation.BadRequest("Agente inválido ou não pertence a este cliente."));
        }

        var requesterEmail = await ResolveRequesterTokenAsync(db, client, requesterToken, ct);
        if (!string.IsNullOrWhiteSpace(requesterToken) && requesterEmail is null && device is null)
            return (null, null, Validation.BadRequest("Código de acesso inválido ou expirado. Peça um novo pelo e-mail."));

        if (device is null && requesterEmail is null)
            return (null, null, Validation.BadRequest(
                "Informe o código de acesso enviado ao seu e-mail ou abra pelo atalho VisoHelp (agente)."));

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
        Guid id, string? code, HttpContext http,
        VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(code).Length == 0)
            return Validation.BadRequest("Código obrigatório.");
        var (agentKey, requesterToken, deviceSession, credError) = PortalCredentials(http);
        if (credError is not null) return credError;
        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, code, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.BadRequest("Código inválido.");

        var (device, requesterEmail, authError) = await ResolvePortalAuthAsync(db, client, agentKey, requesterToken, deviceSession, ct);
        if (authError is not null)
            return authError;

        var ticket = await FindPortalTicketAsync(db, client, id, device, requesterEmail, tracking: false, ct);
        if (ticket is null)
            return Validation.NotFound("Chamado não encontrado.");

        var assigneeName = ticket.AssigneeAnalystId is { } aid
            ? await db.Analysts.AsNoTracking().Where(a => a.Id == aid).Select(a => a.Name).FirstOrDefaultAsync(ct)
            : null;
        var comments = await db.TicketComments.AsNoTracking()
            .Where(c => c.TicketId == id && !c.IsInternalOnly)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new PublicTicketCommentForClientDto(c.Id, c.Body, c.IsFromClient, c.AuthorName, c.CreatedAt))
            .ToListAsync(ct);

        return Results.Ok(new PublicTicketDetailForClientDto(
            ticket.Id, ticket.Title, ticket.ClientProvidedDescription, ticket.Status,
            ticket.Priority, ticket.RequesterName, ticket.CreatedAt, ticket.UpdatedAt, comments,
            ticket.SlaResolutionDueAt, assigneeName,
            ticket.ProtocolNumber > 0 ? TicketProtocol.Format(ticket.ProtocolNumber) : null));
    }

    private static async Task<IResult> PublicTicketCommentFromClientAsync(
        Guid id, PublicTicketCommentCreateRequest body, VisoHelpDbContext db,
        TenantContext tenantContext, TicketNotifications notifications, CancellationToken ct)
    {
        if (NormalizePublicCode(body.PublicCode).Length == 0)
            return Validation.BadRequest("Código público obrigatório.");
        var error = Validation.Required(body.Body, "Mensagem", 4000);
        if (error is not null)
            return Validation.BadRequest(error);

        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, body.PublicCode, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.BadRequest("Código inválido.");

        var (device, requesterEmail, authError) = await ResolvePortalAuthAsync(
            db, client, body.AgentKey, body.RequesterToken, body.DeviceSession, ct);
        if (authError is not null)
            return authError;

        var ticket = await FindPortalTicketAsync(db, client, id, device, requesterEmail, tracking: true, ct);
        if (ticket is null)
            return Validation.NotFound("Chamado não encontrado.");
        if (TicketStatuses.IsTerminal(ticket.Status))
            return Validation.BadRequest("Este chamado está encerrado e não aceita mais mensagens.");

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
        if (ticket.Status == "waiting")
            ticket.Status = "in_progress"; // cliente respondeu: volta pra equipe
        TicketAudit.Add(db, ticket, "client_comment", author, null, "Cliente respondeu pelo portal.", "portal");
        await db.SaveChangesAsync(ct);
        await notifications.TicketUpdatedAsync(ticket, "O cliente respondeu no chamado.", notifyRequester: false, ct);
        return Results.Created($"/api/v1/public/tickets/{id}", new { comment.Id });
    }

    /// <summary>Reabrir pelo portal: mesma autorização de leitura (token ou agente dono).</summary>
    private static async Task<IResult> PublicReopenTicketAsync(
        Guid id, PublicReopenTicketRequest body, VisoHelpDbContext db,
        TenantContext tenantContext, TicketNotifications notifications, CancellationToken ct)
    {
        if (NormalizePublicCode(body.PublicCode).Length == 0)
            return Validation.BadRequest("Código público obrigatório.");
        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, body.PublicCode, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.BadRequest("Código inválido.");
        var (device, requesterEmail, authError) = await ResolvePortalAuthAsync(
            db, client, body.AgentKey, body.RequesterToken, body.DeviceSession, ct);
        if (authError is not null)
            return authError;
        var ticket = await FindPortalTicketAsync(db, client, id, device, requesterEmail, tracking: true, ct);
        if (ticket is null)
            return Validation.NotFound("Chamado não encontrado.");
        var author = string.IsNullOrWhiteSpace(ticket.RequesterName) ? "Cliente" : ticket.RequesterName.Trim();
        var error = await TicketReopen.ApplyAsync(db, ticket, author, null, "portal",
            DateTimeOffset.UtcNow, ct);
        if (error is not null)
            return Validation.BadRequest(error);
        await db.SaveChangesAsync(ct);
        await notifications.TicketUpdatedAsync(ticket,
            "O cliente reabriu o chamado pelo portal.", notifyRequester: false, ct);
        return Results.NoContent();
    }

    /// <summary>
    /// E-mail de entrada (resposta do solicitante). Receptor externo (caixa
    /// IMAP/MX) entrega JSON assinado com HMAC-SHA256 do corpo cru usando
    /// Email:InboundSecret (header X-VisoHelp-Signature). Sem segredo
    /// configurado, o endpoint fica desligado.
    /// </summary>
    private static async Task<IResult> InboundEmailAsync(
        HttpContext http, IConfiguration config, InboundEmailProcessor processor, CancellationToken ct)
    {
        var secret = config["Email:InboundSecret"]?.Trim();
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 16)
            return Validation.NotFound("Recebimento de e-mail não configurado.");
        using var ms = new MemoryStream();
        await http.Request.Body.CopyToAsync(ms, ct);
        var raw = ms.ToArray();
        if (raw.Length == 0 || raw.Length > 1024 * 1024)
            return Validation.BadRequest("Corpo inválido.");
        if (!InboundEmailProcessor.SignatureOk(secret, raw,
                http.Request.Headers["X-VisoHelp-Signature"].ToString()))
            return Results.Unauthorized();
        InboundEmailRequest? body;
        try
        {
            body = JsonSerializer.Deserialize<InboundEmailRequest>(raw,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException)
        {
            return Validation.BadRequest("JSON inválido.");
        }
        if (body is null)
            return Validation.BadRequest("JSON inválido.");
        var result = await processor.ProcessAsync(body.MessageId, body.From, body.To,
            body.Subject, body.TextBody, body.AutoSubmitted, body.Precedence, ct);
        // 200 mesmo em rejeição de conteúdo: receptor não deve reentregar em loop.
        return Results.Ok(new { result.Accepted, result.Status, result.Reason, result.TicketId });
    }

    /// <summary>Portal nunca altera funcionário existente (sem autenticação); só cria se não existir. Devolve se já existia.</summary>
    private static async Task<bool> EnsureClientEmployeeFromPortalAsync(
        VisoHelpDbContext db, Client client, Ticket ticket, DateTimeOffset now, CancellationToken ct)
    {
        var emailLower = NormalizeEmail(ticket.RequesterEmail);
        var existing = await db.ClientEmployees.AsNoTracking().FirstOrDefaultAsync(e =>
            e.ClientId == client.Id && e.Email != null && e.Email.ToLower() == emailLower, ct);
        if (existing is not null)
        {
            ticket.RequesterEmployeeId ??= existing.Id;
            return true;
        }
        var created = new ClientEmployee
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
        };
        db.ClientEmployees.Add(created);
        ticket.RequesterEmployeeId ??= created.Id;
        return false;
    }

    // ---------- Agente Windows ----------

    private static async Task<IResult> AgentSyncAsync(
        AgentSyncRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var error = Validation.First(
            Validation.Required(body.AgentKey, "AgentKey", 200),
            Validation.Required(body.Hostname, "Hostname", 150),
            Validation.Optional(body.Username, "Username", 120),
            Validation.Optional(body.OperatingSystem, "Sistema operacional", 120),
            Validation.Optional(body.IpAddress, "IP", 100),
            Validation.Optional(body.MacAddress, "MAC", 80),
            Validation.Optional(body.ClientName, "Nome do cliente", 200),
            Validation.Optional(body.ClientPublicCode, "Código público do cliente", 20),
            Validation.Optional(body.AntivirusSummary, "Antivírus", 200),
            Validation.Optional(body.CpuSummary, "CPU", 300),
            Validation.Optional(body.GpuSummary, "GPU", 500),
            Validation.Optional(body.DiskSummary, "Disco", 300),
            Validation.Optional(body.AgentVersion, "Versão do agente", 40));
        if (error is not null)
            return Validation.BadRequest(error);
        // Ranges do inventário: valor absurdo é 400, não dado gravado.
        if (body.TotalRamMb is < 0 or > 16_777_216)
            return Validation.BadRequest("TotalRamMb fora do intervalo válido.");
        if (body.TotalDiskGb is < 0 or > 1_000_000)
            return Validation.BadRequest("TotalDiskGb fora do intervalo válido.");
        if (body.FreeDiskGb is < 0 or > 1_000_000)
            return Validation.BadRequest("FreeDiskGb fora do intervalo válido.");
        if (body.CpuTempC is < -50 or > 150)
            return Validation.BadRequest("CpuTempC fora do intervalo válido.");
        if (body.LastOsBootAt is { } boot && boot > DateTimeOffset.UtcNow.AddDays(1))
            return Validation.BadRequest("LastOsBootAt no futuro.");
        if (!string.IsNullOrWhiteSpace(body.IpAddress) &&
            !System.Net.IPAddress.TryParse(body.IpAddress.Trim(), out _))
            return Validation.BadRequest("IP inválido.");
        // Link-local (169.254.x.x) é adaptador sem rede: nunca grava nem
        // sobrescreve o IP real já conhecido (agente antigo mandava isso).
        var reportedIp = string.IsNullOrWhiteSpace(body.IpAddress) ? "" : body.IpAddress.Trim();
        if (reportedIp.StartsWith("169.254.", StringComparison.Ordinal) || reportedIp == "0.0.0.0")
            reportedIp = "";
        var mac = string.IsNullOrWhiteSpace(body.MacAddress) ? "" : body.MacAddress.Trim();
        var macNorm = NormalizeMacForCompare(mac);
        if (mac.Length > 0 && (macNorm.Length != 12 || !macNorm.All(Uri.IsHexDigit)))
            return Validation.BadRequest("MAC inválido.");

        var key = body.AgentKey.Trim();
        var keyHash = SecretTokens.Hash(key);
        var now = DateTimeOffset.UtcNow;

        tenantContext.BypassFilters();
        var device = await db.Devices.FirstOrDefaultAsync(d => d.AgentKeyHash == keyHash, ct);

        Client? linkedClient = null;
        var codeNormalized = NormalizePublicCode(body.ClientPublicCode);
        if (codeNormalized.Length > 0)
        {
            linkedClient = await db.Clients.AsNoTracking()
                .FirstOrDefaultAsync(c => c.PublicCode == codeNormalized, ct);
            if (linkedClient is null)
                return Validation.BadRequest("Código público do cliente inválido.");
        }

        // Sync nunca move dispositivo de cliente/tenant.
        if (device is not null && linkedClient is not null)
        {
            if (device.TenantId != linkedClient.TenantId ||
                (device.ClientId.HasValue && device.ClientId.Value != linkedClient.Id))
                return Validation.Conflict(
                    "Este agente já está vinculado a outro cliente. Rotacione a chave ou desvincule pelo painel (Admin).");
        }

        // SEM adoção por MAC: MAC é atributo de inventário, nunca credencial.
        // Reinstalação = rotação de chave pelo Admin no painel.
        if (device is null)
        {
            if (linkedClient is null)
                return Validation.BadRequest(
                    "Informe o código público do cliente no primeiro sync para vincular o dispositivo à empresa certa.");
            if (!SecretTokens.IsStrongAgentKey(key))
                return Validation.BadRequest(
                    "AgentKey fraca: gere uma chave aleatória com pelo menos 32 caracteres.");
            var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == linkedClient.TenantId, ct);
            if (TenantAccess.BlockedResult(tenant, now) is { } blockedNew)
                return blockedNew;
            tenantContext.SetTenant(linkedClient.TenantId);
            // Quarentena anti-duplicado (reinstalação/perfil novo sem a chave
            // antiga): MAC igual ao de dispositivo ativo do mesmo cliente NÃO
            // adota nem sequestra — nasce "pending" até o Admin fundir/aprovar
            // no painel. MAC é só sinal p/ humano, nunca credencial.
            Guid? duplicateOf = null;
            var siblings = await db.Devices.AsNoTracking()
                .Where(d => d.ClientId == linkedClient.Id && d.AdoptionStatus == "active")
                .Select(d => new { d.Id, d.MacAddress, d.Hostname })
                .ToListAsync(ct);
            foreach (var sib in siblings)
            {
                var sibMac = NormalizeMacForCompare(sib.MacAddress);
                if (macNorm.Length == 12 && sibMac == macNorm)
                {
                    duplicateOf = sib.Id;
                    break;
                }
                if (macNorm.Length == 0 && sibMac.Length == 0 &&
                    string.Equals(sib.Hostname.Trim(), body.Hostname.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    duplicateOf = sib.Id;
                    break;
                }
            }
            device = new Device
            {
                AdoptionStatus = duplicateOf.HasValue ? "pending" : "active",
                PossibleDuplicateOfDeviceId = duplicateOf,
                AgentKeyHash = keyHash,
                TenantId = linkedClient.TenantId,
                ClientId = linkedClient.Id,
                ClientName = linkedClient.Name.Trim(),
                Hostname = body.Hostname.Trim(),
                OperatingSystem = string.IsNullOrWhiteSpace(body.OperatingSystem) ? "Desconhecido" : body.OperatingSystem.Trim(),
                Username = string.IsNullOrWhiteSpace(body.Username) ? "" : body.Username.Trim(),
                IpAddress = reportedIp,
                MacAddress = mac,
                IsOnline = true,
                LastSeenAt = now,
                CreatedAt = now,
                UpdatedAt = now
            };
            ApplyInventory(device, body);
            db.Devices.Add(device);
        }
        else
        {
            var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == device.TenantId, ct);
            if (TenantAccess.BlockedResult(tenant, now) is { } blockedExisting)
                return blockedExisting;
            tenantContext.SetTenant(device.TenantId);
            if (linkedClient is not null && device.ClientId is null)
            {
                device.ClientId = linkedClient.Id;
                device.ClientName = linkedClient.Name.Trim();
            }
            else if (device.ClientId is { } clientId)
            {
                // Nome acompanha renomeação do cliente.
                var clientName = await db.Clients.AsNoTracking()
                    .Where(c => c.Id == clientId).Select(c => c.Name).FirstOrDefaultAsync(ct);
                if (!string.IsNullOrWhiteSpace(clientName))
                    device.ClientName = clientName.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(body.ClientName))
            {
                device.ClientName = body.ClientName.Trim();
            }
            device.Hostname = body.Hostname.Trim();
            if (!string.IsNullOrWhiteSpace(body.OperatingSystem)) device.OperatingSystem = body.OperatingSystem.Trim();
            if (!string.IsNullOrWhiteSpace(body.Username)) device.Username = body.Username.Trim();
            if (reportedIp.Length > 0) device.IpAddress = reportedIp;
            if (!string.IsNullOrWhiteSpace(mac)) device.MacAddress = mac;
            device.IsOnline = true;
            device.LastSeenAt = now;
            device.UpdatedAt = now;
            ApplyInventory(device, body);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Primeiro sync simultâneo com a mesma chave: conflito, não 500.
            return Validation.Conflict("Dispositivo já registrado com esta chave. Tente sincronizar novamente.");
        }
        return Results.Ok(new { device.Id, syncedAt = now, adoptionStatus = device.AdoptionStatus });
    }

    /// <summary>
    /// Atalho/bandeja do agente pede link de uso único p/ abrir o portal já
    /// identificado pelo dispositivo. A chave longa do agente fica no PC:
    /// o navegador recebe só token de 5 min (fragmento #) e depois sessão
    /// de 2 h na aba. Nome de pessoa não é salvo no PC nem no navegador.
    /// </summary>
    private static async Task<IResult> AgentPortalLinkAsync(
        HttpContext http, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        var agentKey = http.Request.Headers["X-Agent-Key"].ToString().Trim();
        if (agentKey.Length == 0)
            return Validation.BadRequest("AgentKey obrigatório (header X-Agent-Key).");
        tenantContext.BypassFilters();
        var device = await FindDeviceByAgentKeyAsync(db, agentKey, ct);
        if (device is null)
            return Validation.BadRequest(
                "Dispositivo não reconhecido ou aguardando aprovação no painel (reinstalação).");
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == device.TenantId, ct);
        if (TenantAccess.BlockedResult(tenant, DateTimeOffset.UtcNow) is { } blocked)
            return blocked;
        tenantContext.SetTenant(device.TenantId);
        var now = DateTimeOffset.UtcNow;
        // Um link vivo por dispositivo: pedir outro invalida o anterior.
        await db.DevicePortalTokens
            .Where(t => t.DeviceId == device.Id && t.Kind == "link" && t.UsedAt == null)
            .ExecuteDeleteAsync(ct);
        var raw = SecretTokens.NewToken();
        db.DevicePortalTokens.Add(new DevicePortalToken
        {
            TenantId = device.TenantId,
            DeviceId = device.Id,
            Kind = "link",
            TokenHash = SecretTokens.Hash(raw),
            ExpiresAt = now.AddMinutes(5),
            CreatedAt = now
        });
        await db.SaveChangesAsync(ct);
        var publicCode = device.ClientId is { } cid
            ? await db.Clients.AsNoTracking().Where(c => c.Id == cid)
                .Select(c => c.PublicCode).FirstOrDefaultAsync(ct)
            : null;
        return Results.Ok(new
        {
            deviceToken = raw,
            expiresAt = now.AddMinutes(5),
            hostname = device.Hostname,
            publicCode
        });
    }

    /// <summary>Troca o link de uso único por sessão do portal do dispositivo (2 h, só na aba).</summary>
    private static async Task<IResult> DevicePortalSessionAsync(
        DevicePortalSessionRequest body, VisoHelpDbContext db, TenantContext tenantContext, CancellationToken ct)
    {
        if (NormalizePublicCode(body.PublicCode).Length == 0 ||
            string.IsNullOrWhiteSpace(body.DeviceToken))
            return Validation.BadRequest("Código e token do dispositivo obrigatórios.");
        var (client, blocked) = await ResolveClientByCodeAsync(db, tenantContext, body.PublicCode, ct);
        if (blocked is not null) return blocked;
        if (client is null)
            return Validation.BadRequest("Código inválido.");
        var now = DateTimeOffset.UtcNow;
        var hash = SecretTokens.Hash(body.DeviceToken.Trim());
        var row = await db.DevicePortalTokens
            .FirstOrDefaultAsync(t => t.Kind == "link" && t.TokenHash == hash &&
                                      t.UsedAt == null && t.ExpiresAt > now, ct);
        if (row is null)
            return Validation.BadRequest("Link do dispositivo expirado. Abra pelo atalho VisoHelp novamente.");
        var device = await db.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == row.DeviceId && d.AdoptionStatus == "active", ct);
        if (device is null || device.ClientId != client.Id)
            return Validation.BadRequest("Dispositivo não pertence a este cliente.");
        // Consumo atômico: o mesmo link não troca duas vezes.
        var consumed = await db.DevicePortalTokens
            .Where(t => t.Id == row.Id && t.UsedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.UsedAt, now), ct);
        if (consumed == 0)
            return Validation.BadRequest("Link do dispositivo já utilizado. Abra pelo atalho VisoHelp novamente.");
        var raw = SecretTokens.NewToken();
        db.DevicePortalTokens.Add(new DevicePortalToken
        {
            TenantId = device.TenantId,
            DeviceId = device.Id,
            Kind = "session",
            TokenHash = SecretTokens.Hash(raw),
            ExpiresAt = now.AddHours(2),
            CreatedAt = now
        });
        await db.SaveChangesAsync(ct);
        return Results.Ok(new
        {
            deviceSession = raw,
            expiresAt = now.AddHours(2),
            hostname = device.Hostname
        });
    }

    private static void ApplyInventory(Device device, AgentSyncRequest body)
    {
        if (body.TotalRamMb.HasValue) device.TotalRamMb = body.TotalRamMb;
        if (body.TotalDiskGb.HasValue) device.TotalDiskGb = body.TotalDiskGb;
        if (body.FreeDiskGb.HasValue) device.FreeDiskGb = body.FreeDiskGb;
        if (body.DiskSummary is not null)
            device.DiskSummary = string.IsNullOrWhiteSpace(body.DiskSummary) ? null : body.DiskSummary.Trim();
        // Campo presente (mesmo vazio) limpa: antivírus removido não fica fantasma.
        if (body.AntivirusSummary is not null)
            device.AntivirusSummary = string.IsNullOrWhiteSpace(body.AntivirusSummary) ? null : body.AntivirusSummary.Trim();
        if (body.CpuSummary is not null)
            device.CpuSummary = string.IsNullOrWhiteSpace(body.CpuSummary) ? null : body.CpuSummary.Trim();
        if (body.GpuSummary is not null)
            device.GpuSummary = string.IsNullOrWhiteSpace(body.GpuSummary) ? null : body.GpuSummary.Trim();
        if (body.LastOsBootAt.HasValue) device.LastOsBootAt = body.LastOsBootAt;
        if (body.CpuTempC.HasValue) device.CpuTempC = body.CpuTempC;
        if (!string.IsNullOrWhiteSpace(body.AgentVersion)) device.AgentVersion = body.AgentVersion.Trim();
    }
}
