namespace Rafeeq.API.Models;

public sealed class Organization
{
    public int OrganizationId { get; set; }
    public string ManagerUserId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string? LogoUrl { get; set; }
    public OrganizationVerificationStatus VerificationStatus { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public ApplicationUser Manager { get; set; } = null!;
    public ICollection<Project> Projects { get; set; } = new List<Project>();
}
