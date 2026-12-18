namespace Rafeeq.API.Models;

public sealed class ProjectMilestone
{
    public int MilestoneId { get; set; }
    public int ProjectId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset StartDate { get; set; }
    public DateTimeOffset DueDate { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int DisplayOrder { get; set; }
    public MilestoneStatus Status { get; set; }

    public Project Project { get; set; } = null!;
    public ICollection<MilestoneUpdate> Updates { get; set; } = new List<MilestoneUpdate>();
}
