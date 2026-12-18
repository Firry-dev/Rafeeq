using System.ComponentModel.DataAnnotations;
using Rafeeq.API.Models;

namespace Rafeeq.API.Contracts;

public sealed record CategoryDto(int CategoryId, string Name, string Description);
public sealed record ProjectCardDto(
    int ProjectId, string Title, string Description, decimal TargetAmount, string? CoverImageUrl,
    DateTimeOffset StartDate, DateTimeOffset EndDate, ProjectExecutionStatus ProjectStatus,
    int CategoryId, string Category, int OrganizationId, string Organization,
    decimal ConfirmedDonations, decimal ApprovedExpenses, decimal RemainingBalance, int DonorCount);
public sealed record ExpenseSummaryDto(int ExpenseId, string Description, decimal Amount, DateTimeOffset ExpenseDate);
public sealed record MilestoneMediaDto(int MediaId, string FileUrl, string MediaType, string Caption, DateTimeOffset UploadedAt);
public sealed record MilestoneUpdateDto(int UpdateId, string Description, DateTimeOffset CreatedAt, IReadOnlyList<MilestoneMediaDto> Media);
public sealed record MilestoneDto(int MilestoneId, string Title, string Description, DateTimeOffset StartDate, DateTimeOffset DueDate, DateTimeOffset? CompletedAt, int DisplayOrder, MilestoneStatus Status, IReadOnlyList<MilestoneUpdateDto> Updates);
public sealed record ProjectDetailsDto(ProjectCardDto Project, IReadOnlyList<ExpenseSummaryDto> ApprovedExpenses, IReadOnlyList<MilestoneDto> Milestones, bool IsFollowed);
public sealed record DonationCreatedDto(int DonationId, int ProjectId, int? GroupDonationId, decimal Amount, DonationStatus Status, DateTimeOffset DonationDate);
public sealed record GroupDonationDto(int GroupDonationId, int ProjectId, string Title, string Description, decimal TargetAmount, DateTimeOffset StartDate, DateTimeOffset EndDate, GroupDonationStatus Status, decimal ConfirmedTotal, decimal RemainingAmount, decimal ProgressPercent, int ContributionCount, string ShareUrl, bool CanContribute);
public sealed record DonorDashboardDto(string FullName, decimal ConfirmedTotal, int DonationCount, int FollowedProjectCount, IReadOnlyList<DonationHistoryDto> RecentDonations, IReadOnlyList<ProjectCardDto> DonatedProjects, IReadOnlyList<ProjectCardDto> FollowedProjects);
public sealed record PaymentAttemptSummaryDto(int PaymentAttemptId, string Provider, PaymentAttemptStatus PaymentStatus, DateTimeOffset CreatedAt);
public sealed record DonationHistoryDto(int DonationId, int ProjectId, string ProjectTitle, string? GroupTitle, decimal Amount, DonationStatus Status, DateTimeOffset DonationDate, bool IsAnonymous, IReadOnlyList<PaymentAttemptSummaryDto> PaymentAttempts);

public class DonationCreateRequest
{
    [Range(typeof(decimal), "0.01", "9999999999999999.99")]
    public decimal Amount { get; init; }
    public bool IsAnonymous { get; init; }
}

public sealed class GroupDonationCreateRequest
{
    [Required, StringLength(200, MinimumLength = 3)] public string Title { get; init; } = string.Empty;
    [Required, StringLength(2000, MinimumLength = 3)] public string Description { get; init; } = string.Empty;
    [Range(typeof(decimal), "0.01", "9999999999999999.99")] public decimal TargetAmount { get; init; }
    public DateTimeOffset StartDate { get; init; }
    public DateTimeOffset EndDate { get; init; }
}
