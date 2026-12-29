using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;
using VisoHelp.Api.Endpoints;
using VisoHelp.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    // Corpo máximo 2 MB (avatar em data URL é o maior payload legítimo).
    options.Limits.MaxRequestBodySize = 2 * 1024 * 1024;
});

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.PropertyNameCaseInsensitive = true;
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddPolicy("visohelp", policy =>
    {
        var configured = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        var origins = configured
            .Select(static o => o.Trim())
            .Where(static o => o.Length > 0)
            .Concat(builder.Environment.IsDevelopment()
                ? new[]
                {
                    "http://localhost:3000", "http://127.0.0.1:3000",
                    "http://localhost:5173", "http://127.0.0.1:5173",
                    "http://localhost:8081"
                }
                : Array.Empty<string>())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        // Sem origem configurada em produção: nenhuma origem cross-site liberada
        // (front same-origin via proxy continua funcionando).
        if (origins.Length > 0)
            policy.WithOrigins(origins);
        policy
            .AllowAnyHeader()
            .AllowAnyMethod()
            .SetPreflightMaxAge(TimeSpan.FromHours(1));
    });
});

// Segredos so via ambiente/user-secrets (Fase 0); nada versionado.
// Falhar cedo e com mensagem clara em vez de subir inseguro ou quebrar no login.
var connectionString = builder.Configuration.GetConnectionString("Postgres");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException(
        "ConnectionStrings:Postgres não configurada. Defina via ambiente " +
        "(ConnectionStrings__Postgres) ou `dotnet user-secrets` em Development.");

builder.Services.AddScoped<TenantContext>();
builder.Services.AddScoped<IEmailSender, OutboxEmailSender>();
builder.Services.AddHostedService<EmailOutboxWorker>();
builder.Services.AddScoped<EmailReplyTokens>();
builder.Services.AddScoped<InboundEmailProcessor>();
builder.Services.AddScoped<TicketNotifications>();
builder.Services.AddHostedService<SlaAlertWorker>();
builder.Services.AddDbContext<VisoHelpDbContext>(options =>
{
    // Postgres em producao; Sqlite so para testes/dev local (Database:Provider).
    if (string.Equals(builder.Configuration["Database:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase))
        options.UseSqlite(connectionString);
    else
        options.UseNpgsql(connectionString);
});

builder.Services.AddSingleton<JwtTokenIssuer>();
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"] ?? "";
if (jwtKey.Length < 32)
    throw new InvalidOperationException(
        "Jwt:Key não configurada ou com menos de 32 caracteres. Defina via ambiente " +
        "(Jwt__Key) ou `dotnet user-secrets` em Development.");
// JWT de analista ou chave de serviço (Bearer vh_live_...), conforme o token.
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = "JwtOrServiceKey";
        options.DefaultChallengeScheme = "JwtOrServiceKey";
    })
    .AddPolicyScheme("JwtOrServiceKey", "JWT ou chave de serviço", options =>
    {
        options.ForwardDefaultSelector = ctx =>
        {
            var header = ctx.Request.Headers.Authorization.ToString();
            return header.StartsWith("Bearer vh_", StringComparison.OrdinalIgnoreCase)
                ? ServiceKeyAuthenticationHandler.SchemeName
                : JwtBearerDefaults.AuthenticationScheme;
        };
    })
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ServiceKeyAuthenticationHandler>(
        ServiceKeyAuthenticationHandler.SchemeName, _ => { })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"] ?? "VisoHelp",
            ValidAudience = jwtSection["Audience"] ?? "VisoHelp.Web",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(2)
        };
    });
builder.Services.AddAuthorization(options =>
{
    // RBAC minimo (Fase 0): Admin = analista master; Analista = demais
    // analistas autenticados; Cliente = portal publico (sem JWT, Fase 1).
    options.AddPolicy("AdminOnly", policy => policy.RequireAssertion(ctx =>
        ctx.User.HasClaim("role", AnalystRoles.Admin) ||
        ctx.User.HasClaim("is_master", "true")));
    options.AddPolicy("AnalistaOuAdmin", policy => policy.RequireAuthenticatedUser());
});

// Rate limit por IP nos endpoints publicos (Fase 0). Atras de proxy reverso,
// o IP visto e o do proxy se X-Forwarded-For nao for confiavel/configurado.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimits:AuthPerMinute", 10),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.AddPolicy("public", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimits:PublicPerMinute", 60),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // API autenticada: partição por identidade autenticada (trocar header não troca o balde);
    // sem autenticação, por IP.
    options.AddPolicy("api", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.Identity?.IsAuthenticated == true
            ? $"user:{ctx.User.FindFirst("tenant_id")?.Value}:{ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value}"
            : ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimits:ApiPerMinute", 300),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.AddPolicy("agent", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimits:AgentPerMinute", 120),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Erro não tratado: JSON genérico + correlation id (nunca 500 sem corpo).
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var correlationId = context.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
    var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Unhandled");
    if (feature?.Error is not null)
        logger.LogError(feature.Error, "Erro não tratado {CorrelationId} {Method} {Path}",
            correlationId, context.Request.Method, context.Request.Path);
    context.Response.StatusCode = feature?.Error switch
    {
        Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException => StatusCodes.Status409Conflict,
        Microsoft.EntityFrameworkCore.DbUpdateException => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status500InternalServerError
    };
    await context.Response.WriteAsJsonAsync(new
    {
        error = context.Response.StatusCode == StatusCodes.Status409Conflict
            ? "Conflito de concorrência/duplicidade. Recarregue e tente novamente."
            : "Erro interno. Tente novamente em instantes.",
        code = context.Response.StatusCode == StatusCodes.Status409Conflict ? "conflict" : "internal_error",
        correlationId
    });
}));

