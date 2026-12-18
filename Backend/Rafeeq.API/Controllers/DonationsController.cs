using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rafeeq.API.Contracts;
using Rafeeq.API.Data;
using Rafeeq.API.Models;
using Rafeeq.API.Services;

namespace Rafeeq.API.Controllers;

[ApiController]
[Route("api/donations")]
[Authorize(Roles = ApplicationRoles.Donor)]
public sealed class DonationsController(ApplicationDbContext db, UserManager<ApplicationUser> users, IdempotencyKeyService idempotencyKeys) : ControllerBase
{
    [HttpGet("idempotency-key")]
    public async Task<IActionResult> NewIdempotencyKey([FromQuery] int projectId, CancellationToken token)
    {
        if (!await db.Projects.AnyAsync(x => x.ProjectId == projectId && x.ApprovalStatus == ProjectApprovalStatus.Approved, token)) return NotFound();
        return Ok(new { idempotencyKey = idempotencyKeys.Issue() });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<DonationCreatedDto>> Create([FromBody] DirectDonationRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken token)
    {
        if (!idempotencyKeys.TryNormalize(idempotencyKey, out var normalizedKey)) return BadRequest(new MessageResponse("Idempotency-Key must be requested from the API before submitting this donation."));
        var donorId = users.GetUserId(User)!;
        var prior = await db.Donations.SingleOrDefaultAsync(x => x.RequestIdempotencyKey == normalizedKey, token);
        if (prior is not null)
        {
            if (prior.DonorId != donorId) return Conflict(new MessageResponse("This idempotency key belongs to another account."));
            return Ok(new DonationCreatedDto(prior.DonationId, prior.ProjectId, prior.GroupDonationId, prior.Amount, prior.Status, prior.DonationDate));
        }
        var project = await db.Projects.SingleOrDefaultAsync(x => x.ProjectId == request.ProjectId && x.ApprovalStatus == ProjectApprovalStatus.Approved, token);
        if (project is null) return NotFound(new MessageResponse("Approved project was not found."));
        var donation = new Donation { DonorId = donorId, ProjectId = project.ProjectId, Amount = request.Amount,
            DonationDate = DateTimeOffset.UtcNow, Status = DonationStatus.Pending, IsAnonymous = request.IsAnonymous, RequestIdempotencyKey = normalizedKey };
        db.Donations.Add(donation);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException)
        {
            var raced = await db.Donations.AsNoTracking().SingleOrDefaultAsync(x => x.RequestIdempotencyKey == normalizedKey, token);
            if (raced is not null && raced.DonorId == donorId) return Ok(new DonationCreatedDto(raced.DonationId, raced.ProjectId, raced.GroupDonationId, raced.Amount, raced.Status, raced.DonationDate));
            throw;
        }
        await RecordAuditAsync(donorId, "DonationRecorded", donation.DonationId.ToString(), "Direct donation recorded as Pending.", token);
        return CreatedAtAction(nameof(History), new { id = donation.DonationId },
            new DonationCreatedDto(donation.DonationId, donation.ProjectId, null, donation.Amount, donation.Status, donation.DonationDate));
    }

    [HttpGet("mine")]
    public async Task<ActionResult<IReadOnlyList<DonationHistoryDto>>> History(CancellationToken token)
    {
        var donorId = users.GetUserId(User)!;
        var history = await db.Donations.AsNoTracking().Where(x => x.DonorId == donorId)
            .OrderByDescending(x => x.DonationDate)
            .Select(x => new DonationHistoryDto(x.DonationId, x.ProjectId, x.Project.Title, x.GroupDonation == null ? null : x.GroupDonation.Title,
                x.Amount, x.Status, x.DonationDate, x.IsAnonymous, x.PaymentAttempts.OrderByDescending(a => a.CreatedAt).Select(a => new PaymentAttemptSummaryDto(a.PaymentAttemptId, a.Provider, a.PaymentStatus, a.CreatedAt)).ToList())).ToListAsync(token);
        return Ok(history);
    }

