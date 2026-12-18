namespace Rafeeq.API.Models;

public sealed class Donation
{
    public int DonationId { get; set; }
    public string DonorId { get; set; } = string.Empty;
    public int ProjectId { get; set; }
    public int? GroupDonationId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset DonationDate { get; set; }
    public DonationStatus Status { get; set; }
    public bool IsAnonymous { get; set; }
    public string? TransactionRef { get; set; }
    public string RequestIdempotencyKey { get; set; } = Guid.NewGuid().ToString();

    public ApplicationUser Donor { get; set; } = null!;
    public Project Project { get; set; } = null!;
    public GroupDonation? GroupDonation { get; set; }
    public ICollection<DonationPaymentAttempt> PaymentAttempts { get; set; } = new List<DonationPaymentAttempt>();
}
