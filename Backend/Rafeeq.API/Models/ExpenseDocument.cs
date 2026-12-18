namespace Rafeeq.API.Models;

public sealed class ExpenseDocument
{
    public int DocumentId { get; set; }
    public int ExpenseId { get; set; }
    public string FileUrl { get; set; } = string.Empty;
    public string DocumentType { get; set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; set; }

    public ProjectExpense Expense { get; set; } = null!;
}
