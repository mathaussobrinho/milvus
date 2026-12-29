using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace VisoHelp.Api.Tests;

public class TicketFlowTests(VisoHelpFactory factory) : IClassFixture<VisoHelpFactory>
{
    [Fact]
    public async Task Validacoes_400_404_409_Sem500()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Validacoes SA", "admin@validacoes.test");
        var (customerId, _) = await TestClient.CreateClientAsync(client, "Cliente V");
        var ticketId = await TestClient.CreateTicketAsync(client, customerId);

        // Prioridade/status invalidos: 400 (antes eram ignorados em silencio).
        var badPriority = await client.PatchAsJsonAsync($"/api/v1/tickets/{ticketId}", new { priority = "urgentissima" });
        Assert.Equal(HttpStatusCode.BadRequest, badPriority.StatusCode);
        var badStatus = await client.PatchAsJsonAsync($"/api/v1/tickets/{ticketId}", new { status = "voando" });
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);

        // Texto longo demais: 400, nao 500.
        var longTitle = await client.PostAsJsonAsync("/api/v1/tickets", new
        {
            title = new string('x', 500), clientMessage = "oi", internalNotes = (string?)null,
            priority = "low", clientId = customerId, deviceId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.BadRequest, longTitle.StatusCode);
        var longComment = await client.PostAsJsonAsync($"/api/v1/tickets/{ticketId}/comments",
            new { body = new string('y', 5000), isInternalOnly = false });
        Assert.Equal(HttpStatusCode.BadRequest, longComment.StatusCode);

        // DeviceId inexistente: 400, nao 500.
        var badDevice = await client.PostAsJsonAsync("/api/v1/tickets", new
        {
            title = "Com device fantasma", clientMessage = "oi", internalNotes = (string?)null,
            priority = "low", clientId = customerId, deviceId = Guid.NewGuid()
        });
        Assert.Equal(HttpStatusCode.BadRequest, badDevice.StatusCode);

        // Excluir cliente com chamados: 409 com mensagem.
        var deleteClient = await client.DeleteAsync($"/api/v1/clients/{customerId}");
        Assert.Equal(HttpStatusCode.Conflict, deleteClient.StatusCode);

        // Inexistente: 404.
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/tickets/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task NotaInternaForaDaListagem_EDetalheComSolicitanteESla()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Detalhe SA", "admin@detalhe.test");
        var (customerId, code) = await TestClient.CreateClientAsync(client, "Cliente D");

        var anon = factory.CreateClient();
        var created = await anon.PostAsJsonAsync("/api/v1/public/tickets", new
        {
            publicCode = code, title = "PC nao liga", clientMessage = "tela preta",
            requesterName = "Maria Solicitante", requesterEmail = "maria@cliente.test",
            requesterPhone = "31999990000", requesterDepartment = "Financeiro",
            requesterRole = "Analista", agentKey = (string?)null
        });
        created.EnsureSuccessStatusCode();
        var ticketId = (await TestClient.ReadJsonAsync(created)).GetProperty("id").GetGuid();

        var list = await TestClient.ReadJsonAsync(await client.GetAsync("/api/v1/tickets"));
        Assert.Equal("tela preta", list[0].GetProperty("description").GetString());

        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/tickets/{ticketId}"));
        Assert.Equal("Maria Solicitante", detail.GetProperty("requesterName").GetString());
        Assert.Equal("maria@cliente.test", detail.GetProperty("requesterEmail").GetString());
        Assert.Equal("Financeiro", detail.GetProperty("requesterDepartment").GetString());
        Assert.True(detail.TryGetProperty("slaResolutionDueAt", out var due) && due.ValueKind != System.Text.Json.JsonValueKind.Null);
        Assert.True(detail.GetProperty("events").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task Dashboard_ResolvidoNaoContaAberto_PaginacaoCompativel()
    {
        var (client, _) = await TestClient.SignupAsync(factory, "Dash SA", "admin@dash.test");
        var (customerId, _) = await TestClient.CreateClientAsync(client, "Cliente Dash");
        var ticketId = await TestClient.CreateTicketAsync(client, customerId);
        await TestClient.CreateTicketAsync(client, customerId, "Segundo chamado");

        // Paginacao com total; sem parametros, lista pura (compat).
        var paged = await TestClient.ReadJsonAsync(await client.GetAsync("/api/v1/tickets?page=1&pageSize=1"));
        Assert.Equal(2, paged.GetProperty("total").GetInt32());
        Assert.Equal(1, paged.GetProperty("items").GetArrayLength());
        var plain = await TestClient.ReadJsonAsync(await client.GetAsync("/api/v1/tickets"));
        Assert.Equal(2, plain.GetArrayLength());

        // Comenta (primeira resposta), atribui e resolve.
        var me = await TestClient.ReadJsonAsync(await client.GetAsync("/api/v1/account/profile"));
        var myId = me.GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync($"/api/v1/tickets/{ticketId}/comments",
            new { body = "Ja estamos vendo.", isInternalOnly = false })).EnsureSuccessStatusCode();
        (await client.PatchAsJsonAsync($"/api/v1/tickets/{ticketId}",
            new { assigneeAnalystId = myId, updateAssignee = true })).EnsureSuccessStatusCode();
        (await client.PatchAsJsonAsync($"/api/v1/tickets/{ticketId}",
            new { status = "resolved" })).EnsureSuccessStatusCode();

        var dash = await TestClient.ReadJsonAsync(await client.GetAsync("/api/v1/dashboard/overview"));
        Assert.Equal(1, dash.GetProperty("openTickets").GetInt32());

        var detail = await TestClient.ReadJsonAsync(await client.GetAsync($"/api/v1/tickets/{ticketId}"));
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, detail.GetProperty("firstResponseAt").ValueKind);
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, detail.GetProperty("resolvedAt").ValueKind);

        // Exportacoes.
        var csv = await client.GetAsync("/api/v1/reports/tickets.csv");
        csv.EnsureSuccessStatusCode();
        Assert.Contains("Chamado de teste", await csv.Content.ReadAsStringAsync());
        var pdf = await client.GetAsync("/api/v1/reports/tickets.pdf");
        pdf.EnsureSuccessStatusCode();
        Assert.StartsWith("%PDF", await pdf.Content.ReadAsStringAsync());
    }
}
