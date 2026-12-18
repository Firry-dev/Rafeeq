namespace Rafeeq.API.Models;

public sealed class ProjectExpense
{
    public int ExpenseId { get; set; }
    public int ProjectId { get; set; }
    public string RecordedByUserId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTimeOffset ExpenseDate { get; set; }
    public ExpenseApprovalStatus ApprovalStatus { get; set; }
    public string? RejectionReason { get; set; }
    public string? ApprovedByUserId { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Project Project { get; set; } = null!;
    public ApplicationUser RecordedByUser { get; set; } = null!;
    public ApplicationUser? ApprovedByUser { get; set; }
    public ICollection<ExpenseDocument> Documents { get; set; } = new List<ExpenseDocument>();
}
