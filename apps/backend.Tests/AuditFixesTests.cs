using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VisoHelp.Api.Data;
using VisoHelp.Api.Services;
using Xunit;

namespace VisoHelp.Api.Tests;

/// <summary>Regressões da auditoria de backend 29/12/2026 (P0/P1).</summary>
public class AuditFixesTests(VisoHelpFactory factory) : IClassFixture<VisoHelpFactory>
{
    private async Task MutateDbAsync(Func<VisoHelpDbContext, Task> action)
    {
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().BypassFilters();
        var db = scope.ServiceProvider.GetRequiredService<VisoHelpDbContext>();
        await action(db);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Agente_MacNaoAdotaDispositivo_ChaveFracaRecusada()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Mac SA", "admin@mac.test");
        var (_, code) = await TestClient.CreateClientAsync(client, "Cliente Mac");
        var anon = factory.CreateClient();
        object Sync(string key) => new
        {
            agentKey = key, hostname = "PC-01", username = "user", operatingSystem = "Windows 11",
            ipAddress = "192.168.0.10", macAddress = "00:11:22:33:44:66",
            clientName = (string?)null, clientPublicCode = code,
            totalRamMb = 16384, totalDiskGb = 512, antivirusSummary = "Defender",
            cpuSummary = "i7", gpuSummary = (string?)null, lastOsBootAt = (DateTimeOffset?)null, cpuTempC = 55
        };

        var first = await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync("chave-legitima-forte-0123456789abcd"));
        first.EnsureSuccessStatusCode();
        var deviceId = (await TestClient.ReadJsonAsync(first)).GetProperty("id").GetGuid();