    private async Task RecordAuditAsync(string userId, string action, string entityId, string details, CancellationToken token)
    {
        db.AuditLogs.Add(new AuditLog { UserId = userId, Action = action, EntityName = "Donation", EntityId = entityId, Timestamp = DateTimeOffset.UtcNow, Details = details });
        await db.SaveChangesAsync(token);
    }
}

public sealed class DirectDonationRequest : DonationCreateRequest
{
    [Range(1, int.MaxValue)] public int ProjectId { get; init; }
}

[ApiController]
[Route("api/groups")]
public sealed class GroupDonationsController(ApplicationDbContext db, UserManager<ApplicationUser> users, IConfiguration configuration, IdempotencyKeyService idempotencyKeys) : ControllerBase
{
    [HttpGet("{id:int}/contributions/idempotency-key")]
    [Authorize(Roles = ApplicationRoles.Donor)]
    public async Task<IActionResult> NewContributionKey(int id, CancellationToken token)
    {
        var group = await db.GroupDonations.Include(x => x.Project).SingleOrDefaultAsync(x => x.GroupDonationId == id && x.Project.ApprovalStatus == ProjectApprovalStatus.Approved, token);
        if (group is null) return NotFound(); var now = DateTimeOffset.UtcNow;
        if (now < group.StartDate || now >= group.EndDate || group.Status != GroupDonationStatus.Active) return Conflict(new MessageResponse("This group donation is not accepting contributions."));
        return Ok(new { idempotencyKey = idempotencyKeys.Issue() });
    }

