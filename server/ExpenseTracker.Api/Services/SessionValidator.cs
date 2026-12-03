using ExpenseTracker.Api.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Services;

/// <summary>
/// Rejects a sign-in token whose account no longer exists or whose security stamp has changed
/// (after a password change or "sign out everywhere"), so old tokens stop working straight away.
/// </summary>
public static class SessionValidator
{
    public const string StampClaim = "sst";

    public static async Task ValidateAsync(TokenValidatedContext ctx)
    {
        var principal = ctx.Principal!;
        var sub = principal.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        var stamp = principal.FindFirst(StampClaim)?.Value;
        if (!Guid.TryParse(sub, out var userId) || !Guid.TryParse(stamp, out var tokenStamp))
        {
            ctx.Fail("Invalid session.");
            return;
        }

        var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var current = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (Guid?)u.SecurityStamp)
            .FirstOrDefaultAsync(ctx.HttpContext.RequestAborted);
        if (current != tokenStamp) ctx.Fail("Session has ended.");
    }
}
