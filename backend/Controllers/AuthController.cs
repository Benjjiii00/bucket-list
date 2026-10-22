using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using BucketListAPI.Models;
using BucketListAPI.ORM;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace BucketListAPI.Controllers;

using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/auth")]
[AllowAnonymous]
public class AuthController : ControllerBase
{
    private readonly BucketListDbContext _context;
    private readonly IConfiguration _config;
    private readonly IPasswordHasher<User> _passwordHasher;
    private const int PasswordMinLength = 8;

    public AuthController(BucketListDbContext context, IConfiguration config, IPasswordHasher<User> passwordHasher)
    {
        _context = context;
        _config = config;
        _passwordHasher = passwordHasher;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        var errors = new Dictionary<string, string>();

        // Validierung
        if (string.IsNullOrWhiteSpace(request.Email))
            errors["email"] = "E-Mail ist erforderlich";
        else if (!IsValidEmail(request.Email))
            errors["email"] = "Ungültiges E-Mail-Format";

        if (string.IsNullOrWhiteSpace(request.Password))
            errors["password"] = "Passwort ist erforderlich";
        else if (request.Password.Length < PasswordMinLength)
            errors["password"] = $"Passwort muss mindestens {PasswordMinLength} Zeichen lang sein";

        if (request.Password != request.ConfirmPassword)
            errors["confirmPassword"] = "Passwörter stimmen nicht überein";

        if (errors.Any())
            return BadRequest(new ErrorResponse("Validierungsfehler", errors));

        // E-Mail bereits vorhanden?
        if (await _context.Users.AnyAsync(u => u.Email == request.Email))
            return Conflict(new ErrorResponse("Diese E-Mail ist bereits registriert"));

        // User erstellen
        var user = new User
        {
            Email = request.Email,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        var token = GenerateJwtToken(user);

        return Ok(new AuthResponse(user.Id, user.Email, token));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var errors = new Dictionary<string, string>();

        if (string.IsNullOrWhiteSpace(request.Email))
            errors["email"] = "E-Mail ist erforderlich";

        if (string.IsNullOrWhiteSpace(request.Password))
            errors["password"] = "Passwort ist erforderlich";

        if (errors.Any())
            return BadRequest(new ErrorResponse("Validierungsfehler", errors));

        // User suchen
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
        if (user == null || !await VerifyPasswordAsync(user, request.Password))
            return Unauthorized(new ErrorResponse("E-Mail oder Passwort sind falsch"));

        var token = GenerateJwtToken(user);

        return Ok(new AuthResponse(user.Id, user.Email, token));
    }

    // Hilfsmethoden
    private async Task<bool> VerifyPasswordAsync(User user, string password)
    {
        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(user, password);
            user.UpdatedAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        if (result == PasswordVerificationResult.Success)
            return true;

        // Bestehende SHA-256-Hashes einmalig migrieren, sobald sich der User anmeldet.
        using var sha256 = SHA256.Create();
        var legacyHash = Convert.ToBase64String(sha256.ComputeHash(Encoding.UTF8.GetBytes(password)));
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(legacyHash),
                Encoding.UTF8.GetBytes(user.PasswordHash)))
            return false;

        user.PasswordHash = _passwordHasher.HashPassword(user, password);
        user.UpdatedAtUtc = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return true;
    }

    private string GenerateJwtToken(User user)
    {
        var jwtSecret = _config["Jwt:Secret"];
        if (string.IsNullOrEmpty(jwtSecret) || jwtSecret.Length < 32)
            throw new InvalidOperationException("JWT Secret muss in appsettings.json konfiguriert sein und mindestens 32 Zeichen lang");

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, user.Id.ToString()),
            new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Email, user.Email)
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"] ?? "bucket-list-api",
            audience: _config["Jwt:Audience"] ?? "bucket-list-client",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(24),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static bool IsValidEmail(string email)
    {
        try
        {
            var addr = new System.Net.Mail.MailAddress(email);
            return addr.Address == email;
        }
        catch
        {
            return false;
        }
    }
}