// Headers de segurança + correlation id em toda resposta da API.
app.Use(async (context, next) =>
{
    var correlationId = Guid.NewGuid().ToString("N");
    context.Items["CorrelationId"] = correlationId;
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers["X-Correlation-Id"] = correlationId;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        if (context.Request.Path.StartsWithSegments("/api"))
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        if (!app.Environment.IsDevelopment())
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        return Task.CompletedTask;
    });
    await next();
});

app.UseRouting();
app.UseCors("visohelp");
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

// Atrás de proxy confiável (TrustProxy=true): X-Forwarded-For p/ rate limit.
// Sem TrustProxy:KnownNetworks, confia em qualquer proxy (só ligue atrás do
// nginx com a porta da API fechada/localhost). Com redes configuradas
// (ex.: 172.16.0.0/12 da rede Docker), só elas são confiáveis.
if (string.Equals(app.Configuration["TrustProxy"], "true", StringComparison.OrdinalIgnoreCase))
{
    var forwarded = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
    {
        ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor |
                           Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
    };
    var knownNetworks = app.Configuration.GetSection("TrustProxy:KnownNetworks").Get<string[]>() ?? [];
    if (knownNetworks.Length == 0)
    {
        forwarded.KnownProxies.Clear();
        forwarded.KnownNetworks.Clear();
    }
    else
    {
        foreach (var cidr in knownNetworks)
        {
            var parts = cidr.Split('/');
            if (parts.Length == 2 && System.Net.IPAddress.TryParse(parts[0], out var ip) &&
                int.TryParse(parts[1], out var prefix))
                forwarded.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(ip, prefix));
        }
    }
    app.UseForwardedHeaders(forwarded);
}

app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<TenantMiddleware>(); // antes da autorização: papel vem do banco
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "ok",
    app = "VisoHelp.Api",
    timestamp = DateTimeOffset.UtcNow
}));
app.MapGet("/api/health/ready", async (VisoHelpDbContext db, CancellationToken ct) =>
{
    try
    {
        var canConnect = await db.Database.CanConnectAsync(ct);
        return canConnect
            ? Results.Ok(new { status = "ready", database = "ok" })
            : Results.Json(new { status = "not_ready", database = "unreachable" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch
    {
        return Results.Json(new { status = "not_ready", database = "unreachable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapV1Endpoints();
app.MapFallback("/api/{*path}", () =>
    Results.Json(new { error = "Rota não encontrada.", code = "not_found" },
        statusCode: StatusCodes.Status404NotFound));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<VisoHelpDbContext>();
    var bootLogger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
        .CreateLogger("MasterAnalyst");

    scope.ServiceProvider.GetRequiredService<TenantContext>().BypassFilters();
    if (string.Equals(app.Configuration["Database:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase))
        await db.Database.EnsureCreatedAsync();
    else if (app.Environment.IsDevelopment())
        await db.Database.MigrateAsync();

    await MasterAnalystBootstrap.EnsureMasterAnalystAsync(db, app.Configuration, bootLogger);
    await ClientPublicCodeHelper.BackfillMissingCodesAsync(db, bootLogger);

    // Backfill de prazos SLA de chamados abertos legados (sem prazo = sem alerta).
    var legacyTickets = await db.Tickets
        .Where(x => x.Status != "resolved" && x.Status != "closed" &&
                    (x.SlaFirstResponseDueAt == null || x.SlaResolutionDueAt == null))
        .OrderBy(x => x.CreatedAt).Take(1000).ToListAsync();
    foreach (var legacy in legacyTickets)
        await SlaService.ApplyDeadlinesAsync(db, legacy);
    if (legacyTickets.Count > 0)
    {
        await db.SaveChangesAsync();
        bootLogger.LogInformation("Backfill de prazos SLA em {Count} chamado(s) legado(s).", legacyTickets.Count);
    }

    // Seed demo só com flag explícita (nunca por ser Development exposto).
    if (app.Environment.IsDevelopment() &&
        string.Equals(app.Configuration["SeedDemo"], "true", StringComparison.OrdinalIgnoreCase) &&
        !await db.Devices.AnyAsync())
    {
        var demoDevice = new Device
        {
            AgentKeyHash = SecretTokens.Hash("demo-seed-device-chave-local-apenas"),
            TenantId = "default",
            ClientName = "Cliente Demo",
            Hostname = "DEMO-WIN-01",
            OperatingSystem = "Microsoft Windows 11",
            Username = "usuario.demo",
            IpAddress = "192.168.1.10",
            MacAddress = "00:1A:2B:3C:4D:01",
            IsOnline = true,
            LastSeenAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Devices.Add(demoDevice);
        db.Tickets.AddRange(
            new Ticket
            {
                TenantId = "default",
                Title = "Impressora offline na recepção",
                Status = "open",
                Priority = "high",
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            },
            new Ticket
            {
                TenantId = "default",
                Title = "VPN lenta para home office",
                Status = "in_progress",
                Priority = "medium",
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();

        db.DeviceAlerts.Add(new DeviceAlert
        {
            TenantId = "default",
            DeviceId = demoDevice.Id,
            Level = "high",
            Message = "Uso de disco acima de 85%",
            IsResolved = false,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }
}

app.Run();

// Para testes de integracao (WebApplicationFactory).
public partial class Program;
