using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CoffeeShop.Authorization;
using CoffeeShop.Models.Api;
using CoffeeShop.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace CoffeeShop.Controllers.Api;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public class AuthApiController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IConfiguration _config;

    public AuthApiController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IConfiguration config)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _config = config;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiLoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] ApiLoginRequest request)
    {
        var user = await _userManager.FindByEmailAsync(request.Email.Trim());
        if (user == null || !user.IsActive)
        {
            return Unauthorized(new { message = "Email hoặc mật khẩu không chính xác." });
        }

        var signInResult = await _signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (signInResult.IsLockedOut)
        {
            return Unauthorized(new { message = "Tài khoản tạm thời bị khóa do đăng nhập sai nhiều lần." });
        }
        if (!signInResult.Succeeded)
        {
            return Unauthorized(new { message = "Email hoặc mật khẩu không chính xác." });
        }

        var roles = (await _userManager.GetRolesAsync(user)).ToList();
        var (token, expiresAtUtc) = GenerateJwtToken(user, roles);

        return Ok(new ApiLoginResponse(
            token,
            expiresAtUtc,
            user.Id,
            user.Email ?? string.Empty,
            user.FullName,
            roles));
    }

    [HttpGet("me")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null || !user.IsActive)
        {
            return Unauthorized();
        }

        var roles = (await _userManager.GetRolesAsync(user)).ToList();
        return Ok(new
        {
            userId = user.Id,
            email = user.Email,
            fullName = user.FullName,
            phone = user.Phone,
            loyaltyPoints = user.LoyaltyPoints,
            roles
        });
    }

    private (string Token, DateTime ExpiresAtUtc) GenerateJwtToken(ApplicationUser user, IEnumerable<string> roles)
    {
        var jwtKey = _config["Jwt:Key"] ?? "DatMocCoffee_SuperSecret_JwtSigningKey_2026_Min32Chars!";
        var issuer = _config["Jwt:Issuer"] ?? "DatMocCoffee.Api";
        var audience = _config["Jwt:Audience"] ?? "DatMocCoffee.Client";
        var expireMinutes = _config.GetValue<int?>("Jwt:ExpireMinutes") ?? 720;

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.UserName ?? user.Email ?? string.Empty),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new("FullName", user.FullName)
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(expireMinutes);

        var jwt = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAtUtc,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(jwt), expiresAtUtc);
    }
}

