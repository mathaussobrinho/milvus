using System.Security.Cryptography;
using System.Text;

namespace VisoHelp.Api.Services;

/// <summary>Tokens/chaves aleatorias e hash SHA-256 (so o hash vai ao banco).</summary>
public static class SecretTokens
{
    public static string NewToken(int bytes = 32) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    public static bool HashEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(a.ToLowerInvariant()),
            Encoding.UTF8.GetBytes(b.ToLowerInvariant()));

    /// <summary>Chave de servico: vh_live_ + token. Prefixo guardado p/ identificacao.</summary>
    public static (string Key, string Prefix, string Hash) NewServiceKey()
    {
        var key = "vh_live_" + NewToken(32);
        return (key, key[..16], Hash(key));
    }

    public static string Mask(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Length <= 4 ? "****" : "****" + value[^4..];

    /// <summary>Chave do agente gerada no servidor (rotação): 32 bytes aleatórios.</summary>
    public static string NewAgentKey() => "vh_agent_" + NewToken(32);

    /// <summary>Chave nova de agente exige entropia mínima (chaves legadas já vinculadas seguem valendo).</summary>
    public static bool IsStrongAgentKey(string? key) =>
        key is { Length: >= 32 } && key.Trim().Length >= 32 &&
        key.Distinct().Count() >= 8;
}
