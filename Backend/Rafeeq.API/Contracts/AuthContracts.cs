using System.ComponentModel.DataAnnotations;

namespace Rafeeq.API.Contracts;

public sealed class RegisterRequest
{
    [Required, StringLength(160, MinimumLength = 2)]
    public string FullName { get; init; } = string.Empty;
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;
    [Required, MinLength(12)]
    public string Password { get; init; } = string.Empty;
    [Required]
    public string Role { get; init; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;
    [Required]
    public string Password { get; init; } = string.Empty;
    public bool RememberMe { get; init; }
}

public sealed class ForgotPasswordRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;
}

public sealed class ResetPasswordRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;
    [Required]
    public string Token { get; init; } = string.Empty;
    [Required, MinLength(12)]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed record AuthenticatedUserResponse(string Id, string Email, string FullName, string Role, string DashboardPath);
public sealed record CsrfTokenResponse(string RequestToken);
public sealed record MessageResponse(string Message);
