using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace VisoHelp.Api.Tests;

public class AgentInventoryAdoptionTests(VisoHelpFactory factory) : IClassFixture<VisoHelpFactory>
{
    private static object Sync(string key, string code, string mac, string ip = "192.168.0.10",
        string hostname = "RECEPCAO-01") => new
    {
        agentKey = key, hostname, username = "recepcao", operatingSystem = "Microsoft Windows 11 Pro (build 26100)",
        ipAddress = ip, macAddress = mac,
        clientName = (string?)null, clientPublicCode = code,
        totalRamMb = 16384, totalDiskGb = 476, freeDiskGb = 210,
        diskSummary = "SSD NVMe · Samsung SSD 970 EVO",
        antivirusSummary = "Microsoft Defender Antivirus (ativo)",
        cpuSummary = "Intel Core i5-12400", gpuSummary = "Intel UHD Graphics 730",
        lastOsBootAt = (DateTimeOffset?)null, cpuTempC = 52, agentVersion = "1.2.0"
    };

    [Fact]
    public async Task Sync_InventarioCompleto_LinkLocalNaoSobrescreveIp()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Inventario SA", "admin@inventario.test");
        var (_, code) = await TestClient.CreateClientAsync(client, "Hotel Inventario");
        var anon = factory.CreateClient();
        const string key = "chave-inventario-forte-0123456789ab";

