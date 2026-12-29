namespace VisoHelp.Api.Services;

/// <summary>
/// Validacao de entrada: campo invalido/longo vira 400 com mensagem, nunca
/// 500 de banco. Limites espelham o mapeamento EF.
/// </summary>
public static class Validation
{
    public const int MinPasswordLength = 10;

    public static string? Required(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return $"{field} obrigatorio.";
        if (value.Trim().Length > maxLength)
            return $"{field} deve ter no maximo {maxLength} caracteres.";
        return null;
    }

    public static string? Optional(string? value, string field, int maxLength) =>
        value is not null && value.Trim().Length > maxLength
            ? $"{field} deve ter no maximo {maxLength} caracteres."
            : null;

    public static string? Email(string? value, string field = "E-mail", bool required = true)
    {
        if (string.IsNullOrWhiteSpace(value))
            return required ? $"{field} obrigatorio." : null;
        var v = value.Trim();
        if (v.Length > 200)
            return $"{field} deve ter no maximo 200 caracteres.";
        var at = v.IndexOf('@');
        if (at <= 0 || at != v.LastIndexOf('@') || at == v.Length - 1 || !v[(at + 1)..].Contains('.') || v.Any(char.IsWhiteSpace))
            return $"{field} invalido.";
        return null;
    }

    public static string? Password(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Senha obrigatoria.";
        if (value.Trim().Length < MinPasswordLength)
            return $"Senha deve ter pelo menos {MinPasswordLength} caracteres.";
        if (value.Length > 200)
            return "Senha muito longa.";
        return null;
    }

    public static string? First(params string?[] errors) => errors.FirstOrDefault(e => e is not null);

    public static IResult BadRequest(string error) => Results.BadRequest(new { error });
    public static IResult Conflict(string error) => Results.Conflict(new { error });
}
