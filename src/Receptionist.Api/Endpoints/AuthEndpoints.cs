using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Receptionist.Api.Data;
using Receptionist.Api.Data.Entities;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Receptionist.Api.Endpoints;

public record RegisterRequest(string BusinessName, string TimeZone, string Email, string Password);
public record LoginRequest(string Email, string Password);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/auth/register", Register);

        app.MapPost("/auth/login", Login);
        app.MapGet("/auth/me", (ClaimsPrincipal user) => Results.Ok(new
        {
            userId = user.FindFirstValue("sub"),
            tenantId = user.FindFirstValue("tenant_id")
        })).RequireAuthorization();
    }

    private static async Task<IResult> Register(
        RegisterRequest request, AppDbContext db, IPasswordHasher<User> hasher)
    {
        if (string.IsNullOrWhiteSpace(request.BusinessName) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            request.Password is not { Length: >= 8 } ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(request.TimeZone ?? "", out _))
        {
            return Results.BadRequest("Check the business name, email, time zone and password (8+ characters).");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email))
            return Results.Conflict("Email is already registered.");

        var user = new User
        {
            Tenant = new Tenant { Name = request.BusinessName.Trim(), TimeZone = request.TimeZone! },
            Email = email,
            PasswordHash = "",
            Role = "Owner"
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict("Email is already registered.");
        }

        return Results.Created((string?)null, new { userId = user.Id, tenantId = user.TenantId });
    }

    private static async Task<IResult> Login(
        LoginRequest request, AppDbContext db, IPasswordHasher<User> hasher, IConfiguration config)
    {
        var email = request.Email?.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);

        if (user is null || hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password ?? "")
            == PasswordVerificationResult.Failed)
            return Results.Unauthorized();

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "receptionist",
            Audience = "receptionist",
            Expires = DateTime.UtcNow.AddMinutes(30),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = user.Id.ToString(),
                ["tenant_id"] = user.TenantId.ToString(),
                ["role"] = user.Role
            },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!)),
                SecurityAlgorithms.HmacSha256)
        });

        return Results.Ok(new { accessToken = token });
    }
}