    [HttpGet("for-project/{projectId:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<GroupDonationDto>>> ForProject(int projectId, CancellationToken token)
    {
        if (!await db.Projects.AnyAsync(x => x.ProjectId == projectId && x.ApprovalStatus == ProjectApprovalStatus.Approved, token))
            return NotFound(new MessageResponse("Project was not found."));
        var groups = await db.GroupDonations.AsNoTracking().Where(x => x.ProjectId == projectId)
            .OrderByDescending(x => x.CreatedAt).ToListAsync(token);
        var result = new List<GroupDonationDto>();
        foreach (var group in groups) result.Add(await ToDtoAsync(group, token));
        return Ok(result);
    }

    [HttpGet("mine")]
    [Authorize(Roles = ApplicationRoles.Donor)]
    public async Task<ActionResult<IReadOnlyList<GroupDonationDto>>> Mine(CancellationToken token)
    {
        var donorId = users.GetUserId(User)!;
        var groups = await db.GroupDonations.AsNoTracking()
            .Where(x => x.Project.ApprovalStatus == ProjectApprovalStatus.Approved &&
                x.Donations.Any(d => d.DonorId == donorId))
            .OrderByDescending(x => x.CreatedAt).ToListAsync(token);
        var result = new List<GroupDonationDto>();
        foreach (var group in groups) result.Add(await ToDtoAsync(group, token));
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<GroupDonationDto>> Get(int id, CancellationToken token)
    {
        var group = await db.GroupDonations.AsNoTracking().Include(x => x.Project)
            .SingleOrDefaultAsync(x => x.GroupDonationId == id && x.Project.ApprovalStatus == ProjectApprovalStatus.Approved, token);
        if (group is null) return NotFound(new MessageResponse("Group donation was not found."));
        return Ok(await ToDtoAsync(group, token));
    }

    [HttpPost("for-project/{projectId:int}")]
    [Authorize(Roles = ApplicationRoles.Donor)]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<GroupDonationDto>> Create(int projectId, GroupDonationCreateRequest request, CancellationToken token)
    {
        var now = DateTimeOffset.UtcNow;
        if (request.StartDate < now.AddMinutes(-1) || request.EndDate <= request.StartDate)
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { [nameof(request.EndDate)] = ["The group end date must be after its start date, and its start date must not be in the past."] }));
        var project = await db.Projects.SingleOrDefaultAsync(x => x.ProjectId == projectId && x.ApprovalStatus == ProjectApprovalStatus.Approved, token);
        if (project is null) return NotFound(new MessageResponse("Approved project was not found."));
        var group = new GroupDonation { ProjectId = projectId, CreatedByUserId = users.GetUserId(User)!, Title = request.Title.Trim(),
            Description = request.Description.Trim(), TargetAmount = request.TargetAmount, StartDate = request.StartDate,
            EndDate = request.EndDate, Status = GroupDonationStatus.Active, CreatedAt = now };
        db.GroupDonations.Add(group);
        await db.SaveChangesAsync(token);
        db.AuditLogs.Add(new AuditLog { UserId = group.CreatedByUserId, Action = "GroupDonationCreated", EntityName = "GroupDonation", EntityId = group.GroupDonationId.ToString(), Timestamp = DateTimeOffset.UtcNow, Details = "Group Donation created for an approved project." });
        await db.SaveChangesAsync(token);
        group.Project = project;
        return CreatedAtAction(nameof(Get), new { id = group.GroupDonationId }, await ToDtoAsync(group, token));
    }

    [HttpPost("{id:int}/contributions")]
    [Authorize(Roles = ApplicationRoles.Donor)]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<DonationCreatedDto>> Contribute(int id, DonationCreateRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken token)
    {
        if (!idempotencyKeys.TryNormalize(idempotencyKey, out var normalizedKey)) return BadRequest(new MessageResponse("Idempotency-Key must be requested from the API before submitting this contribution."));
        var donorId = users.GetUserId(User)!;
        var prior = await db.Donations.SingleOrDefaultAsync(x => x.RequestIdempotencyKey == normalizedKey, token);
        if (prior is not null)
        {
            if (prior.DonorId != donorId || prior.GroupDonationId != id) return Conflict(new MessageResponse("This idempotency key belongs to another donation."));
            return Ok(new DonationCreatedDto(prior.DonationId, prior.ProjectId, prior.GroupDonationId, prior.Amount, prior.Status, prior.DonationDate));
        }
        var group = await db.GroupDonations.Include(x => x.Project).SingleOrDefaultAsync(x => x.GroupDonationId == id, token);
        if (group is null || group.Project.ApprovalStatus != ProjectApprovalStatus.Approved) return NotFound(new MessageResponse("Group donation was not found."));
        var now = DateTimeOffset.UtcNow;
        if (now < group.StartDate || now >= group.EndDate || group.Status != GroupDonationStatus.Active)
            return Conflict(new MessageResponse("This group donation is not accepting contributions."));
        var donation = new Donation { DonorId = donorId, ProjectId = group.ProjectId, GroupDonationId = group.GroupDonationId,
            Amount = request.Amount, DonationDate = now, Status = DonationStatus.Pending, IsAnonymous = request.IsAnonymous, RequestIdempotencyKey = normalizedKey };
        db.Donations.Add(donation);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException)
        {
            var raced = await db.Donations.AsNoTracking().SingleOrDefaultAsync(x => x.RequestIdempotencyKey == normalizedKey, token);
            if (raced is not null && raced.DonorId == donorId && raced.GroupDonationId == id) return Ok(new DonationCreatedDto(raced.DonationId, raced.ProjectId, raced.GroupDonationId, raced.Amount, raced.Status, raced.DonationDate));
            throw;
        }
        db.AuditLogs.Add(new AuditLog { UserId = donorId, Action = "GroupDonationContributionRecorded", EntityName = "Donation", EntityId = donation.DonationId.ToString(), Timestamp = DateTimeOffset.UtcNow, Details = "Group contribution recorded as Pending." });
        await db.SaveChangesAsync(token);
        return Ok(new DonationCreatedDto(donation.DonationId, donation.ProjectId, donation.GroupDonationId, donation.Amount, donation.Status, donation.DonationDate));
    }

