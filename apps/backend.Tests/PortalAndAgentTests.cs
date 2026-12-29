using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace VisoHelp.Api.Tests;

public class PortalAndAgentTests(VisoHelpFactory factory) : IClassFixture<VisoHelpFactory>
{
    [Fact]
    public async Task Portal_EmailDigitadoNaoLeChamadoAlheio_TokenLe()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Portal SA", "admin@portal.test");
        var (_, code) = await TestClient.CreateClientAsync(client, "Cliente Portal");
        var anon = factory.CreateClient();

        var created = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "Sem internet", clientMessage = "caiu tudo",
            requesterName = "Joao", requesterEmail = "joao@cliente.test",
            requesterPhone = (string?)null, requesterDepartment = (string?)null,
            requesterRole = (string?)null, agentKey = (string?)null
        });
        created.EnsureSuccessStatusCode();
        var ticketId = (await TestClient.ReadJsonAsync(created)).GetProperty("id").GetGuid();

        // So com codigo + e-mail digitado: nao lista nem le.
        var byEmail = await anon.GetAsync($"/api/v1/public/my-tickets?code={code}&email=joao@cliente.test");
        Assert.Equal(HttpStatusCode.BadRequest, byEmail.StatusCode);
        var detailByEmail = await anon.GetAsync($"/api/v1/public/tickets/{ticketId}?code={code}&email=joao@cliente.test");
        Assert.Equal(HttpStatusCode.BadRequest, detailByEmail.StatusCode);

        // Token emitido (em dev volta na resposta; em producao vai por e-mail).
        var access = await anon.PostAsJsonAsync("/api/v1/public/requester-access",
            new { publicCode = code, email = "joao@cliente.test" });
        access.EnsureSuccessStatusCode();
        var token = (await TestClient.ReadJsonAsync(access)).GetProperty("devRequesterToken").GetString();

        var mineRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/public/my-tickets?code={code}");
        mineRequest.Headers.Add("X-Requester-Token", token);
        var mine = await TestClient.ReadJsonAsync(await anon.SendAsync(mineRequest));
        Assert.Equal(1, mine.GetArrayLength());

        var comment = await anon.PostAsJsonAsync($"/api/v1/public/tickets/{ticketId}/comments", new
        {
            publicCode = code, body = "Voltou aqui, obrigado!",
            agentKey = (string?)null, requesterEmail = (string?)null, requesterToken = token
        });
        Assert.Equal(HttpStatusCode.Created, comment.StatusCode);

        // Token de outro e-mail nao le este chamado.
        var otherAccess = await anon.PostAsJsonAsync("/api/v1/public/requester-access",
            new { publicCode = code, email = "outra@cliente.test" });
        var otherJson = await TestClient.ReadJsonAsync(otherAccess);
        Assert.False(otherJson.TryGetProperty("devRequesterToken", out _));
    }

    [Fact]
    public async Task Agente_SyncNaoMoveDispositivo_ChaveMascaradaERotacao()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Agente SA", "admin@agente.test");
        var (_, code1) = await TestClient.CreateClientAsync(client, "Cliente Um");
        var (_, code2) = await TestClient.CreateClientAsync(client, "Cliente Dois");
        var anon = factory.CreateClient();

        object Sync(string key, string code) => new
        {
            agentKey = key, hostname = "PC-01", username = "user", operatingSystem = "Windows 11",
            ipAddress = "192.168.0.10", macAddress = "00:11:22:33:44:55",
            clientName = (string?)null, clientPublicCode = code,
            totalRamMb = 16384, totalDiskGb = 512, antivirusSummary = "Defender",
            cpuSummary = "i7", gpuSummary = (string?)null, lastOsBootAt = (DateTimeOffset?)null, cpuTempC = 55
        };

        var first = await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync("chave-agente-forte-0123456789abcdef", code1));
        first.EnsureSuccessStatusCode();
        var deviceId = (await TestClient.ReadJsonAsync(first)).GetProperty("id").GetGuid();

        // Mesmo agentKey com codigo de outro cliente: conflito, nao move.
        var move = await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync("chave-agente-forte-0123456789abcdef", code2));
        Assert.Equal(HttpStatusCode.Conflict, move.StatusCode);

        // Detalhe mascara a chave.
        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/devices/{deviceId}"));
        Assert.StartsWith("****", detail.GetProperty("agentKey").GetString());
        Assert.True(detail.GetProperty("isOnline").GetBoolean());

        // Rotacao (Admin) devolve a nova chave uma vez; antiga para de valer pro portal.
        var rotate = await client.PostAsync($"/api/v1/devices/{deviceId}/rotate-agent-key", null);
        rotate.EnsureSuccessStatusCode();
        var newKey = (await TestClient.ReadJsonAsync(rotate)).GetProperty("agentKey").GetString();
        Assert.NotEqual("chave-agente-forte-0123456789abcdef", newKey);
        var syncNew = await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync(newKey!, code1));
        syncNew.EnsureSuccessStatusCode();

        // Rotacao do codigo publico invalida o antigo.
        var clients = await TestClient.ReadJsonAsync(await client.GetAsync("/api/v1/clients"));
        var clienteUmId = clients.EnumerateArray().First(c => c.GetProperty("name").GetString() == "Cliente Um")
            .GetProperty("id").GetGuid();
        var rotateCode = await client.PostAsync($"/api/v1/clients/{clienteUmId}/rotate-public-code", null);
        rotateCode.EnsureSuccessStatusCode();
        var newCode = (await TestClient.ReadJsonAsync(rotateCode)).GetProperty("publicCode").GetString();
        Assert.NotEqual(code1, newCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await anon.GetAsync($"/api/v1/public/client-by-code?code={code1}")).StatusCode);
    }

    [Fact]
    public async Task Agente_SyncGravaVersao_AgenteAntigoSemVersaoContinua()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Versao SA", "admin@versao.test");
        var (_, code) = await TestClient.CreateClientAsync(client, "Cliente Versao");
        var anon = factory.CreateClient();
        const string key = "chave-versao-forte-0123456789abcdef";

        object Sync(string? agentVersion) => new
        {
            agentKey = key, hostname = "PC-VERSAO", username = "user", operatingSystem = "Windows 11",
            ipAddress = "192.168.0.20", macAddress = "00:11:22:33:44:66",
            clientName = (string?)null, clientPublicCode = code,
            totalRamMb = 8192, totalDiskGb = 256, antivirusSummary = "Defender",
            cpuSummary = "i5", gpuSummary = (string?)null, lastOsBootAt = (DateTimeOffset?)null,
            cpuTempC = (int?)null, agentVersion
        };

        // Agente antigo (sem agentVersion no payload): cadastra sozinho, versao null.
        var first = await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync(null));
        first.EnsureSuccessStatusCode();
        var deviceId = (await TestClient.ReadJsonAsync(first)).GetProperty("id").GetGuid();
        var detailOld = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/devices/{deviceId}"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, detailOld.GetProperty("agentVersion").ValueKind);

        // Agente novo reporta a versao e o inventario completo.
        var second = await anon.PostAsJsonAsync("/api/v1/agent/sync", Sync("1.1.0"));
        second.EnsureSuccessStatusCode();
        var detailNew = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/devices/{deviceId}"));
        Assert.Equal("1.1.0", detailNew.GetProperty("agentVersion").GetString());
        Assert.Equal("i5", detailNew.GetProperty("cpuSummary").GetString());
        Assert.True(detailNew.GetProperty("isOnline").GetBoolean());
    }
}
