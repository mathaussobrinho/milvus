using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

namespace VisoHelp.Agent;

/// <summary>
/// Abre o portal identificado pelo dispositivo SEM expor a chave longa do
/// agente: pede link de uso único (5 min) à API e abre
/// {web}/abrir-chamado?key=CODE#deviceToken=... (fragmento não vai p/ log
/// de servidor/proxy nem fica salvo). Se a API não responder, abre só com
/// o código do cliente (portal pede código por e-mail). Nome de pessoa
/// nunca é salvo no PC.
/// </summary>
internal static class AgentPortalLink
{
    internal static async Task OpenAsync(IConfiguration config)
    {
        var web = (config["VisoHelp:WebBaseUrl"]?.Trim().TrimEnd('/') ?? "http://localhost:3000");
        var api = (config["VisoHelp:ApiBase"]?.Trim().TrimEnd('/') ?? "http://127.0.0.1:5212");
        var code = config["VisoHelp:ClientPublicCode"]?.Trim() ?? "";

        string? url = null;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{api}/api/v1/agent/portal-link");
            req.Headers.Add("X-Agent-Key", AgentKeyStore.GetOrCreate());
            using var res = await http.SendAsync(req);
            if (res.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
                var token = doc.RootElement.TryGetProperty("deviceToken", out var t)
                    ? t.GetString() : null;
                var publicCode = doc.RootElement.TryGetProperty("publicCode", out var pc)
                    ? pc.GetString() : null;
                if (!string.IsNullOrWhiteSpace(publicCode))
                    code = publicCode;
                if (!string.IsNullOrWhiteSpace(token) && code.Length > 0)
                    url = $"{web}/abrir-chamado?key={Uri.EscapeDataString(code)}" +
                          $"#deviceToken={Uri.EscapeDataString(token)}";
            }
        }
        catch
        {
            /* cai p/ abertura só com código */
        }

        url ??= code.Length > 0
            ? $"{web}/abrir-chamado?key={Uri.EscapeDataString(code)}"
            : $"{web}/abrir-chamado";
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            /* ignore */
        }
    }
}
