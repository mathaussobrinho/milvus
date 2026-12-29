using Microsoft.EntityFrameworkCore;

namespace VisoHelp.Api.Services;

/// <summary>
/// Paginação: com page/pageSize devolve { items, page, pageSize, total };
/// sem parâmetros mantém o array puro (contrato do front), mas com teto
/// padrão de 500 e headers X-Total-Count/X-Truncated — nunca a tabela inteira.
/// </summary>
public static class Pagination
{
    public const int DefaultCap = 500;

    public static bool Requested(int? page, int? pageSize) => page.HasValue || pageSize.HasValue;

    public static (int Page, int PageSize) Normalize(int? page, int? pageSize) =>
        (Math.Clamp(page ?? 1, 1, 1_000_000), Math.Clamp(pageSize ?? 50, 1, 200));

    private static int Skip(int page, int size) =>
        (int)Math.Min((long)(page - 1) * size, int.MaxValue - size);

    public static async Task<IResult> ResultAsync<T>(
        IQueryable<T> query, int? page, int? pageSize, HttpContext? http = null, CancellationToken ct = default)
    {
        var total = await query.CountAsync(ct);
        if (http is not null)
            http.Response.Headers["X-Total-Count"] = total.ToString();
        if (!Requested(page, pageSize))
        {
            var items = await query.Take(DefaultCap).ToListAsync(ct);
            if (http is not null && total > items.Count)
                http.Response.Headers["X-Truncated"] = "true";
            return Results.Ok(items);
        }
        var (p, size) = Normalize(page, pageSize);
        var pageItems = await query.Skip(Skip(p, size)).Take(size).ToListAsync(ct);
        return Results.Ok(new { items = pageItems, page = p, pageSize = size, total });
    }

    /// <summary>Valida parâmetros de query: filtro desconhecido = 400, nunca ignorado em silêncio.</summary>
    public static IResult? RejectUnknownQuery(HttpContext http, params string[] allowed)
    {
        var unknown = http.Request.Query.Keys
            .Where(k => !allowed.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        return unknown.Count == 0
            ? null
            : Validation.BadRequest($"Parâmetro(s) não suportado(s): {string.Join(", ", unknown)}. Suportados: {string.Join(", ", allowed)}.");
    }
}