        var first = await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync(key, code, "AA:BB:CC:DD:EE:01"));
        first.EnsureSuccessStatusCode();
        var deviceId = (await TestClient.ReadJsonAsync(first)).GetProperty("id").GetGuid();

        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/devices/{deviceId}"));
        Assert.Equal(210, detail.GetProperty("freeDiskGb").GetInt32());
        Assert.Contains("SSD NVMe", detail.GetProperty("diskSummary").GetString());
        Assert.Equal("active", detail.GetProperty("adoptionStatus").GetString());
        Assert.Equal("1.2.0", detail.GetProperty("agentVersion").GetString());

        // Agente antigo/adaptador sem rede manda link-local: IP real fica.
        var second = await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync(key, code, "AA:BB:CC:DD:EE:01", ip: "169.254.10.20"));
        second.EnsureSuccessStatusCode();
        var detail2 = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/devices/{deviceId}"));
        Assert.Equal("192.168.0.10", detail2.GetProperty("ipAddress").GetString());
    }

    [Fact]
    public async Task Reinstalacao_MesmoMac_Quarentena_AdminFundeSemPerderHistorico()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Quarentena SA", "admin@quarentena.test");
        var (_, code) = await TestClient.CreateClientAsync(client, "Hotel Quarentena");
        var anon = factory.CreateClient();
        const string oldKey = "chave-antiga-forte-0123456789abcdef";
        const string newKey = "chave-nova-forte-0123456789abcdef00";

        var first = await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync(oldKey, code, "AA:BB:CC:DD:EE:02"));
        var deviceId = (await TestClient.ReadJsonAsync(first)).GetProperty("id").GetGuid();

        // Chamado aberto pelo dispositivo antigo (historico a preservar).
        var ticket = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "Impressora", clientMessage = "nao imprime",
            requesterName = "Recepcionista", requesterEmail = "recepcao@hotel.test",
            requesterPhone = (string?)null, requesterDepartment = (string?)null,
            requesterRole = (string?)null, agentKey = oldKey
        });
        ticket.EnsureSuccessStatusCode();

        // Reinstalacao: chave nova, mesmo MAC -> quarentena, nao adota sozinho.
        var reinstall = await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync(newKey, code, "aa-bb-cc-dd-ee-02"));
        reinstall.EnsureSuccessStatusCode();
        var reinstallJson = await TestClient.ReadJsonAsync(reinstall);
        var pendingId = reinstallJson.GetProperty("id").GetGuid();
        Assert.NotEqual(deviceId, pendingId);
        Assert.Equal("pending", reinstallJson.GetProperty("adoptionStatus").GetString());

        var pendingDetail = await TestClient.ReadJsonAsync(
            await client.GetAsync($"/api/v1/devices/{pendingId}"));
        Assert.Equal(deviceId, pendingDetail.GetProperty("possibleDuplicateOfDeviceId").GetGuid());

        // Quarentena nao abre portal nem lista chamados (sem sequestro por MAC).
        var linkReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/agent/portal-link");
        linkReq.Headers.Add("X-Agent-Key", newKey);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.SendAsync(linkReq)).StatusCode);
        var listReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/public/my-tickets?code={code}");
        listReq.Headers.Add("X-Agent-Key", newKey);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.SendAsync(listReq)).StatusCode);

        // Admin funde: chave nova passa a valer no dispositivo antigo.
        var merge = await client.PostAsJsonAsync(
            $"/api/v1/devices/{pendingId}/approve-adoption",
            new { mergeIntoDeviceId = deviceId });
        merge.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/devices/{pendingId}")).StatusCode);

        var syncAfter = await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync(newKey, code, "AA:BB:CC:DD:EE:02"));
        syncAfter.EnsureSuccessStatusCode();
        Assert.Equal(deviceId,
            (await TestClient.ReadJsonAsync(syncAfter)).GetProperty("id").GetGuid());

        // Historico continua no dispositivo fundido.
        var listReq2 = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/public/my-tickets?code={code}");
        listReq2.Headers.Add("X-Agent-Key", newKey);
        var mine = await TestClient.ReadJsonAsync(await anon.SendAsync(listReq2));
        Assert.Equal(1, mine.GetArrayLength());
    }

    [Fact]
    public async Task Quarentena_AprovarComoNovo_E_Rejeitar()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Adocao SA", "admin@adocao.test");
        var (_, code) = await TestClient.CreateClientAsync(client, "Hotel Adocao");
        var anon = factory.CreateClient();

        await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync("chave-base-forte-0123456789abcdef00", code, "AA:BB:CC:DD:EE:03"));
        var p1 = await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync("chave-p1-forte-0123456789abcdef0000", code, "AA:BB:CC:DD:EE:03", hostname: "RECEPCAO-02"));
        var p1Id = (await TestClient.ReadJsonAsync(p1)).GetProperty("id").GetGuid();
        var approve = await client.PostAsJsonAsync(
            $"/api/v1/devices/{p1Id}/approve-adoption", new { mergeIntoDeviceId = (Guid?)null });
        approve.EnsureSuccessStatusCode();
        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/devices/{p1Id}"));
        Assert.Equal("active", detail.GetProperty("adoptionStatus").GetString());

        var p2 = await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync("chave-p2-forte-0123456789abcdef0000", code, "AA:BB:CC:DD:EE:03", hostname: "RECEPCAO-03"));
        var p2Id = (await TestClient.ReadJsonAsync(p2)).GetProperty("id").GetGuid();
        var reject = await client.PostAsync($"/api/v1/devices/{p2Id}/reject-adoption", null);
        Assert.Equal(HttpStatusCode.NoContent, reject.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/devices/{p2Id}")).StatusCode);
    }

    [Fact]
    public async Task Portal_LinkUsoUnico_SessaoDoDispositivoAbreEListaChamado()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "PortalDisp SA", "admin@portaldisp.test");
        var (_, code) = await TestClient.CreateClientAsync(client, "Hotel Portal");
        var anon = factory.CreateClient();
        const string key = "chave-portal-forte-0123456789abcdef";
        await anon.PostAsJsonAsync("/api/v1/agent/sync",
            Sync(key, code, "AA:BB:CC:DD:EE:04"));

        var linkReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/agent/portal-link");
        linkReq.Headers.Add("X-Agent-Key", key);
        var linkRes = await anon.SendAsync(linkReq);
        linkRes.EnsureSuccessStatusCode();
        var deviceToken = (await TestClient.ReadJsonAsync(linkRes))
            .GetProperty("deviceToken").GetString();

        var exchange = await anon.PostAsJsonAsync("/api/v1/public/device-portal-session",
            new { publicCode = code, deviceToken });
        exchange.EnsureSuccessStatusCode();
        var session = (await TestClient.ReadJsonAsync(exchange))
            .GetProperty("deviceSession").GetString();
        Assert.False(string.IsNullOrWhiteSpace(session));

        // Link e de uso unico.
        var reuse = await anon.PostAsJsonAsync("/api/v1/public/device-portal-session",
            new { publicCode = code, deviceToken });
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);

        // Sessao identifica o dispositivo no chamado, sem nome salvo no PC.
        var created = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "Wi-Fi caiu", clientMessage = "recepcao sem rede",
            requesterName = "Recepcionista da noite", requesterEmail = "noite@hotel.test",
            requesterPhone = (string?)null, requesterDepartment = (string?)null,
            requesterRole = (string?)null, agentKey = (string?)null, deviceSession = session
        });
        created.EnsureSuccessStatusCode();

        var listReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/public/my-tickets?code={code}");
        listReq.Headers.Add("X-Device-Session", session);
        var mine = await TestClient.ReadJsonAsync(await anon.SendAsync(listReq));
        Assert.Equal(1, mine.GetArrayLength());

        // Credencial em query continua proibida.
        var queryCred = await anon.GetAsync(
            $"/api/v1/public/my-tickets?code={code}&deviceToken={deviceToken}");
        Assert.Equal(HttpStatusCode.BadRequest, queryCred.StatusCode);
    }
}