        // Atacante com código público + MAC conhecido + chave nova: NÃO adota o dispositivo.
        var attack = await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync("chave-atacante-forte-0123456789abcd"));
        attack.EnsureSuccessStatusCode(); // vira dispositivo novo, não sequestra o existente
        var attackId = (await TestClient.ReadJsonAsync(attack)).GetProperty("id").GetGuid();
        Assert.NotEqual(deviceId, attackId);

        // Legítimo continua sincronizando com a chave dele.
        (await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync("chave-legitima-forte-0123456789abcd")))
            .EnsureSuccessStatusCode();

        // Chave fraca em dispositivo novo: 400.
        var weak = await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync("a"));
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
    }

    [Fact]
    public async Task TrialVencidoESuspenso_CortamAcessoExistente()
    {
        var (client, signup) = await TestClient.SignupAsync(factory, "Trial SA", "admin@trial.test");
        var tenantId = signup.GetProperty("tenant").GetProperty("id").GetString()!;
        (await client.GetAsync("/api/v1/tickets")).EnsureSuccessStatusCode();

        await MutateDbAsync(async db =>
        {
            var tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId);
            tenant.TrialEndsAt = DateTimeOffset.UtcNow.AddDays(-1);
        });
        var expired = await client.GetAsync("/api/v1/tickets");
        Assert.Equal(HttpStatusCode.Forbidden, expired.StatusCode);
        Assert.Contains("trial_expired", await expired.Content.ReadAsStringAsync());

        var anon = factory.CreateClient();
        var login = await anon.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "admin@trial.test", password = "senha-forte-123" });
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);

        await MutateDbAsync(async db =>
        {
            var tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId);
            tenant.Status = "suspended";
            tenant.TrialEndsAt = DateTimeOffset.UtcNow.AddDays(7);
        });
        var suspended = await client.GetAsync("/api/v1/tickets");
        Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);
        Assert.Contains("tenant_suspended", await suspended.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PapelRebaixado_ValeNaHora_SemEsperarJwtExpirar()
    {
        var (admin, _) = await TestClient.SignupAsync(factory, "Papel SA", "admin@papel.test");
        var (customerId, _) = await TestClient.CreateClientAsync(admin, "Cliente Papel");
        var created = await admin.PostAsJsonAsync("/api/v1/analysts", new
        {
            name = "Segundo Admin", email = "segundo@papel.test", password = "senha-forte-123",
            mustChangePasswordOnNextLogin = false, phone = (string?)null, role = "Admin"
        });
        created.EnsureSuccessStatusCode();
        var analystId = (await TestClient.ReadJsonAsync(created)).GetProperty("id").GetGuid();

        var anon = factory.CreateClient();
        var login = await anon.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "segundo@papel.test", password = "senha-forte-123" });
        var token = (await TestClient.ReadJsonAsync(login)).GetProperty("accessToken").GetString();
        var second = factory.CreateClient();
        second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Admin de verdade: exporta relatório.
        (await second.GetAsync("/api/v1/reports/tickets.csv")).EnsureSuccessStatusCode();

        // Rebaixa: token antigo é revogado (token_version) e novo login não exporta.
        (await admin.PatchAsJsonAsync($"/api/v1/analysts/{analystId}", new { role = "Analista" }))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/v1/tickets")).StatusCode);

        var relogin = await anon.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "segundo@papel.test", password = "senha-forte-123" });
        var newToken = (await TestClient.ReadJsonAsync(relogin)).GetProperty("accessToken").GetString();
        second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await second.GetAsync("/api/v1/reports/tickets.csv")).StatusCode);
        // Código público mascarado p/ analista comum.
        var clients = await TestClient.ReadJsonAsync(await second.GetAsync("/api/v1/clients"));
        Assert.Equal("****", clients[0].GetProperty("publicCode").GetString());
        _ = customerId;
    }

    [Fact]
    public async Task ServiceKey_ReadOnlyNaoEscreve_EscopoInvalido400()
    {
        var (admin, _) = await TestClient.SignupAsync(factory, "Scope SA", "admin@scope.test");
        var (customerId, _) = await TestClient.CreateClientAsync(admin, "Cliente Scope");

        var badScope = await admin.PostAsJsonAsync("/api/v1/admin/service-keys",
            new { name = "X", scopes = "admin-total" });
        Assert.Equal(HttpStatusCode.BadRequest, badScope.StatusCode);

        var created = await admin.PostAsJsonAsync("/api/v1/admin/service-keys",
            new { name = "Leitura", scopes = "read-only" });
        created.EnsureSuccessStatusCode();
        var apiKey = (await TestClient.ReadJsonAsync(created)).GetProperty("apiKey").GetString();
        var service = factory.CreateClient();
        service.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        (await service.GetAsync("/api/v1/tickets")).EnsureSuccessStatusCode();
        var write = await service.PostAsJsonAsync("/api/v1/tickets", new
        {
            title = "Não pode", clientMessage = "x", internalNotes = (string?)null,
            priority = "low", clientId = customerId, deviceId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    [Fact]
    public async Task Portal_NaoSobrescreveFuncionario_ClienteDuplicado409_FiltroDesconhecido400()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Portal2 SA", "admin@portal2.test");
        var (customerId, code) = await TestClient.CreateClientAsync(client, "Cliente Portal2");
        var employee = await client.PostAsJsonAsync($"/api/v1/clients/{customerId}/employees", new
        {
            name = "Funcionário Real", department = "TI", role = "Analista",
            email = "real@cliente.test", phone = "31999990000", isPrimary = true
        });
        employee.EnsureSuccessStatusCode();

        var anon = factory.CreateClient();
        var created = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "Ajuda", clientMessage = "preciso",
            requesterName = "Nome Falso", requesterEmail = "real@cliente.test",
            requesterPhone = "11000000000", requesterDepartment = "Fraude",
            requesterRole = "CEO", agentKey = (string?)null
        });
        created.EnsureSuccessStatusCode();

        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/clients/{customerId}"));
        var emp = detail.GetProperty("employees")[0];
        Assert.Equal("Funcionário Real", emp.GetProperty("name").GetString());
        Assert.Equal("TI", emp.GetProperty("department").GetString());

        // Cliente duplicado por e-mail: 409.
        var c1 = await client.PostAsJsonAsync("/api/v1/clients",
            new { name = "Dup Um", email = "dup@cliente.test", phone = (string?)null });
        c1.EnsureSuccessStatusCode();
        var c2 = await client.PostAsJsonAsync("/api/v1/clients",
            new { name = "Dup Dois", email = "DUP@cliente.test", phone = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, c2.StatusCode);

        // Filtro desconhecido não é ignorado; filtro válido filtra.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync("/api/v1/tickets?filtroInventado=x")).StatusCode);
        var filtered = await TestClient.ReadJsonAsync(
            await client.GetAsync("/api/v1/tickets?status=closed"));
        Assert.Equal(0, filtered.GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync("/api/v1/tickets?status=INVALIDO")).StatusCode);
    }

    [Fact]
    public async Task Signup_SlugReservado_E_AdminNaoMaster()
    {
        var anon = factory.CreateClient();
        var reserved = await anon.PostAsJsonAsync("/api/v1/auth/signup", new
        {
            companyName = "Suporte", adminName = "Golpe", email = "golpe@x.test", password = "senha-forte-123"
        });
        Assert.Equal(HttpStatusCode.Conflict, reserved.StatusCode);

        var (client, signup) = await TestClient.SignupAsync(factory, "Master SA", "admin@master.test");
        Assert.False(signup.GetProperty("analyst").GetProperty("isMaster").GetBoolean());
        _ = client;
    }

    [Fact]
    public async Task CsvInjectionNeutralizado_E_AssigneeInexistente400()
    {
        var (admin, _) = await TestClient.SignupAsync(factory, "Csv SA", "admin@csv.test");
        var (customerId, _) = await TestClient.CreateClientAsync(admin, "Cliente Csv");
        var ticketId = await TestClient.CreateTicketAsync(admin, customerId, "=2+5+cmd|' /C calc'!A0");

        var csv = await (await admin.GetAsync("/api/v1/reports/tickets.csv")).Content.ReadAsStringAsync();
        Assert.Contains("'=2+5", csv);

        var badAssignee = await admin.PatchAsJsonAsync($"/api/v1/tickets/{ticketId}",
            new { assigneeAnalystId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, badAssignee.StatusCode);
        var zeroAssignee = await admin.PatchAsJsonAsync($"/api/v1/tickets/{ticketId}",
            new { assigneeAnalystId = Guid.Empty });
        Assert.Equal(HttpStatusCode.BadRequest, zeroAssignee.StatusCode);
    }

    [Fact]
    public async Task HeadersSeguranca_E_RotaApiDesconhecida404Json()
    {
        var anon = factory.CreateClient();
        var health = await anon.GetAsync("/api/health");
        health.EnsureSuccessStatusCode();
        Assert.Equal("nosniff", health.Headers.GetValues("X-Content-Type-Options").First());
        Assert.True(health.Headers.Contains("X-Correlation-Id"));

        var notFound = await anon.GetAsync("/api/v1/nao-existe");
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        Assert.Contains("not_found", await notFound.Content.ReadAsStringAsync());

        var ready = await anon.GetAsync("/api/health/ready");
        ready.EnsureSuccessStatusCode();
    }
}
