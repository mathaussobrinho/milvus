using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;

namespace VisoHelp.Api.Tests;

public class AuthAndServiceKeyTests(VisoHelpFactory factory) : IClassFixture<VisoHelpFactory>
{
    [Fact]
    public async Task ChaveDeServico_EscopoOperacional_SemAdmin()
    {
        var (admin, _) = await TestClient.SignupAsync(factory, "Chaves SA", "admin@chaves.test");
        var (customerId, _) = await TestClient.CreateClientAsync(admin, "Cliente Chaves");

        var created = await admin.PostAsJsonAsync("/api/v1/admin/service-keys", new { name = "Muse" });
        created.EnsureSuccessStatusCode();
        var createdJson = await TestClient.ReadJsonAsync(created);
        var apiKey = createdJson.GetProperty("apiKey").GetString()!;
        Assert.StartsWith("vh_live_", apiKey);
        var keyId = createdJson.GetProperty("id").GetGuid();

        var service = factory.CreateClient();
        service.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        // Operacional: le e cria chamado no tenant da chave.
        var tickets = await service.GetAsync("/api/v1/tickets");
        tickets.EnsureSuccessStatusCode();
        var ticketId = await TestClient.CreateTicketAsync(service, customerId, "Chamado via Muse");

        // Nao e Admin: nao exclui, nao gerencia chaves/analistas.
        Assert.Equal(HttpStatusCode.Forbidden, (await service.DeleteAsync($"/api/v1/tickets/{ticketId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync("/api/v1/admin/service-keys")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.PostAsJsonAsync("/api/v1/analysts",
            new { name = "X", email = "x@chaves.test", password = "senha-forte-123", mustChangePasswordOnNextLogin = false, phone = (string?)null })).StatusCode);

        // Listagem nao expoe a chave.
        var list = await TestClient.ReadJsonAsync(await admin.GetAsync("/api/v1/admin/service-keys"));
        Assert.DoesNotContain(apiKey, list.ToString());

        // Rotacao invalida a antiga; revogacao invalida a nova.
        var rotated = await admin.PostAsync($"/api/v1/admin/service-keys/{keyId}/rotate", null);
        rotated.EnsureSuccessStatusCode();
        var newKey = (await TestClient.ReadJsonAsync(rotated)).GetProperty("apiKey").GetString()!;
        Assert.Equal(HttpStatusCode.Unauthorized, (await service.GetAsync("/api/v1/tickets")).StatusCode);

        service.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newKey);
        (await service.GetAsync("/api/v1/tickets")).EnsureSuccessStatusCode();
        (await admin.DeleteAsync($"/api/v1/admin/service-keys/{keyId}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await service.GetAsync("/api/v1/tickets")).StatusCode);
    }

    [Fact]
    public async Task MustChangePassword_BloqueiaNoServidor_TrocaLogadoLibera()
    {
        var (admin, _) = await TestClient.SignupAsync(factory, "Senha SA", "admin@senha.test");
        var created = await admin.PostAsJsonAsync("/api/v1/analysts", new
        {
            name = "Novo Analista", email = "novo@senha.test", password = "temporaria-123",
            mustChangePasswordOnNextLogin = true, phone = (string?)null
        });
        created.EnsureSuccessStatusCode();

        var anon = factory.CreateClient();
        var login = await anon.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "novo@senha.test", password = "temporaria-123" });
        login.EnsureSuccessStatusCode();
        var token = (await TestClient.ReadJsonAsync(login)).GetProperty("accessToken").GetString();
        var analyst = factory.CreateClient();
        analyst.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var blocked = await analyst.GetAsync("/api/v1/tickets");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("must_change_password", await blocked.Content.ReadAsStringAsync());

        var change = await analyst.PostAsJsonAsync("/api/v1/account/change-password",
            new { currentPassword = "temporaria-123", newPassword = "minha-senha-nova-1" });
        change.EnsureSuccessStatusCode();
        // Troca de senha revoga a sessão antiga: precisa logar de novo.
        Assert.Equal(HttpStatusCode.Unauthorized, (await analyst.GetAsync("/api/v1/tickets")).StatusCode);
        var relogin = await anon.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "novo@senha.test", password = "minha-senha-nova-1" });
        relogin.EnsureSuccessStatusCode();
        var newToken = (await TestClient.ReadJsonAsync(relogin)).GetProperty("accessToken").GetString();
        analyst.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newToken);
        (await analyst.GetAsync("/api/v1/tickets")).EnsureSuccessStatusCode();

        // Analista comum nao exclui nem gerencia analistas (RBAC).
        var (customerId, _) = await TestClient.CreateClientAsync(admin, "Cliente Senha");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await analyst.DeleteAsync($"/api/v1/clients/{customerId}")).StatusCode);
    }

    [Fact]
    public async Task ResetDeSenha_SemSmtpNaoQuebra_FluxoCompletoEmDev()
    {
        await TestClient.SignupAsync(factory, "Reset SA", "admin@reset.test");
        var anon = factory.CreateClient();
        var forgot = await anon.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "admin@reset.test" });
        forgot.EnsureSuccessStatusCode();
        var token = (await TestClient.ReadJsonAsync(forgot)).GetProperty("devResetToken").GetString();

        var reset = await anon.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { email = "admin@reset.test", token, newPassword = "senha-resetada-1" });
        reset.EnsureSuccessStatusCode();

        var login = await anon.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "admin@reset.test", password = "senha-resetada-1" });
        login.EnsureSuccessStatusCode();
    }
}