    private async Task<GroupDonationDto> ToDtoAsync(GroupDonation group, CancellationToken token)
    {
        var total = await db.Donations.AsNoTracking().Where(x => x.GroupDonationId == group.GroupDonationId && x.Status == DonationStatus.Confirmed)
            .SumAsync(x => (decimal?)x.Amount, token) ?? 0m;
        var count = await db.Donations.AsNoTracking().CountAsync(x => x.GroupDonationId == group.GroupDonationId && x.Status == DonationStatus.Confirmed, token);
        var remain = Math.Max(0m, group.TargetAmount - total);
        var url = new Uri(new Uri((configuration["Frontend:BaseUrl"] ?? throw new InvalidOperationException("Frontend base URL is required.")).TrimEnd('/') + "/"), $"group.html?id={group.GroupDonationId}").ToString();
        var effectiveStatus = group.Status == GroupDonationStatus.Active && DateTimeOffset.UtcNow >= group.EndDate ? GroupDonationStatus.Closed : group.Status;
        return new GroupDonationDto(group.GroupDonationId, group.ProjectId, group.Title, group.Description, group.TargetAmount, group.StartDate,
            group.EndDate, effectiveStatus, total, remain, group.TargetAmount == 0 ? 0 : Math.Min(100m, total * 100m / group.TargetAmount), count, url,
            group.Status == GroupDonationStatus.Active && DateTimeOffset.UtcNow >= group.StartDate && DateTimeOffset.UtcNow < group.EndDate);
    }
}

[ApiController]
[Route("api/donor/dashboard")]
[Authorize(Roles = ApplicationRoles.Donor)]
public sealed class DonorDashboardController(ApplicationDbContext db, UserManager<ApplicationUser> users) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DonorDashboardDto>> Get(CancellationToken token)
    {
        var donor = await users.GetUserAsync(User);
        if (donor is null) return Unauthorized();
        var donations = db.Donations.AsNoTracking().Where(x => x.DonorId == donor.Id);
        var total = await donations.Where(x => x.Status == DonationStatus.Confirmed).SumAsync(x => (decimal?)x.Amount, token) ?? 0m;
        var count = await donations.CountAsync(token);
        var history = await donations.OrderByDescending(x => x.DonationDate).Take(8)
            .Select(x => new DonationHistoryDto(x.DonationId, x.ProjectId, x.Project.Title, x.GroupDonation == null ? null : x.GroupDonation.Title,
                x.Amount, x.Status, x.DonationDate, x.IsAnonymous, x.PaymentAttempts.OrderByDescending(a => a.CreatedAt).Select(a => new PaymentAttemptSummaryDto(a.PaymentAttemptId, a.Provider, a.PaymentStatus, a.CreatedAt)).ToList())).ToListAsync(token);
        var projectIds = await donations.Select(x => x.ProjectId).Distinct().ToArrayAsync(token);
        var projects = await db.Projects.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId) && x.ApprovalStatus == ProjectApprovalStatus.Approved)
            .Include(x => x.Category).Include(x => x.Organization).OrderBy(x => x.Title).ToListAsync(token);
        var followed = await db.ProjectFollows.AsNoTracking().Where(x => x.DonorId == donor.Id).Select(x => x.ProjectId).ToHashSetAsync(token);
        var cards = await ProjectsController.BuildCardsForDashboardAsync(db, projects, token);
        var followedProjects = await db.Projects.AsNoTracking().Where(x => followed.Contains(x.ProjectId) && x.ApprovalStatus == ProjectApprovalStatus.Approved)
            .Include(x => x.Category).Include(x => x.Organization).OrderBy(x => x.Title).ToListAsync(token);
        var followedCards = await ProjectsController.BuildCardsForDashboardAsync(db, followedProjects, token);
        var followedCount = followedCards.Count;
        return Ok(new DonorDashboardDto(donor.FullName, total, count, followedCount, history, cards, followedCards));
    }
}
