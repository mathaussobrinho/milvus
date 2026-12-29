using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace VisoHelp.Api.Tests;

public class TenantIsolationTests(VisoHelpFactory factory) : IClassFixture<VisoHelpFactory>
{
    [Fact]
    public async Task TenantA_NaoLeDadosDoTenantB()
    {
        var (clientA, signupA) = await TestClient.SignupAsync(factory, "Empresa Alfa", "admin@alfa.test");
        var (clientB, _) = await TestClient.SignupAsync(factory, "Empresa Beta", "admin@beta.test");

        Assert.Equal("empresa-alfa", signupA.GetProperty("tenant").GetProperty("id").GetString());
        Assert.Equal("trial", signupA.GetProperty("tenant").GetProperty("status").GetString());

        var (customerA, codeA) = await TestClient.CreateClientAsync(clientA, "Cliente da Alfa");
        var ticketA = await TestClient.CreateTicketAsync(clientA, customerA);

        // Listagens do B nao veem nada do A.
        var ticketsB = await TestClient.ReadJsonAsync(await clientB.GetAsync("/api/v1/tickets"));
        Assert.Equal(0, ticketsB.GetArrayLength());
        var clientsB = await TestClient.ReadJsonAsync(await clientB.GetAsync("/api/v1/clients"));
        Assert.Equal(0, clientsB.GetArrayLength());
        var analystsB = await TestClient.ReadJsonAsync(await clientB.GetAsync("/api/v1/analysts"));
        Assert.Equal(1, analystsB.GetArrayLength());

        // Acesso direto por id tambem nao vaza.
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/tickets/{ticketA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/clients/{customerA}")).StatusCode);

        // Dashboard do B zerado.
        var dashB = await TestClient.ReadJsonAsync(await clientB.GetAsync("/api/v1/dashboard/overview"));
        Assert.Equal(0, dashB.GetProperty("openTickets").GetInt32());

        // Codigo publico tem 10 caracteres (bug 10x5 corrigido).
        Assert.Equal(10, codeA.Length);
    }

    [Fact]
    public async Task Login_ResolveTenantPeloUsuario()
    {
        await TestClient.SignupAsync(factory, "Empresa Gama", "admin@gama.test");
        var anon = factory.CreateClient();
        var login = await anon.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "admin@gama.test", password = "senha-forte-123" });
        login.EnsureSuccessStatusCode();
        var json = await TestClient.ReadJsonAsync(login);
        Assert.Equal("empresa-gama", json.GetProperty("analyst").GetProperty("tenantId").GetString());
        Assert.Equal("empresa-gama", json.GetProperty("tenant").GetProperty("id").GetString());
    }

    [Fact]
    public async Task Signup_SlugDuplicado_409_E_SenhaCurta_400()
    {
        await TestClient.SignupAsync(factory, "Empresa Delta", "admin@delta.test");
        var anon = factory.CreateClient();
        var dup = await anon.PostAsJsonAsync("/api/v1/auth/signup", new
        {
            companyName = "Empresa Delta", adminName = "Outro", email = "outro@delta.test", password = "senha-forte-123"
        });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

        var weak = await anon.PostAsJsonAsync("/api/v1/auth/signup", new
        {
            companyName = "Empresa Epsilon", adminName = "Fraco", email = "fraco@epsilon.test", password = "curta"
        });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
    }
}
