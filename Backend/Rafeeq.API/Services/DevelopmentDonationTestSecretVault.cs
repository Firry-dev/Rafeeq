using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Rafeeq.API.Services;

public sealed class DevelopmentDonationTestSecretVault(IDataProtectionProvider provider, IConfiguration configuration)
{
    private readonly IDataProtector _protector = provider.CreateProtector("Rafeeq.ElKhair.DevelopmentDonationStatusTest.v1");
    private string PathName => configuration["DevelopmentDonationTestVault:Path"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RafeeqElKhair", "development-donation-test-secret.protected");

    public string GetOrCreate()
    {
        if (File.Exists(PathName)) return _protector.Unprotect(File.ReadAllText(PathName));
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        var protectedValue = _protector.Protect(secret);
        try { File.WriteAllText(PathName, protectedValue); }
        catch (IOException) when (File.Exists(PathName)) { return _protector.Unprotect(File.ReadAllText(PathName)); }
        return secret;
    }

    public string Read() => _protector.Unprotect(File.ReadAllText(PathName));
}
