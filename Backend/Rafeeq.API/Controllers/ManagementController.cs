using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rafeeq.API.Data;
using Rafeeq.API.Models;

namespace Rafeeq.API.Controllers;

public sealed record OrganizationRequest([Required, StringLength(200, MinimumLength = 2)] string Name,
    [Required, StringLength(4000, MinimumLength = 10)] string Description, [EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(32)] string PhoneNumber, [Required, StringLength(500)] string Address);
public sealed record ProjectRequest(int CategoryId, [Required, StringLength(200, MinimumLength = 5)] string Title,
    [Required, StringLength(6000, MinimumLength = 20)] string Description, [Range(typeof(decimal), "0.01", "9999999999999999.99")] decimal TargetAmount,
    [StringLength(500)] string? CoverImageUrl, DateTimeOffset StartDate, DateTimeOffset EndDate);
public sealed record MilestoneRequest([Required, StringLength(200, MinimumLength = 2)] string Title,
    [Required, StringLength(3000, MinimumLength = 5)] string Description, DateTimeOffset StartDate, DateTimeOffset DueDate, int DisplayOrder);
public sealed record UpdateRequest([Required, StringLength(5000, MinimumLength = 5)] string Description);
public sealed record ExpenseRequest([Required, StringLength(3000, MinimumLength = 3)] string Description,
    [Range(typeof(decimal), "0.01", "9999999999999999.99")] decimal Amount, DateTimeOffset ExpenseDate);
public sealed record ReviewRequest([StringLength(2000, MinimumLength = 3)] string? Reason);
public sealed record CategoryRequest([Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, StringLength(1000, MinimumLength = 2)] string Description);
public sealed record OperationMessage(string Message);

