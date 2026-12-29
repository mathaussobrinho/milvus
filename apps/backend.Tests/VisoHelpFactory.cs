using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace VisoHelp.Api.Tests;

/// <summary>API em memoria com Sqlite temporario (sem SMTP: e-mail vira no-op).</summary>
public class VisoHelpFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"visohelp-tests-{Guid.NewGuid():N}.db");

    public VisoHelpFactory()
    {
        // Minimal hosting le a configuracao no CreateBuilder: env vars sao o
        // caminho confiavel no WebApplicationFactory (testes sequenciais).
        Environment.SetEnvironmentVariable("Database__Provider", "Sqlite");
        Environment.SetEnvironmentVariable("ConnectionStrings__Postgres", $"Data Source={_dbPath}");
        Environment.SetEnvironmentVariable("Jwt__Key", "chave-de-teste-com-mais-de-32-caracteres-ok");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "VisoHelp");
        Environment.SetEnvironmentVariable("Jwt__Audience", "VisoHelp.Web");
        Environment.SetEnvironmentVariable("MasterAnalyst__Email", "");
        Environment.SetEnvironmentVariable("MasterAnalyst__Password", "");
        Environment.SetEnvironmentVariable("RateLimits__AuthPerMinute", "1000");
        Environment.SetEnvironmentVariable("RateLimits__PublicPerMinute", "1000");
        Environment.SetEnvironmentVariable("RateLimits__ApiPerMinute", "10000");
        Environment.SetEnvironmentVariable("RateLimits__AgentPerMinute", "1000");
        Environment.SetEnvironmentVariable("Email__ReplyDomain", "respostas.test");
        Environment.SetEnvironmentVariable("Email__InboundSecret", "segredo-inbound-de-teste-123456");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseContentRoot(FindBackendDir());
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["ConnectionStrings:Postgres"] = $"Data Source={_dbPath}",
                ["Jwt:Key"] = "chave-de-teste-com-mais-de-32-caracteres-ok",
                ["Jwt:Issuer"] = "VisoHelp",
                ["Jwt:Audience"] = "VisoHelp.Web",
                ["MasterAnalyst:Email"] = "",
                ["MasterAnalyst:Password"] = "",
                ["RateLimits:AuthPerMinute"] = "1000",
                ["RateLimits:PublicPerMinute"] = "1000",
                ["RateLimits:ApiPerMinute"] = "10000",
                ["RateLimits:AgentPerMinute"] = "1000",
                ["Email:ReplyDomain"] = "respostas.test",
                ["Email:InboundSecret"] = "segredo-inbound-de-teste-123456"
            });
        });
    }

    private static string FindBackendDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "apps", "backend");
            if (File.Exists(Path.Combine(candidate, "VisoHelp.Api.csproj")))
                return candidate;
            var sibling = Path.Combine(dir.FullName, "backend");
            if (File.Exists(Path.Combine(sibling, "VisoHelp.Api.csproj")))
                return sibling;
            dir = dir.Parent;
        }
        return AppContext.BaseDirectory;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { File.Delete(_dbPath); } catch { /* arquivo temporario */ }
    }
}

public static class TestClient
{
    public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement.Clone();
    }

    /// <summary>Cadastra empresa (trial) e devolve client autenticado + dados.</summary>
    public static async Task<(HttpClient Client, JsonElement Signup)> SignupAsync(
        VisoHelpFactory factory, string company, string email, string password = "senha-forte-123")
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/signup", new
        {
            companyName = company,
            adminName = "Admin " + company,
            email,
            password
        });
        response.EnsureSuccessStatusCode();
        var json = await ReadJsonAsync(response);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", json.GetProperty("accessToken").GetString());
        return (client, json);
    }

    public static async Task<(Guid Id, string PublicCode)> CreateClientAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/v1/clients", new { name, email = (string?)null, phone = (string?)null });
        response.EnsureSuccessStatusCode();
        var json = await ReadJsonAsync(response);
        return (json.GetProperty("id").GetGuid(), json.GetProperty("publicCode").GetString()!);
    }

    public static async Task<Guid> CreateTicketAsync(HttpClient client, Guid clientId, string title = "Chamado de teste")
    {
        var response = await client.PostAsJsonAsync("/api/v1/tickets", new
        {
            title,
            clientMessage = "relato do cliente",
            internalNotes = "nota interna secreta",
            priority = "high",
            clientId,
            deviceId = (Guid?)null
        });
        response.EnsureSuccessStatusCode();
        var json = await ReadJsonAsync(response);
        return json.GetProperty("id").GetGuid();
    }
}
