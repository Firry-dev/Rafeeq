namespace Rafeeq.API.Models;

public sealed class Project
{
    public int ProjectId { get; set; }
    public int OrganizationId { get; set; }
    public int CategoryId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal TargetAmount { get; set; }
    public string? CoverImageUrl { get; set; }
    public DateTimeOffset StartDate { get; set; }
    public DateTimeOffset EndDate { get; set; }
    public ProjectApprovalStatus ApprovalStatus { get; set; }
    public ProjectExecutionStatus ProjectStatus { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? RejectionReason { get; set; }
    public string? ReviewedByAdminId { get; set; }

    public Organization Organization { get; set; } = null!;
    public ProjectCategory Category { get; set; } = null!;
    public ApplicationUser? ReviewedByAdmin { get; set; }
    public ICollection<Donation> Donations { get; set; } = new List<Donation>();
    public ICollection<GroupDonation> GroupDonations { get; set; } = new List<GroupDonation>();
    public ICollection<ProjectMilestone> Milestones { get; set; } = new List<ProjectMilestone>();
    public ICollection<ProjectExpense> Expenses { get; set; } = new List<ProjectExpense>();
    public ICollection<ProjectFollow> Follows { get; set; } = new List<ProjectFollow>();
}
