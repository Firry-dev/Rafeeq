namespace Rafeeq.API.Models;

public sealed class MilestoneUpdate
{
    public int UpdateId { get; set; }
    public int MilestoneId { get; set; }
    public string CreatedByUserId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ProjectMilestone Milestone { get; set; } = null!;
    public ApplicationUser CreatedByUser { get; set; } = null!;
    public ICollection<MilestoneMedia> Media { get; set; } = new List<MilestoneMedia>();
}
