using Microsoft.EntityFrameworkCore;

namespace VisoHelp.Api.Services;

/// <summary>
/// Paginacao compativel: sem page/pageSize devolve a lista pura (contrato
/// atual do front); com page e/ou pageSize devolve { items, page, pageSize, total }.
/// </summary>
public static class Pagination
{
    public static bool Requested(int? page, int? pageSize) => page.HasValue || pageSize.HasValue;

    public static (int Page, int PageSize) Normalize(int? page, int? pageSize) =>
        (Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? 50, 1, 200));

    public static async Task<IResult> ResultAsync<T>(
        IQueryable<T> query, int? page, int? pageSize, CancellationToken ct = default)
    {
        if (!Requested(page, pageSize))
            return Results.Ok(await query.ToListAsync(ct));

        var (p, size) = Normalize(page, pageSize);
        var total = await query.CountAsync(ct);
        var items = await query.Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new { items, page = p, pageSize = size, total });
    }

    /// <summary>Mesma regra para listas ja materializadas (ex.: dispositivos com contadores).</summary>
    public static IResult Result<T>(IReadOnlyList<T> list, int? page, int? pageSize)
    {
        if (!Requested(page, pageSize))
            return Results.Ok(list);
        var (p, size) = Normalize(page, pageSize);
        var items = list.Skip((p - 1) * size).Take(size).ToList();
        return Results.Ok(new { items, page = p, pageSize = size, total = list.Count });
    }
}
