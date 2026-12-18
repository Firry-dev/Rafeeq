namespace Rafeeq.API.Models;

/// <summary>ERD association only: composite key, with no additional attributes.</summary>
public sealed class ProjectFollow
{
    public string DonorId { get; set; } = string.Empty;
    public int ProjectId { get; set; }
    public ApplicationUser Donor { get; set; } = null!;
    public Project Project { get; set; } = null!;
}
