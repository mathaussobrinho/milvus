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

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.PropertyNameCaseInsensitive = true;
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddPolicy("local-dev", policy =>
    {
        var configured = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
        var origins = (configured is { Length: > 0 }
                ? configured
                : new[]
                {
                    "http://localhost:3000",
                    "http://127.0.0.1:3000",
                    "http://localhost:5173",
                    "http://127.0.0.1:5173",
                    "http://localhost:8081",
                    "https://app.dizparo.com.br"
                })
            .Select(static o => o.Trim())
            .Where(static o => o.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (origins.Length == 0)
            origins = new[] { "https://app.dizparo.com.br" };

        policy
            .WithOrigins(origins)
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
        "ConnectionStrings:Postgres nao configurada. Defina via ambiente " +
        "(ConnectionStrings__Postgres) ou `dotnet user-secrets` em Development.");

builder.Services.AddScoped<TenantContext>();
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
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
        "Jwt:Key nao configurada ou com menos de 32 caracteres. Defina via ambiente " +
        "(Jwt__Key) ou `dotnet user-secrets` em Development.");
// JWT de analista ou chave de servico (Bearer vh_live_...), conforme o token.
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = "JwtOrServiceKey";
        options.DefaultChallengeScheme = "JwtOrServiceKey";
    })
    .AddPolicyScheme("JwtOrServiceKey", "JWT ou chave de servico", options =>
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
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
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
    // API autenticada (JWT ou chave de servico): limite por credencial/IP.
    options.AddPolicy("api", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Request.Headers.Authorization.ToString() is { Length: > 0 } auth
            ? SecretTokens.Hash(auth)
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

// CORS deve ficar depois de UseRouting e antes de Auth (preflight OPTIONS com DELETE + Authorization).
app.UseRouting();
app.UseCors("local-dev");
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

// Atras de proxy confiavel (TRUST_PROXY=true), usa X-Forwarded-For no rate limit.
if (string.Equals(app.Configuration["TrustProxy"], "true", StringComparison.OrdinalIgnoreCase))
{
    app.UseForwardedHeaders(new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
    {
        ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor |
                           Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
    });
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantMiddleware>();

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "ok",
    app = "VisoHelp.Api",
    timestamp = DateTimeOffset.UtcNow
}));

app.MapV1Endpoints();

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
    await ClientPublicCodeHelper.BackfillMissingCodesAsync(db);

    if (app.Environment.IsDevelopment() && !await db.Devices.AnyAsync())
    {
        var demoDevice = new Device
        {
            AgentKey = "demo-seed-device",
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
                Title = "Impressora offline na recepcao",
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
