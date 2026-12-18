using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Rafeeq.API.Services;

public sealed class IdempotencyKeyService(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("Rafeeq.ElKhair.BackendIssuedIdempotencyKey.v1");

    public string Issue() => _protector.Protect(Guid.NewGuid().ToString("N"));

    public bool TryNormalize(string? token, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 512) return false;
        try
        {
            var raw = _protector.Unprotect(token);
            if (!Guid.TryParseExact(raw, "N", out _)) return false;
            normalized = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
            return true;
        }
        catch (CryptographicException) { return false; }
    }
}
