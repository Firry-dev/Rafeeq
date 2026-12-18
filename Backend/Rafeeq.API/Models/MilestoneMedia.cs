namespace Rafeeq.API.Models;

public sealed class MilestoneMedia
{
    public int MediaId { get; set; }
    public int UpdateId { get; set; }
    public string FileUrl { get; set; } = string.Empty;
    public string MediaType { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; set; }

    public MilestoneUpdate Update { get; set; } = null!;
}