[ApiController, Route("api/organization"), Authorize(Roles = ApplicationRoles.OrganizationManager)]
public sealed class OrganizationController(ApplicationDbContext db, UserManager<ApplicationUser> users, IWebHostEnvironment env) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var managerId = users.GetUserId(User)!;
        var org = await db.Organizations.Include(x => x.Projects).SingleOrDefaultAsync(x => x.ManagerUserId == managerId, ct);
        if (org is null) return Ok(new { hasOrganization = false, verificationStatus = (string?)null, projects = Array.Empty<object>() });
        var projects = await db.Projects.AsNoTracking().Where(x => x.OrganizationId == org.OrganizationId)
            .Select(x => new { x.ProjectId, x.CategoryId, x.Title, x.Description, x.CoverImageUrl, x.ApprovalStatus, x.ProjectStatus, x.RejectionReason, x.StartDate, x.EndDate, x.TargetAmount }).ToListAsync(ct);
        var projectIds = projects.Select(x => x.ProjectId).ToArray();
        var confirmedByProject = await db.Donations.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId) && x.Status == DonationStatus.Confirmed)
            .GroupBy(x => x.ProjectId).Select(g => new { ProjectId = g.Key, Total = g.Sum(x => x.Amount) }).ToDictionaryAsync(x => x.ProjectId, x => x.Total, ct);
        var approvedExpensesByProject = await db.ProjectExpenses.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId) && x.ApprovalStatus == ExpenseApprovalStatus.Approved)
            .GroupBy(x => x.ProjectId).Select(g => new { ProjectId = g.Key, Total = g.Sum(x => x.Amount) }).ToDictionaryAsync(x => x.ProjectId, x => x.Total, ct);
        var milestoneSummary = await db.ProjectMilestones.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId))
            .GroupBy(x => x.ProjectId).Select(g => new { ProjectId = g.Key, Total = g.Count(), Completed = g.Count(x => x.Status == MilestoneStatus.Completed), InProgress = g.Count(x => x.Status == MilestoneStatus.InProgress) }).ToDictionaryAsync(x => x.ProjectId, ct);
        var confirmedDonationTrend = await db.Donations.AsNoTracking()
            .Where(x => projectIds.Contains(x.ProjectId) && x.Status == DonationStatus.Confirmed)
            .GroupBy(x => new { x.DonationDate.Year, x.DonationDate.Month })
            .OrderBy(x => x.Key.Year).ThenBy(x => x.Key.Month)
            .Select(g => new { year = g.Key.Year, month = g.Key.Month, total = g.Sum(x => x.Amount), count = g.Count() })
            .ToListAsync(ct);
        var projectSummaries = projects.Select(p => new { p.ProjectId, p.Title, p.ApprovalStatus, p.ProjectStatus, p.TargetAmount,
            ConfirmedDonations = confirmedByProject.GetValueOrDefault(p.ProjectId), ApprovedExpenses = approvedExpensesByProject.GetValueOrDefault(p.ProjectId),
            FundingProgressPercent = p.TargetAmount <= 0 ? 0 : Math.Min(100m, confirmedByProject.GetValueOrDefault(p.ProjectId) * 100m / p.TargetAmount),
            MilestoneCount = milestoneSummary.TryGetValue(p.ProjectId, out var m) ? m.Total : 0,
            CompletedMilestones = milestoneSummary.TryGetValue(p.ProjectId, out m) ? m.Completed : 0,
            InProgressMilestones = milestoneSummary.TryGetValue(p.ProjectId, out m) ? m.InProgress : 0 });
        return Ok(new { hasOrganization = true, organizationId = org.OrganizationId, org.Name, org.Description, org.Email, org.PhoneNumber, org.Address,
            verificationStatus = org.VerificationStatus, projects, projectSummaries,
            confirmedDonations = confirmedByProject.Values.Sum(), approvedExpenses = approvedExpensesByProject.Values.Sum(), confirmedDonationTrend,
            pendingExpenses = await db.ProjectExpenses.CountAsync(x => projectIds.Contains(x.ProjectId) && x.ApprovalStatus == ExpenseApprovalStatus.Pending, ct),
            rejectedExpenses = await db.ProjectExpenses.CountAsync(x => projectIds.Contains(x.ProjectId) && x.ApprovalStatus == ExpenseApprovalStatus.Rejected, ct) });
    }

    [HttpPut("profile"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateOrganization(OrganizationRequest request, CancellationToken ct)
    {
        var org = await db.Organizations.SingleOrDefaultAsync(x => x.ManagerUserId == users.GetUserId(User), ct);
        if (org is null) return NotFound();
        org.Name = request.Name.Trim(); org.Description = request.Description.Trim(); org.Email = request.Email.Trim(); org.PhoneNumber = request.PhoneNumber.Trim(); org.Address = request.Address.Trim();
        await db.SaveChangesAsync(ct); await AuditAsync("OrganizationUpdated", "Organization", org.OrganizationId.ToString(), "Organization profile updated by its manager.", ct); return Ok(new { org.OrganizationId, org.Name, org.VerificationStatus });
    }

    [HttpPost("profile"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterOrganization(OrganizationRequest request, CancellationToken ct)
    {
        var id = users.GetUserId(User)!;
        if (await db.Organizations.AnyAsync(x => x.ManagerUserId == id, ct)) return Conflict(new OperationMessage("An organization profile already exists for this account."));
        var org = new Organization { ManagerUserId = id, Name = request.Name.Trim(), Description = request.Description.Trim(), Email = request.Email.Trim(), PhoneNumber = request.PhoneNumber.Trim(), Address = request.Address.Trim(), VerificationStatus = OrganizationVerificationStatus.Pending, CreatedAt = DateTimeOffset.UtcNow };
        db.Organizations.Add(org); await db.SaveChangesAsync(ct); await AuditAsync("OrganizationSubmitted", "Organization", org.OrganizationId.ToString(), "Organization profile submitted for review.", ct);
        return CreatedAtAction(nameof(Dashboard), new { }, new { org.OrganizationId, org.VerificationStatus });
    }

    [HttpPost("projects"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateProject(ProjectRequest request, CancellationToken ct)
    {
        var org = await db.Organizations.SingleOrDefaultAsync(x => x.ManagerUserId == users.GetUserId(User), ct);
        if (org is null) return Conflict(new OperationMessage("Submit an organization profile first."));
        if (org.VerificationStatus != OrganizationVerificationStatus.Approved) return Conflict(new OperationMessage("The organization must be approved before submitting projects."));
        if (request.EndDate < request.StartDate) return BadRequest(new OperationMessage("Project end date must be on or after its start date."));
        if (!await db.ProjectCategories.AnyAsync(x => x.CategoryId == request.CategoryId && x.IsActive, ct)) return BadRequest(new OperationMessage("Choose an active project category."));
        var p = new Project { OrganizationId = org.OrganizationId, CategoryId = request.CategoryId, Title = request.Title.Trim(), Description = request.Description.Trim(), TargetAmount = request.TargetAmount, CoverImageUrl = request.CoverImageUrl, StartDate = request.StartDate, EndDate = request.EndDate, ApprovalStatus = ProjectApprovalStatus.Pending, ProjectStatus = ProjectExecutionStatus.Ongoing, CreatedAt = DateTimeOffset.UtcNow };
        db.Projects.Add(p); await db.SaveChangesAsync(ct); await AuditAsync("ProjectSubmitted", "Project", p.ProjectId.ToString(), "Project submitted for review.", ct);
        return Created($"/api/organization/projects/{p.ProjectId}", new { p.ProjectId, p.ApprovalStatus });
    }

    [HttpPut("projects/{projectId:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProject(int projectId, ProjectRequest request, CancellationToken ct)
    {
        var p = await OwnedProject(projectId, ct); if (p is null) return NotFound();
        if (p.ApprovalStatus == ProjectApprovalStatus.Approved) return Conflict(new OperationMessage("Approved projects cannot be edited through the submission workflow."));
        if (request.EndDate < request.StartDate || !await db.ProjectCategories.AnyAsync(x => x.CategoryId == request.CategoryId && x.IsActive, ct)) return BadRequest(new OperationMessage("Project dates or category are invalid."));
        p.CategoryId = request.CategoryId; p.Title = request.Title.Trim(); p.Description = request.Description.Trim(); p.TargetAmount = request.TargetAmount; p.CoverImageUrl = request.CoverImageUrl; p.StartDate = request.StartDate; p.EndDate = request.EndDate; p.ApprovalStatus = ProjectApprovalStatus.Pending; p.RejectionReason = null;
        await db.SaveChangesAsync(ct); await AuditAsync("ProjectResubmitted", "Project", p.ProjectId.ToString(), "Project updated and resubmitted.", ct); return Ok(new { p.ProjectId, p.Title, p.ApprovalStatus, p.RejectionReason });
    }

    [HttpPut("projects/{projectId:int}/status"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProjectStatus(int projectId, [FromBody] ProjectExecutionStatus status, CancellationToken ct)
    {
        if (!Enum.IsDefined(status)) return BadRequest(new OperationMessage("Choose a valid project status."));
        var p = await OwnedProject(projectId, ct); if (p is null) return NotFound();
        if (p.ApprovalStatus != ProjectApprovalStatus.Approved) return Conflict(new OperationMessage("Only approved projects can be updated during execution."));
        p.ProjectStatus = status; await db.SaveChangesAsync(ct); await AuditAsync("ProjectStatusUpdated", "Project", p.ProjectId.ToString(), "Project execution status updated by its manager.", ct);
        return Ok(new { p.ProjectId, p.ProjectStatus });
    }

    [HttpGet("projects/{projectId:int}/milestones")]
    public async Task<IActionResult> Milestones(int projectId, CancellationToken ct) => await OwnedProject(projectId, ct) is null ? NotFound() : Ok(await db.ProjectMilestones.Where(x => x.ProjectId == projectId).OrderBy(x => x.DisplayOrder).Select(x => new { x.MilestoneId, x.ProjectId, x.Title, x.Description, x.StartDate, x.DueDate, x.CompletedAt, x.DisplayOrder, x.Status, updates = x.Updates.OrderByDescending(u => u.CreatedAt).Select(u => new { u.UpdateId, u.Description, u.CreatedAt, media = u.Media.Select(m => new { m.MediaId, m.FileUrl, m.MediaType, m.Caption }).ToList() }).ToList() }).ToListAsync(ct));

    [HttpPost("projects/{projectId:int}/milestones"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateMilestone(int projectId, MilestoneRequest request, CancellationToken ct)
    {
        if (await OwnedProject(projectId, ct) is null) return NotFound();
        if (request.DueDate < request.StartDate) return BadRequest(new OperationMessage("Milestone due date must not precede its start date."));
        var m = new ProjectMilestone { ProjectId = projectId, Title = request.Title.Trim(), Description = request.Description.Trim(), StartDate = request.StartDate, DueDate = request.DueDate, DisplayOrder = request.DisplayOrder, Status = MilestoneStatus.NotStarted };
        db.ProjectMilestones.Add(m); await db.SaveChangesAsync(ct); return Created($"/api/organization/milestones/{m.MilestoneId}", new { m.MilestoneId, m.ProjectId, m.Title, m.Description, m.StartDate, m.DueDate, m.DisplayOrder, m.Status });
    }

    [HttpPut("milestones/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMilestone(int id, MilestoneRequest request, CancellationToken ct)
    {
        var m = await db.ProjectMilestones.Include(x => x.Project).ThenInclude(x => x.Organization).SingleOrDefaultAsync(x => x.MilestoneId == id && x.Project.Organization.ManagerUserId == users.GetUserId(User), ct);
        if (m is null) return NotFound(); if (request.DueDate < request.StartDate) return BadRequest(new OperationMessage("Milestone due date must not precede its start date."));
        m.Title = request.Title.Trim(); m.Description = request.Description.Trim(); m.StartDate = request.StartDate; m.DueDate = request.DueDate; m.DisplayOrder = request.DisplayOrder; await db.SaveChangesAsync(ct); return Ok(new { m.MilestoneId, m.ProjectId, m.Title, m.Description, m.StartDate, m.DueDate, m.DisplayOrder, m.Status });
    }

    [HttpPut("milestones/{id:int}/status"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SetMilestoneStatus(int id, [FromBody] MilestoneStatus status, CancellationToken ct)
    {
        var m = await db.ProjectMilestones.Include(x => x.Project).ThenInclude(x => x.Organization).SingleOrDefaultAsync(x => x.MilestoneId == id && x.Project.Organization.ManagerUserId == users.GetUserId(User), ct);
        if (m is null) return NotFound(); m.Status = status; m.CompletedAt = status == MilestoneStatus.Completed ? DateTimeOffset.UtcNow : null; await db.SaveChangesAsync(ct); return Ok(new { m.MilestoneId, m.Status, m.CompletedAt });
    }

    [HttpPost("milestones/{id:int}/updates"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PublishUpdate(int id, UpdateRequest request, CancellationToken ct)
    {
        var m = await db.ProjectMilestones.Include(x => x.Project).ThenInclude(x => x.Organization).SingleOrDefaultAsync(x => x.MilestoneId == id && x.Project.Organization.ManagerUserId == users.GetUserId(User), ct);
        if (m is null) return NotFound(); var now = DateTimeOffset.UtcNow; var u = new MilestoneUpdate { MilestoneId = id, CreatedByUserId = users.GetUserId(User)!, Description = request.Description.Trim(), CreatedAt = now, UpdatedAt = now };
        db.MilestoneUpdates.Add(u); await db.SaveChangesAsync(ct); return Created($"/api/organization/updates/{u.UpdateId}", new { u.UpdateId, u.MilestoneId, u.Description, u.CreatedAt, u.UpdatedAt });
    }

    [HttpPost("updates/{id:int}/media"), ValidateAntiForgeryToken, RequestSizeLimit(10_000_000)]
    public async Task<IActionResult> UploadMedia(int id, IFormFile file, [FromForm] string caption, CancellationToken ct)
    {
        var update = await db.MilestoneUpdates.Include(x => x.Milestone).ThenInclude(x => x.Project).ThenInclude(x => x.Organization).SingleOrDefaultAsync(x => x.UpdateId == id && x.Milestone.Project.Organization.ManagerUserId == users.GetUserId(User), ct);
        if (update is null) return NotFound();
        if (file is null || file.Length == 0 || file.Length > 8_000_000 || !AllowedMedia(file.ContentType)) return BadRequest(new OperationMessage("Select a supported image or video no larger than 8 MB."));
        var mediaId = Guid.NewGuid().ToString("N"); var ext = Path.GetExtension(Path.GetFileName(file.FileName)); if (ext.Length > 10) ext = string.Empty;
        var root = Path.Combine(env.ContentRootPath, "App_Data", "PublicMedia"); Directory.CreateDirectory(root); var path = Path.Combine(root, mediaId + ext);
        await using (var stream = System.IO.File.Create(path)) await file.CopyToAsync(stream, ct);
        var item = new MilestoneMedia { UpdateId = id, FileUrl = $"/api/media/{mediaId}{ext}", MediaType = file.ContentType, Caption = caption?.Trim() ?? string.Empty, UploadedAt = DateTimeOffset.UtcNow };
        db.MilestoneMedia.Add(item); await db.SaveChangesAsync(ct); return Created(item.FileUrl, new { item.MediaId, item.UpdateId, item.FileUrl, item.MediaType, item.Caption, item.UploadedAt });
    }

    [HttpPost("projects/{projectId:int}/expenses"), ValidateAntiForgeryToken, RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> CreateExpense(int projectId, [FromForm] ExpenseRequest request, [FromForm] List<IFormFile> documents, CancellationToken ct)
    {
        var p = await OwnedProject(projectId, ct); if (p is null) return NotFound();
        if (p.ApprovalStatus != ProjectApprovalStatus.Approved) return Conflict(new OperationMessage("Expenses can be recorded only for approved projects."));
        if (documents.Count > 5 || documents.Any(x => x.Length > 5_000_000 || !AllowedDocument(x.ContentType))) return BadRequest(new OperationMessage("Attach up to five PDF or image receipts, each no larger than 5 MB."));
        var expense = new ProjectExpense { ProjectId = projectId, RecordedByUserId = users.GetUserId(User)!, Description = request.Description.Trim(), Amount = request.Amount, ExpenseDate = request.ExpenseDate, ApprovalStatus = ExpenseApprovalStatus.Pending, CreatedAt = DateTimeOffset.UtcNow };
        db.ProjectExpenses.Add(expense); await db.SaveChangesAsync(ct);
        foreach (var file in documents)
        {
            var name = Guid.NewGuid().ToString("N") + SafeExtension(file.FileName); var root = Path.Combine(env.ContentRootPath, "App_Data", "PrivateExpenseDocuments"); Directory.CreateDirectory(root);
            await using (var stream = System.IO.File.Create(Path.Combine(root, name))) await file.CopyToAsync(stream, ct);
            db.ExpenseDocuments.Add(new ExpenseDocument { ExpenseId = expense.ExpenseId, FileUrl = "PrivateExpenseDocuments/" + name, DocumentType = file.ContentType, UploadedAt = DateTimeOffset.UtcNow });
        }
        await db.SaveChangesAsync(ct); await AuditAsync("ExpenseSubmitted", "ProjectExpense", expense.ExpenseId.ToString(), "Expense submitted for Finance review.", ct); return Created($"/api/organization/expenses/{expense.ExpenseId}", new { expense.ExpenseId, expense.ApprovalStatus });
    }

    [HttpGet("expenses")]
    public async Task<IActionResult> Expenses(CancellationToken ct)
    {
        var records = await db.ProjectExpenses.AsNoTracking().Where(x => x.Project.Organization.ManagerUserId == users.GetUserId(User))
            .Select(x => new { x.ExpenseId, x.ProjectId, projectTitle = x.Project.Title, x.Description, x.Amount, x.ExpenseDate, x.ApprovalStatus, x.RejectionReason,
                documents = x.Documents.Select(d => new { d.DocumentId, d.DocumentType, d.UploadedAt, d.FileUrl }) })
            .OrderByDescending(x => x.ExpenseDate).ToListAsync(ct);
        return Ok(records.Select(x => new { x.ExpenseId, x.ProjectId, x.projectTitle, x.Description, x.Amount, x.ExpenseDate, x.ApprovalStatus, x.RejectionReason,
            documents = x.documents.Select(d => new { d.DocumentId, d.DocumentType, d.UploadedAt, fileName = Path.GetFileName(d.FileUrl) }) }));
    }

    private Task<Project?> OwnedProject(int id, CancellationToken ct) => db.Projects.Include(x => x.Organization).SingleOrDefaultAsync(x => x.ProjectId == id && x.Organization.ManagerUserId == users.GetUserId(User), ct);
    private Task AuditAsync(string action, string entity, string id, string details, CancellationToken ct) { db.AuditLogs.Add(new AuditLog { UserId = users.GetUserId(User)!, Action = action, EntityName = entity, EntityId = id, Details = details, Timestamp = DateTimeOffset.UtcNow }); return db.SaveChangesAsync(ct); }
    internal static bool AllowedMedia(string type) => type is "image/jpeg" or "image/png" or "image/webp" or "video/mp4" or "video/webm";
    internal static bool AllowedDocument(string type) => type is "application/pdf" or "image/jpeg" or "image/png" or "image/webp";
    internal static string SafeExtension(string file) { var ext = Path.GetExtension(Path.GetFileName(file)); return ext.Length <= 10 && ext.All(c => char.IsAsciiLetterOrDigit(c) || c == '.') ? ext : string.Empty; }
}

[ApiController, Route("api/admin"), Authorize(Roles = ApplicationRoles.Admin)]
public sealed class AdminController(ApplicationDbContext db, UserManager<ApplicationUser> users) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var donors = await users.GetUsersInRoleAsync(ApplicationRoles.Donor);
        return Ok(new
        {
            pendingOrganizations = await db.Organizations.CountAsync(x => x.VerificationStatus == OrganizationVerificationStatus.Pending, ct),
            pendingProjects = await db.Projects.CountAsync(x => x.ApprovalStatus == ProjectApprovalStatus.Pending, ct),
            totalProjects = await db.Projects.CountAsync(ct),
            ongoingProjects = await db.Projects.CountAsync(x => x.ProjectStatus == ProjectExecutionStatus.Ongoing, ct),
            completedProjects = await db.Projects.CountAsync(x => x.ProjectStatus == ProjectExecutionStatus.Completed, ct),
            organizationCount = await db.Organizations.CountAsync(ct),
            verifiedOrganizations = await db.Organizations.CountAsync(x => x.VerificationStatus == OrganizationVerificationStatus.Approved, ct),
            donorCount = donors.Count,
            confirmedDonations = await db.Donations.Where(x => x.Status == DonationStatus.Confirmed).SumAsync(x => (decimal?)x.Amount, ct) ?? 0m,
            confirmedDonationCount = await db.Donations.CountAsync(x => x.Status == DonationStatus.Confirmed, ct),
            pendingDonationCount = await db.Donations.CountAsync(x => x.Status == DonationStatus.Pending, ct),
            approvedExpenses = await db.ProjectExpenses.Where(x => x.ApprovalStatus == ExpenseApprovalStatus.Approved).SumAsync(x => (decimal?)x.Amount, ct) ?? 0m,
            pendingExpenseTotal = await db.ProjectExpenses.Where(x => x.ApprovalStatus == ExpenseApprovalStatus.Pending).SumAsync(x => (decimal?)x.Amount, ct) ?? 0m,
            rejectedExpenseTotal = await db.ProjectExpenses.Where(x => x.ApprovalStatus == ExpenseApprovalStatus.Rejected).SumAsync(x => (decimal?)x.Amount, ct) ?? 0m
        });
    }
    [HttpGet("organizations")]
    public async Task<IActionResult> Organizations(CancellationToken ct) => Ok(await db.Organizations.AsNoTracking().Select(x => new { x.OrganizationId, x.Name, x.Description, x.Email, x.PhoneNumber, x.Address, x.VerificationStatus, x.CreatedAt, managerEmail = x.Manager.Email }).OrderBy(x => x.CreatedAt).ToListAsync(ct));
    [HttpPost("organizations/{id:int}/review"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewOrganization(int id, [FromBody] OrganizationReviewRequest request, CancellationToken ct)
    {
        var o = await db.Organizations.FindAsync([id], ct); if (o is null) return NotFound();
        if (o.VerificationStatus != OrganizationVerificationStatus.Pending) return Conflict(new OperationMessage("This organization has already been reviewed."));
        o.VerificationStatus = request.Approved ? OrganizationVerificationStatus.Approved : OrganizationVerificationStatus.Rejected; await db.SaveChangesAsync(ct); await AuditAsync(request.Approved ? "OrganizationApproved" : "OrganizationRejected", "Organization", id.ToString(), request.Approved ? "Organization verification approved." : "Organization verification rejected.", ct); return Ok(new { o.OrganizationId, o.VerificationStatus });
    }
    [HttpPost("projects/{id:int}/review"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewProject(int id, [FromBody] ProjectReviewRequest request, CancellationToken ct)
    {
        var p = await db.Projects.FindAsync([id], ct); if (p is null) return NotFound(); if (p.ApprovalStatus != ProjectApprovalStatus.Pending) return Conflict(new OperationMessage("This project has already been reviewed."));
        if (request.Approved == false && string.IsNullOrWhiteSpace(request.Reason)) return BadRequest(new OperationMessage("A rejection reason is required."));
        p.ApprovalStatus = request.Approved ? ProjectApprovalStatus.Approved : ProjectApprovalStatus.Rejected; p.RejectionReason = request.Approved ? null : request.Reason!.Trim(); p.ReviewedByAdminId = users.GetUserId(User); p.ReviewedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct); await AuditAsync(request.Approved ? "ProjectApproved" : "ProjectRejected", "Project", id.ToString(), request.Approved ? "Project approved." : "Project rejected with a reason.", ct); return Ok(new { p.ProjectId, p.ApprovalStatus, p.RejectionReason });
    }
    [HttpGet("projects")]
    public async Task<IActionResult> Projects(CancellationToken ct) => Ok(await db.Projects.AsNoTracking().Include(x => x.Organization).Include(x => x.Category).Select(x => new { x.ProjectId, x.Title, x.Description, x.TargetAmount, x.StartDate, x.EndDate, x.ApprovalStatus, x.RejectionReason, x.CreatedAt, organization = x.Organization.Name, category = x.Category.Name }).OrderByDescending(x => x.CreatedAt).ToListAsync(ct));
    [HttpGet("categories")]
    [AllowAnonymous]
    public async Task<IActionResult> Categories(CancellationToken ct) => Ok(await db.ProjectCategories.AsNoTracking().OrderBy(x => x.Name).Select(x => new { x.CategoryId, x.Name, x.Description, x.IsActive, projectCount = x.Projects.Count }).ToListAsync(ct));
    [HttpPost("categories"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCategory(CategoryRequest request, CancellationToken ct)
    { if (await db.ProjectCategories.AnyAsync(x => x.Name == request.Name.Trim(), ct)) return Conflict(new OperationMessage("Category name already exists.")); var c = new ProjectCategory { Name = request.Name.Trim(), Description = request.Description.Trim(), IsActive = true }; db.ProjectCategories.Add(c); await db.SaveChangesAsync(ct); await AuditAsync("CategoryCreated", "ProjectCategory", c.CategoryId.ToString(), "Project category created.", ct); return Created($"/api/admin/categories/{c.CategoryId}", new { c.CategoryId, c.Name, c.Description, c.IsActive }); }
    [HttpPut("categories/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateCategory(int id, CategoryRequest request, CancellationToken ct)
    { var c = await db.ProjectCategories.FindAsync([id], ct); if (c is null) return NotFound(); if (await db.ProjectCategories.AnyAsync(x => x.CategoryId != id && x.Name == request.Name.Trim(), ct)) return Conflict(); c.Name = request.Name.Trim(); c.Description = request.Description.Trim(); await db.SaveChangesAsync(ct); await AuditAsync("CategoryEdited", "ProjectCategory", id.ToString(), "Project category edited.", ct); return Ok(new { c.CategoryId, c.Name, c.Description, c.IsActive }); }
    [HttpDelete("categories/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateCategory(int id, CancellationToken ct)
    { var c = await db.ProjectCategories.FindAsync([id], ct); if (c is null) return NotFound(); var count = await db.Projects.CountAsync(x => x.CategoryId == id, ct); if (count > 0) return Conflict(new { message = "This category is assigned to projects and cannot be permanently deleted.", projectCount = count }); db.ProjectCategories.Remove(c); await db.SaveChangesAsync(ct); await AuditAsync("CategoryDeleted", "ProjectCategory", id.ToString(), "Unused project category permanently deleted.", ct); return NoContent(); }
    [HttpPut("categories/{id:int}/active"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SetCategoryActive(int id, [FromBody] CategoryActiveRequest request, CancellationToken ct)
    { var c = await db.ProjectCategories.FindAsync([id], ct); if (c is null) return NotFound(); if (c.IsActive == request.IsActive) return Ok(new { c.CategoryId, c.IsActive }); c.IsActive = request.IsActive; await db.SaveChangesAsync(ct); await AuditAsync(request.IsActive ? "CategoryReactivated" : "CategoryDeactivated", "ProjectCategory", id.ToString(), request.IsActive ? "Project category reactivated." : "Project category deactivated.", ct); return Ok(new { c.CategoryId, c.IsActive }); }
    [HttpGet("audit-logs")]
    public async Task<IActionResult> Logs([FromQuery] int take = 100, CancellationToken ct = default) => Ok(await db.AuditLogs.AsNoTracking().Include(x => x.User).OrderByDescending(x => x.Timestamp).Take(Math.Clamp(take, 1, 500)).Select(x => new { x.AuditLogId, x.Action, x.EntityName, x.EntityId, x.Timestamp, x.Details, user = x.User.Email }).ToListAsync(ct));
    private Task AuditAsync(string action, string entity, string id, string details, CancellationToken ct) { db.AuditLogs.Add(new AuditLog { UserId = users.GetUserId(User)!, Action = action, EntityName = entity, EntityId = id, Details = details, Timestamp = DateTimeOffset.UtcNow }); return db.SaveChangesAsync(ct); }
}
public sealed record ProjectReviewRequest(bool Approved, [StringLength(2000)] string? Reason);
public sealed record OrganizationReviewRequest(bool Approved);
public sealed record CategoryActiveRequest(bool IsActive);

[ApiController, Route("api/finance")]
public sealed class FinanceController(ApplicationDbContext db, UserManager<ApplicationUser> users, IWebHostEnvironment env) : ControllerBase
{
    [HttpGet("dashboard"), Authorize(Roles = ApplicationRoles.FinanceManager)]
    public async Task<IActionResult> Dashboard(CancellationToken ct) => Ok(new {
        pendingExpenses = await db.ProjectExpenses.CountAsync(x => x.ApprovalStatus == ExpenseApprovalStatus.Pending, ct),
        approvedExpenseCount = await db.ProjectExpenses.CountAsync(x => x.ApprovalStatus == ExpenseApprovalStatus.Approved, ct),
        approvedExpenses = await db.ProjectExpenses.Where(x => x.ApprovalStatus == ExpenseApprovalStatus.Approved).SumAsync(x => (decimal?)x.Amount, ct) ?? 0m,
        rejectedExpenseCount = await db.ProjectExpenses.CountAsync(x => x.ApprovalStatus == ExpenseApprovalStatus.Rejected, ct),
        rejectedExpenses = await db.ProjectExpenses.CountAsync(x => x.ApprovalStatus == ExpenseApprovalStatus.Rejected, ct),
        rejectedExpenseTotal = await db.ProjectExpenses.Where(x => x.ApprovalStatus == ExpenseApprovalStatus.Rejected).SumAsync(x => (decimal?)x.Amount, ct) ?? 0m });
    [HttpGet("expenses"), Authorize(Roles = ApplicationRoles.FinanceManager)]
    public async Task<IActionResult> Expenses([FromQuery] string? status, CancellationToken ct)
    {
        var query = db.ProjectExpenses.AsNoTracking().Include(x => x.Project).ThenInclude(x => x.Organization).Include(x => x.Documents).Include(x => x.ApprovedByUser).AsQueryable();
        if (Enum.TryParse<ExpenseApprovalStatus>(status, true, out var parsed)) query = query.Where(x => x.ApprovalStatus == parsed);
        var records = await query.OrderByDescending(x => x.CreatedAt).Select(x => new { x.ExpenseId, x.ProjectId, project = x.Project.Title, organization = x.Project.Organization.Name, x.Description, x.Amount, x.ExpenseDate, x.ApprovalStatus, x.RejectionReason, x.ApprovedAt, reviewedBy = x.ApprovedByUser == null ? null : x.ApprovedByUser.Email,
            documents = x.Documents.Select(d => new { d.DocumentId, d.DocumentType, d.UploadedAt, d.FileUrl }) }).ToListAsync(ct);
        return Ok(records.Select(x => new { x.ExpenseId, x.ProjectId, x.project, x.organization, x.Description, x.Amount, x.ExpenseDate, x.ApprovalStatus, x.RejectionReason, x.ApprovedAt, x.reviewedBy,
            documents = x.documents.Select(d => new { d.DocumentId, d.DocumentType, d.UploadedAt, fileName = Path.GetFileName(d.FileUrl) }) }));
    }
    [HttpGet("documents/{id:int}"), Authorize(Roles = ApplicationRoles.FinanceManager + "," + ApplicationRoles.OrganizationManager)]
    public async Task<IActionResult> Document(int id, CancellationToken ct)
    {
        var doc = await db.ExpenseDocuments.Include(x => x.Expense).ThenInclude(x => x.Project).ThenInclude(x => x.Organization).SingleOrDefaultAsync(x => x.DocumentId == id, ct); if (doc is null) return NotFound();
        if (User.IsInRole(ApplicationRoles.OrganizationManager) && doc.Expense.Project.Organization.ManagerUserId != User.FindFirstValue(ClaimTypes.NameIdentifier)) return Forbid();
        var full = Path.GetFullPath(Path.Combine(env.ContentRootPath, "App_Data", doc.FileUrl.Replace('/', Path.DirectorySeparatorChar)));
        var root = Path.GetFullPath(Path.Combine(env.ContentRootPath, "App_Data", "PrivateExpenseDocuments") + Path.DirectorySeparatorChar);
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return NotFound();
        return PhysicalFile(full, doc.DocumentType, enableRangeProcessing: false);
    }
    [HttpPost("expenses/{id:int}/review"), Authorize(Roles = ApplicationRoles.FinanceManager), ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(int id, [FromBody] ExpenseReviewRequest request, CancellationToken ct)
    {
        var expense = await db.ProjectExpenses.FindAsync([id], ct); if (expense is null) return NotFound(); if (expense.ApprovalStatus != ExpenseApprovalStatus.Pending) return Conflict(new OperationMessage("This expense has already been reviewed."));
        if (!request.Approved && string.IsNullOrWhiteSpace(request.Reason)) return BadRequest(new OperationMessage("A reason is required when rejecting an expense."));
        expense.ApprovalStatus = request.Approved ? ExpenseApprovalStatus.Approved : ExpenseApprovalStatus.Rejected; expense.RejectionReason = request.Approved ? null : request.Reason!.Trim(); expense.ApprovedByUserId = users.GetUserId(User); expense.ApprovedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(new AuditLog { UserId = users.GetUserId(User)!, Action = request.Approved ? "ExpenseApproved" : "ExpenseRejected", EntityName = "ProjectExpense", EntityId = id.ToString(), Timestamp = DateTimeOffset.UtcNow, Details = request.Approved ? "Expense approved." : "Expense rejected with a reason." }); await db.SaveChangesAsync(ct); return Ok(new { expense.ExpenseId, expense.ApprovalStatus, expense.RejectionReason });
    }
}
public sealed record ExpenseReviewRequest(bool Approved, [StringLength(2000)] string? Reason);

[ApiController, Route("api/media")]
public sealed class PublicMediaController(ApplicationDbContext db, IWebHostEnvironment env) : ControllerBase
{
    [HttpGet("{file}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(string file, CancellationToken ct)
    {
        var media = await db.MilestoneMedia.AsNoTracking().SingleOrDefaultAsync(x => x.FileUrl.EndsWith("/" + file), ct); if (media is null || !OrganizationController.AllowedMedia(media.MediaType)) return NotFound();
        var full = Path.GetFullPath(Path.Combine(env.ContentRootPath, "App_Data", "PublicMedia", file)); var root = Path.GetFullPath(Path.Combine(env.ContentRootPath, "App_Data", "PublicMedia") + Path.DirectorySeparatorChar);
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return NotFound(); return PhysicalFile(full, media.MediaType);
    }
}
