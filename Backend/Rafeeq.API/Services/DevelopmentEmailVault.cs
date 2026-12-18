using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Rafeeq.API.Services;

public sealed record DevelopmentEmailMessage(Guid Id, string Email, string Subject, string Body, DateTimeOffset SentAt);

public sealed class DevelopmentEmailVault(IDataProtectionProvider protectionProvider, IConfiguration configuration)
{
    private readonly IDataProtector _protector = protectionProvider.CreateProtector("Rafeeq.ElKhair.DevelopmentEmailInbox.v1");
    private readonly SemaphoreSlim _gate = new(1, 1);
    public string VaultPath => configuration["DevelopmentEmailVault:Path"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RafeeqElKhair", "development-email-inbox.protected");

    public async Task StoreAsync(string email, string subject, string body, CancellationToken token)
    {
        await _gate.WaitAsync(token);
        try
        {
            var messages = (await ReadAsync(token)).ToList();
            messages.Add(new DevelopmentEmailMessage(Guid.NewGuid(), email, subject, body, DateTimeOffset.UtcNow));
            if (messages.Count > 100) messages.RemoveRange(0, messages.Count - 100);
            var protectedJson = _protector.Protect(JsonSerializer.Serialize(messages));
            var directory = Path.GetDirectoryName(VaultPath)!;
            Directory.CreateDirectory(directory);
            var tempPath = VaultPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, protectedJson, token);
            File.Move(tempPath, VaultPath, true);
        }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<DevelopmentEmailMessage>> ReadAsync(CancellationToken token = default)
    {
        if (!File.Exists(VaultPath)) return [];
        var protectedJson = await File.ReadAllTextAsync(VaultPath, token);
        return JsonSerializer.Deserialize<List<DevelopmentEmailMessage>>(_protector.Unprotect(protectedJson)) ?? [];
    }
}
