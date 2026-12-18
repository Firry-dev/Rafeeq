using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Rafeeq.API.Contracts;
using Rafeeq.API.Data;
using Rafeeq.API.Models;
using Rafeeq.API.Services;

namespace Rafeeq.API.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("authentication")]
public sealed class AuthController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IAntiforgery antiforgery,
    IEmailSenderService emailSender,
    IConfiguration configuration,
    IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet("csrf")]
    [AllowAnonymous]
    public ActionResult<CsrfTokenResponse> GetCsrfToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new CsrfTokenResponse(tokens.RequestToken ?? string.Empty));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthenticatedUserResponse>> Me()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1) return Forbid();
        var role = roles[0];
        return Ok(new AuthenticatedUserResponse(user.Id, user.Email ?? string.Empty, user.FullName, role, DashboardRoutes.ForRole(role)));
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var role = request.Role.Trim();
        if (role is not (ApplicationRoles.Donor or ApplicationRoles.OrganizationManager))
            return BadRequest(new MessageResponse("Public registration is limited to Donor and Organization Manager accounts."));

        var user = new ApplicationUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            FullName = request.FullName.Trim(),
            EmailConfirmed = environment.IsDevelopment(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            return ValidationProblem(new ValidationProblemDetails(result.Errors.ToDictionary(x => x.Code, x => new[] { x.Description })));

        var roleResult = await userManager.AddToRoleAsync(user, role);
        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return Problem("The account could not be assigned its role.", statusCode: StatusCodes.Status500InternalServerError);
        }

        if (environment.IsDevelopment())
        {
            await signInManager.SignInAsync(user, isPersistent: false);
            return Ok(new AuthenticatedUserResponse(user.Id, user.Email!, user.FullName, role, DashboardRoutes.ForRole(role)));
        }

        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token));
        var verifyUrl = BuildFrontendUrl("verify-email.html", new Dictionary<string, string?>
        {
            ["userId"] = user.Id,
            ["token"] = encodedToken
        });
        await emailSender.SendAsync(user.Email!, "Verify your Rafeeq account", verifyUrl, HttpContext.RequestAborted);
        return Accepted(new MessageResponse("Account created. Check your email for the verification link."));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var result = await signInManager.PasswordSignInAsync(
            request.Email.Trim(), request.Password, request.RememberMe, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            var code = result.IsNotAllowed ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized;
            return StatusCode(code, new MessageResponse(result.IsNotAllowed
                ? "Verify your email before signing in."
                : "The email or password is incorrect."));
        }

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            await signInManager.SignOutAsync();
            return Unauthorized();
        }

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1 || !ApplicationRoles.All.Contains(roles[0], StringComparer.Ordinal))
        {
            await signInManager.SignOutAsync();
            return Forbid();
        }

        var role = roles[0];
        return Ok(new AuthenticatedUserResponse(user.Id, user.Email ?? string.Empty, user.FullName, role, DashboardRoutes.ForRole(role)));
    }

    [HttpPost("logout")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return Ok(new MessageResponse("Signed out."));
    }

    [HttpGet("confirm-email")]
    [AllowAnonymous]
    public async Task<IActionResult> ConfirmEmail([FromQuery] string userId, [FromQuery] string token)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null) return BadRequest(new MessageResponse("The verification link is invalid or expired."));
        try
        {
            var decoded = System.Text.Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
            var result = await userManager.ConfirmEmailAsync(user, decoded);
            return result.Succeeded ? Ok(new MessageResponse("Email verified.")) : BadRequest(new MessageResponse("The verification link is invalid or expired."));
        }
        catch (FormatException)
        {
            return BadRequest(new MessageResponse("The verification link is invalid or expired."));
        }
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not null && await userManager.IsEmailConfirmedAsync(user))
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token));
            var url = BuildFrontendUrl("reset-password.html", new Dictionary<string, string?>
            {
                ["email"] = user.Email,
                ["token"] = encodedToken
            });
            await emailSender.SendAsync(user.Email!, "Reset your Rafeeq password", url, HttpContext.RequestAborted);
        }

        return Ok(new MessageResponse("If the account exists and is verified, a password reset link has been sent."));
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null) return BadRequest(new MessageResponse("The reset link is invalid or expired."));
        try
        {
            var decoded = System.Text.Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
            var result = await userManager.ResetPasswordAsync(user, decoded, request.NewPassword);
            if (!result.Succeeded)
                return ValidationProblem(new ValidationProblemDetails(result.Errors.ToDictionary(x => x.Code, x => new[] { x.Description })));
            return Ok(new MessageResponse("Password reset complete."));
        }
        catch (FormatException)
        {
            return BadRequest(new MessageResponse("The reset link is invalid or expired."));
        }
    }

    private string BuildFrontendUrl(string page, IDictionary<string, string?> query)
    {
        var baseUrl = configuration["Frontend:BaseUrl"]
            ?? throw new InvalidOperationException("Frontend:BaseUrl must be configured for this environment.");
        var uri = new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), page);
        return QueryHelpers.AddQueryString(uri.ToString(), query);
    }
}
