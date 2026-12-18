namespace Rafeeq.API.Models;

public sealed class AuditLog
{
    public long AuditLogId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string EntityName { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; }
    public string Details { get; set; } = string.Empty;

    public ApplicationUser User { get; set; } = null!;
}
