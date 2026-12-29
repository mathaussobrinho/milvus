using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using VisoHelp.Api.Contracts;
using VisoHelp.Api.Data;
using VisoHelp.Api.Domain;
using VisoHelp.Api.Services;

namespace VisoHelp.Api.Endpoints;

public static class AccountEndpoints
{
    private const int MaxAvatarChars = 480_000;

    public static void MapAccountEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet("/account/profile", GetProfileAsync);
        v1.MapPatch("/account/profile", PatchProfileAsync);
        v1.MapPost("/account/change-password", ChangePasswordAsync);
    }

    private static async Task<Results<Ok<ProfileResponse>, UnauthorizedHttpResult>> GetProfileAsync(
        ClaimsPrincipal user,
        VisoHelpDbContext db,
        CancellationToken ct)
    {
        if (!AuthHelper.TryGetAnalystId(user, out var id))
            return TypedResults.Unauthorized();

        var analyst = await db.Analysts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (analyst is null)
            return TypedResults.Unauthorized();

        var groups = await db.AnalystTeams.AsNoTracking()
            .Where(at => at.AnalystId == id)
            .Join(db.Teams.AsNoTracking(), at => at.TeamId, t => t.Id, (at, t) => t.Name)
            .OrderBy(n => n)
            .ToListAsync(ct);

        return TypedResults.Ok(new ProfileResponse(
            analyst.Id,
            analyst.Name,
            analyst.Email,
            analyst.Phone,
            analyst.AvatarDataUrl,
            analyst.IsMaster,
            analyst.MustChangePassword,
            groups,
            analyst.TenantId,
            AnalystRoles.ForAnalyst(analyst)));
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, BadRequest<object>>> PatchProfileAsync(
        ClaimsPrincipal user,
        PatchProfileRequest body,
        VisoHelpDbContext db,
        CancellationToken ct)
    {
        if (!AuthHelper.TryGetAnalystId(user, out var id))
            return TypedResults.Unauthorized();

        var analyst = await db.Analysts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (analyst is null)
            return TypedResults.Unauthorized();

        var fieldError = Validation.First(
            Validation.PresentNotEmpty(body.Name, "Nome", 200),
            Validation.Optional(body.Phone, "Telefone", 50));
        if (fieldError is not null)
            return TypedResults.BadRequest((object)new { error = fieldError });
        if (!string.IsNullOrWhiteSpace(body.Name))
            analyst.Name = body.Name.Trim();
        if (body.Phone is not null)
            analyst.Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim();

        if (body.AvatarDataUrl is not null)
        {
            var raw = body.AvatarDataUrl.Trim();
            if (raw.Length == 0)
                analyst.AvatarDataUrl = null;
            else
            {
                if (raw.Length > MaxAvatarChars)
                    return TypedResults.BadRequest((object)new { error = "Imagem muito grande. Use uma foto menor." });
                if (!IsValidAvatarDataUrl(raw))
                    return TypedResults.BadRequest((object)new { error = "Formato de imagem inválido (use PNG, JPEG ou WebP em data URL)." });
                analyst.AvatarDataUrl = raw;
            }
        }

        analyst.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, BadRequest<object>>> ChangePasswordAsync(
        ClaimsPrincipal user,
        ChangePasswordRequest body,
        VisoHelpDbContext db,
        CancellationToken ct)
    {
        if (!AuthHelper.TryGetAnalystId(user, out var id) || AuthHelperExtensions.IsServiceKey(user))
            return TypedResults.Unauthorized();
        var passwordError = Validation.Password(body.NewPassword);
        if (passwordError is not null)
            return TypedResults.BadRequest((object)new { error = passwordError });
        if (string.IsNullOrWhiteSpace(body.CurrentPassword))
            return TypedResults.BadRequest((object)new { error = "Senha atual obrigatória." });

        var analyst = await db.Analysts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (analyst is null)
            return TypedResults.Unauthorized();
        if (!Validation.VerifyPassword(body.CurrentPassword, analyst.PasswordHash))
            return TypedResults.BadRequest((object)new { error = "Senha atual incorreta." });
        if (body.CurrentPassword == body.NewPassword)
            return TypedResults.BadRequest((object)new { error = "A nova senha deve ser diferente da atual." });

        analyst.PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.NewPassword);
        analyst.MustChangePassword = false;
        analyst.TokenVersion++; // revoga outras sessões (esta precisa logar de novo)
        analyst.UpdatedAt = DateTimeOffset.UtcNow;
        await db.PasswordResetTokens.Where(x => x.AnalystId == analyst.Id).ExecuteDeleteAsync(ct);
        AdminAudit.Add(db, analyst.TenantId, user, "password_changed", "analyst", analyst.Id.ToString());
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>Só PNG/JPEG/WebP com base64 válido e magic bytes conferindo (sem SVG/script).</summary>
    private static bool IsValidAvatarDataUrl(string raw)
    {
        var comma = raw.IndexOf(',');
        if (comma < 0) return false;
        var header = raw[..comma].ToLowerInvariant();
        var kind = header switch
        {
            "data:image/png;base64" => "png",
            "data:image/jpeg;base64" => "jpeg",
            "data:image/webp;base64" => "webp",
            _ => null
        };
        if (kind is null) return false;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(raw[(comma + 1)..]); }
        catch { return false; }
        if (bytes.Length < 12) return false;
        return kind switch
        {
            "png" => bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
            "jpeg" => bytes[0] == 0xFF && bytes[1] == 0xD8,
            "webp" => bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                      bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50,
            _ => false
        };
    }
}
