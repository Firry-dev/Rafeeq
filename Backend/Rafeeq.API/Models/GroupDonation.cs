namespace Rafeeq.API.Models;

public sealed class GroupDonation
{
    public int GroupDonationId { get; set; }
    public int ProjectId { get; set; }
    public string CreatedByUserId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal TargetAmount { get; set; }
    public DateTimeOffset StartDate { get; set; }
    public DateTimeOffset EndDate { get; set; }
    public GroupDonationStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Project Project { get; set; } = null!;
    public ApplicationUser CreatedByUser { get; set; } = null!;
    public ICollection<Donation> Donations { get; set; } = new List<Donation>();
}
