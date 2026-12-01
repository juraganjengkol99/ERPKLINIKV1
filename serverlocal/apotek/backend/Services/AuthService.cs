namespace Apotek.Api.Services;

public static class AuthService
{
    public const string RoleApoteker = "Apoteker Penanggung Jawab (Semua Akses)";
    public const string RoleKasir = "Kasir POS Apotek";
    public const string RoleGudang = "Petugas Gudang & Stok Obat";

    public static string GetRole(HttpContext ctx)
    {
        var role = ctx.Request.Headers["X-Apotek-Role"].FirstOrDefault()?.Trim();
        return string.IsNullOrWhiteSpace(role) ? RoleApoteker : role;
    }

    public static bool IsAllowed(string role, params string[] allowedRoles)
    {
        if (role.Contains("Apoteker", StringComparison.OrdinalIgnoreCase) ||
            role.Contains("Semua Akses", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return allowedRoles.Any(r => role.Contains(r, StringComparison.OrdinalIgnoreCase));
    }

    public static IResult? RequireRole(HttpContext ctx, params string[] allowedRoles)
    {
        var role = GetRole(ctx);
        if (IsAllowed(role, allowedRoles)) return null;
        return Results.Json(
            new { message = $"Akses ditolak: Role '{role}' tidak memiliki izin untuk operasi ini." },
            statusCode: StatusCodes.Status403Forbidden
        );
    }
}
