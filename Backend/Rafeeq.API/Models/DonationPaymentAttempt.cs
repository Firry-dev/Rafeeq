namespace Rafeeq.API.Models;

/// <summary>Provider result kept separate from Donation.Status.</summary>
public sealed class DonationPaymentAttempt
{
    public int PaymentAttemptId { get; set; }
    public int DonationId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string ProviderOrderReference { get; set; } = string.Empty;
    public string? ProviderTransactionReference { get; set; }
    public PaymentAttemptStatus PaymentStatus { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Donation Donation { get; set; } = null!;
}
