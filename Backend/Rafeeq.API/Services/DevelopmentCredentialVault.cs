using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Rafeeq.API.Data;

namespace Rafeeq.API.Services;

public sealed class DevelopmentCredentialVault(IDataProtectionProvider protectionProvider, IConfiguration configuration)
{
    private readonly IDataProtector _protector = protectionProvider.CreateProtector("Rafeeq.ElKhair.DevelopmentTestCredentials.v1");

    public string VaultPath => configuration["DevelopmentCredentialVault:Path"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RafeeqElKhair", "development-test-credentials.protected");

    public async Task SaveNewAsync(IReadOnlyList<ProvisionedAccount> accounts, CancellationToken token = default)
    {
        if (accounts.Count == 0) return;
        var directory = Path.GetDirectoryName(VaultPath)!;
        Directory.CreateDirectory(directory);
        var merged = File.Exists(VaultPath) ? Read().ToDictionary(x => x.Email, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, ProvisionedAccount>(StringComparer.OrdinalIgnoreCase);
        foreach (var account in accounts) merged.TryAdd(account.Email, account);
        var plain = JsonSerializer.Serialize(merged.Values.OrderBy(x => x.Email).ToArray());
        var protectedContents = _protector.Protect(plain);
        await File.WriteAllTextAsync(VaultPath, protectedContents, token);
    }

    public async Task SaveOrUpdateAsync(IReadOnlyList<ProvisionedAccount> accounts, CancellationToken token = default)
    {
        if (accounts.Count == 0) return;
        var directory = Path.GetDirectoryName(VaultPath)!;
        Directory.CreateDirectory(directory);
        var merged = File.Exists(VaultPath)
            ? Read().ToDictionary(x => x.Email, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, ProvisionedAccount>(StringComparer.OrdinalIgnoreCase);
        foreach (var account in accounts) merged[account.Email] = account;
        var plain = JsonSerializer.Serialize(merged.Values.OrderBy(x => x.Email).ToArray());
        await File.WriteAllTextAsync(VaultPath, _protector.Protect(plain), token);
    }

    public async Task RenameEmailsAsync(IReadOnlyDictionary<string, string> renames, CancellationToken token = default)
    {
        if (!File.Exists(VaultPath)) return;
        var accounts = Read().ToDictionary(x => x.Email, StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var (oldEmail, newEmail) in renames)
        {
            if (!accounts.Remove(oldEmail, out var account)) continue;
            if (accounts.ContainsKey(newEmail)) throw new InvalidOperationException($"Both legacy and current Development credentials exist for {newEmail}; the credential vault was not overwritten.");
            accounts[newEmail] = account with { Email = newEmail };
            changed = true;
        }
        if (!changed) return;
        var plain = JsonSerializer.Serialize(accounts.Values.OrderBy(x => x.Email).ToArray());
        await File.WriteAllTextAsync(VaultPath, _protector.Protect(plain), token);
    }

    public IReadOnlyList<ProvisionedAccount> Read()
    {
        if (!File.Exists(VaultPath))
            throw new FileNotFoundException("The protected test credential vault is not present for this Windows account. Run Development setup and save the first-run credentials.", VaultPath);
        var protectedContents = File.ReadAllText(VaultPath);
        return JsonSerializer.Deserialize<List<ProvisionedAccount>>(_protector.Unprotect(protectedContents))
            ?? throw new InvalidDataException("The protected Development credential vault could not be read.");
    }
}
