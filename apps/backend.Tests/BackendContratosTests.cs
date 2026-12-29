using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;

namespace VisoHelp.Api.Tests;

/// <summary>Contratos do front (29/12): protocolo, funcionários no portal,
/// reabertura, ranking, solicitante/responsável e resposta por e-mail.</summary>
public class BackendContratosTests(VisoHelpFactory factory) : IClassFixture<VisoHelpFactory>
{
    [Fact]
    public async Task ProtocoloSequencialPorTenant_EBuscaPorNumero()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Protocolo SA", "admin@protocolo.test");
        var (customerId, code) = await TestClient.CreateClientAsync(client, "Cliente P");

        var first = await client.PostAsJsonAsync("/api/v1/tickets", new
        {
            title = "Primeiro", clientMessage = "oi", internalNotes = (string?)null,
            priority = "low", clientId = customerId, deviceId = (Guid?)null
        });
        first.EnsureSuccessStatusCode();
        Assert.Equal("#1", (await TestClient.ReadJsonAsync(first)).GetProperty("protocol").GetString());

        var anon = factory.CreateClient();
        var second = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "Segundo", clientMessage = "ola",
            requesterName = "Ana", requesterEmail = "ana@cliente.test",
            requesterPhone = (string?)null, requesterDepartment = (string?)null,
            requesterRole = (string?)null, agentKey = (string?)null
        });
        second.EnsureSuccessStatusCode();
        Assert.Equal("#2", (await TestClient.ReadJsonAsync(second)).GetProperty("protocol").GetString());

        var found = await TestClient.ReadJsonAsync(await client.GetAsync("/api/v1/tickets?search=%232"));
        Assert.Equal(1, found.GetArrayLength());
        Assert.Equal("#2", found[0].GetProperty("protocol").GetString());
    }

    [Fact]
    public async Task Portal_FuncionariosEscolhidos_PessoaNovaCadastra()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Recepcao SA", "admin@recepcao.test");
        var (customerId, code) = await TestClient.CreateClientAsync(client, "Hotel Teste");
        var employee = await client.PostAsJsonAsync($"/api/v1/clients/{customerId}/employees", new
        {
            name = "Maria Rocha", department = "Recepção", role = "Recepcionista",
            email = "maria@hotel.test", phone = (string?)null, isPrimary = false
        });
        employee.EnsureSuccessStatusCode();
        var employeeId = (await TestClient.ReadJsonAsync(employee)).GetProperty("id").GetGuid();

        var anon = factory.CreateClient();
        var list = await TestClient.ReadJsonAsync(
            await anon.GetAsync($"/api/v1/public/employees?code={code}"));
        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal("Maria Rocha", list[0].GetProperty("name").GetString());
        Assert.Equal("m***@hotel.test", list[0].GetProperty("email").GetString());

        // Escolhida na lista: dados vêm do cadastro, não do payload.
        var created = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "Impressora", clientMessage = "sem papel",
            requesterName = "Nome Divergente", requesterEmail = "maria@hotel.test",
            requesterPhone = (string?)null, requesterDepartment = (string?)null,
            requesterRole = (string?)null, agentKey = (string?)null,
            requesterEmployeeId = employeeId
        });
        created.EnsureSuccessStatusCode();
        var ticketId = (await TestClient.ReadJsonAsync(created)).GetProperty("id").GetGuid();
        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/tickets/{ticketId}"));
        Assert.Equal("Maria Rocha", detail.GetProperty("requesterName").GetString());
        Assert.Equal("Recepção", detail.GetProperty("requesterDepartment").GetString());
        Assert.Equal(employeeId, detail.GetProperty("requesterEmployeeId").GetGuid());

        // Pessoa nova: cadastra na hora e aparece na lista seguinte.
        var novo = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "Wi-Fi", clientMessage = "caiu",
            requesterName = "Joao Novo", requesterEmail = "joao@hotel.test",
            requesterPhone = (string?)null, requesterDepartment = "Recepção",
            requesterRole = (string?)null, agentKey = (string?)null
        });
        novo.EnsureSuccessStatusCode();
        var list2 = await TestClient.ReadJsonAsync(
            await anon.GetAsync($"/api/v1/public/employees?code={code}"));
        Assert.Equal(2, list2.GetArrayLength());
    }

    [Fact]
    public async Task Painel_SolicitanteEResponsavelNaCriacao_Reabertura_Ranking()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Ranking SA", "admin@ranking.test");
        var (customerId, _) = await TestClient.CreateClientAsync(client, "Cliente R");
        var me = await TestClient.ReadJsonAsync(await client.GetAsync("/api/v1/account/profile"));
        var myId = me.GetProperty("id").GetGuid();

        var created = await client.PostAsJsonAsync("/api/v1/tickets", new
        {
            title = "Telefone", clientMessage = "relato", internalNotes = (string?)null,
            priority = "high", clientId = customerId, deviceId = (Guid?)null,
            requesterName = "Carlos", requesterEmail = "carlos@cliente.test",
            requesterPhone = (string?)null, requesterDepartment = "Loja",
            assigneeAnalystId = myId
        });
        created.EnsureSuccessStatusCode();
        var ticketId = (await TestClient.ReadJsonAsync(created)).GetProperty("id").GetGuid();
        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/tickets/{ticketId}"));
        Assert.Equal("Carlos", detail.GetProperty("requesterName").GetString());
        Assert.Equal(myId, detail.GetProperty("assigneeAnalystId").GetGuid());

        (await client.PostAsJsonAsync($"/api/v1/tickets/{ticketId}/comments",
            new { body = "Resolvido.", isInternalOnly = false })).EnsureSuccessStatusCode();
        (await client.PatchAsJsonAsync($"/api/v1/tickets/{ticketId}",
            new { status = "resolved" })).EnsureSuccessStatusCode();

        var ranking = await TestClient.ReadJsonAsync(
            await client.GetAsync("/api/v1/reports/analyst-ranking?period=30d"));
        Assert.Equal("30d", ranking.GetProperty("period").GetString());
        var mine = ranking.GetProperty("items").EnumerateArray()
            .First(i => i.GetProperty("analystId").GetGuid() == myId);
        Assert.Equal(1, mine.GetProperty("resolvedCount").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, mine.GetProperty("avgResolutionMinutes").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync("/api/v1/reports/analyst-ranking?period=1y")).StatusCode);

        // Reabertura pelo painel: volta a in_progress (tem responsável).
        (await client.PostAsync($"/api/v1/tickets/{ticketId}/reopen", null)).EnsureSuccessStatusCode();
        var reopened = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/tickets/{ticketId}"));
        Assert.Equal("in_progress", reopened.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, reopened.GetProperty("resolvedAt").ValueKind);
        Assert.Contains(reopened.GetProperty("events").EnumerateArray(),
            e => e.GetProperty("type").GetString() == "reopened");
        // Reabrir de novo (não encerrado): 400 claro.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsync($"/api/v1/tickets/{ticketId}/reopen", null)).StatusCode);
    }

    [Fact]
    public async Task RespostaPorEmail_TokenAssinaturaEDedupe()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Email SA", "admin@emailreply.test");
        var (customerId, code) = await TestClient.CreateClientAsync(client, "Cliente E");
        var anon = factory.CreateClient();
        var created = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "Sistema lento", clientMessage = "demora",
            requesterName = "Lia", requesterEmail = "lia@cliente.test",
            requesterPhone = (string?)null, requesterDepartment = (string?)null,
            requesterRole = (string?)null, agentKey = (string?)null
        });
        created.EnsureSuccessStatusCode();
        var ticketId = (await TestClient.ReadJsonAsync(created)).GetProperty("id").GetGuid();

        // Analista responde: aviso ao solicitante emite o token de resposta.
        (await client.PostAsJsonAsync($"/api/v1/tickets/{ticketId}/comments",
            new { body = "Pode reiniciar o PC?", isInternalOnly = false })).EnsureSuccessStatusCode();

        var token = DeriveReplyToken(ticketId, "lia@cliente.test");
        var payload = new
        {
            messageId = "<msg-1@cliente.test>",
            from = "Lia <lia@cliente.test>",
            to = $"respostas+{token}@respostas.test",
            subject = "Re: Atualização do chamado",
            textBody = "Reinicie e voltou.\n\nEm seg., escreveu:\n> Pode reiniciar o PC?",
            autoSubmitted = (string?)null,
            precedence = (string?)null
        };

        // Sem assinatura: 401.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anon.PostAsJsonAsync("/api/v1/inbound/email", payload)).StatusCode);

        var ok = await PostInboundAsync(anon, payload);
        ok.EnsureSuccessStatusCode();
        Assert.Equal("processed",
            (await TestClient.ReadJsonAsync(ok)).GetProperty("status").GetString());

        // Reentrega do mesmo Message-ID: duplicate, sem comentário novo.
        var dup = await PostInboundAsync(anon, payload);
        Assert.Equal("duplicate",
            (await TestClient.ReadJsonAsync(dup)).GetProperty("status").GetString());

        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/tickets/{ticketId}"));
        var bodies = detail.GetProperty("comments").EnumerateArray()
            .Select(c => c.GetProperty("body").GetString()).ToList();
        Assert.Contains("Reinicie e voltou.", bodies);
        Assert.Equal(1, bodies.Count(b => b == "Reinicie e voltou."));
    }

    private static string DeriveReplyToken(Guid ticketId, string email)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("segredo-inbound-de-teste-123456"));
        return Convert.ToBase64String(
                hmac.ComputeHash(Encoding.UTF8.GetBytes($"visohelp-reply:{ticketId}:{email}"))[..24])
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static async Task<HttpResponseMessage> PostInboundAsync(HttpClient client, object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("segredo-inbound-de-teste-123456"));
        var signature = Convert.ToHexString(
            hmac.ComputeHash(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inbound/email")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-VisoHelp-Signature", $"sha256={signature}");
        return await client.SendAsync(request);
    }
}
