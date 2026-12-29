using System.Net.Mail;
using System.Text;

namespace VisoHelp.Api.Services;

/// <summary>Validação de entrada: campo inválido/longo vira 400 com mensagem, nunca 500.</summary>
public static class Validation
{
    public const int MinPasswordLength = 10;
    /// <summary>BCrypt só usa os primeiros 72 bytes; acima disso senhas distintas colidem.</summary>
    public const int MaxPasswordBytes = 72;

    public static string? Required(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return $"{field} obrigatório.";
        if (value.Trim().Length > maxLength)
            return $"{field} deve ter no máximo {maxLength} caracteres.";
        return null;
    }

    public static string? Optional(string? value, string field, int maxLength) =>
        value is not null && value.Trim().Length > maxLength
            ? $"{field} deve ter no máximo {maxLength} caracteres."
            : null;

    /// <summary>Campo presente mas vazio em PATCH de campo obrigatório = 400 (nunca silêncio).</summary>
    public static string? PresentNotEmpty(string? value, string field, int maxLength) =>
        value is null ? null : Required(value, field, maxLength);

    public static string? Email(string? value, string field = "E-mail", bool required = true)
    {
        if (string.IsNullOrWhiteSpace(value))
            return required ? $"{field} obrigatório." : null;
        var v = value.Trim();
        if (v.Length > 200)
            return $"{field} deve ter no máximo 200 caracteres.";
        if (!MailAddress.TryCreate(v, out var parsed) ||
            !string.Equals(parsed.Address, v, StringComparison.OrdinalIgnoreCase))
            return $"{field} inválido.";
        var domain = v[(v.IndexOf('@') + 1)..];
        var labels = domain.Split('.');
        if (labels.Length < 2 || labels.Any(l => l.Length == 0 || l.StartsWith('-') || l.EndsWith('-')) ||
            labels[^1].Length < 2 || !labels[^1].All(char.IsLetter))
            return $"{field} inválido.";
        return null;
    }

    public static string? Password(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Senha obrigatória.";
        // Sem Trim: espaço na ponta faz parte da senha (hash grava o valor exato).
        if (value.Length < MinPasswordLength)
            return $"Senha deve ter pelo menos {MinPasswordLength} caracteres.";
        if (Encoding.UTF8.GetByteCount(value) > MaxPasswordBytes)
            return $"Senha muito longa (máximo {MaxPasswordBytes} bytes).";
        return null;
    }

    /// <summary>Confere senha aceitando o Trim legado (senhas gravadas antes desta correção).</summary>
    public static bool VerifyPassword(string? password, string hash)
    {
        if (string.IsNullOrEmpty(password)) return false;
        if (BCrypt.Net.BCrypt.Verify(password, hash)) return true;
        var trimmed = password.Trim();
        return trimmed != password && trimmed.Length > 0 && BCrypt.Net.BCrypt.Verify(trimmed, hash);
    }

    public static string? First(params string?[] errors) => errors.FirstOrDefault(e => e is not null);

    public static IResult BadRequest(string error) => Results.BadRequest(new { error });
    public static IResult Conflict(string error) => Results.Conflict(new { error });
    public static IResult NotFound(string error = "Registro não encontrado.") =>
        Results.Json(new { error }, statusCode: StatusCodes.Status404NotFound);
}
