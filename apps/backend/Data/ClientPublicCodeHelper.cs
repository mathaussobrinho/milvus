using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Domain;

namespace VisoHelp.Api.Data;

public static class ClientPublicCodeHelper
{
    private const string Chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static async Task<string> GenerateUniqueAsync(
        VisoHelpDbContext db,
        string tenantId,
        CancellationToken ct = default)
    {
        for (var attempt = 0; attempt < 80; attempt++)
        {
            // 10 caracteres de alfabeto de 32 = ~50 bits; codigos antigos de
            // 5 caracteres continuam validos na consulta, so os novos nascem longos.
            var code = new string(Enumerable.Range(0, 10)
                .Select(_ => Chars[RandomNumberGenerator.GetInt32(Chars.Length)])
                .ToArray());
            // Unico global: o codigo resolve o tenant no portal/agente.
            var taken = await db.Clients.IgnoreQueryFilters().AnyAsync(
                c => c.PublicCode == code, ct);
            if (!taken)
                return code;
        }

        throw new InvalidOperationException("Não foi possível gerar código único para o cliente.");
    }

    /// <summary>
    /// Preenche código ausente e rotaciona código legado curto (&lt;10 chars,
    /// enumerável). ATENÇÃO deploy: cliente com código antigo precisa do novo
    /// código (painel) p/ portal/agente voltarem a funcionar.
    /// </summary>
    public static async Task BackfillMissingCodesAsync(
        VisoHelpDbContext db, ILogger? logger = null, CancellationToken ct = default)
    {
        var need = await db.Clients.IgnoreQueryFilters()
            .Where(c => c.PublicCode == null || c.PublicCode == "" || c.PublicCode.Length < 10)
            .ToListAsync(ct);
        foreach (var c in need)
        {
            c.PublicCode = await GenerateUniqueAsync(db, c.TenantId, ct);
            c.UpdatedAt = DateTimeOffset.UtcNow;
        }

        if (need.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            logger?.LogWarning(
                "{Count} código(s) público(s) gerado(s)/rotacionado(s) (ausente ou legado curto). " +
                "Informe o novo código aos clientes afetados pelo painel.", need.Count);
        }
    }
}
