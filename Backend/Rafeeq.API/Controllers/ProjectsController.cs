using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rafeeq.API.Contracts;
using Rafeeq.API.Data;
using Rafeeq.API.Models;

namespace Rafeeq.API.Controllers;

[ApiController]
[Route("api/projects")]
public sealed class ProjectsController(ApplicationDbContext db, UserManager<ApplicationUser> users) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<ProjectCardDto>>> Browse([FromQuery] int? categoryId, [FromQuery] string? search, CancellationToken token)
    {
        IQueryable<Project> query = db.Projects.AsNoTracking()
            .Where(x => x.ApprovalStatus == ProjectApprovalStatus.Approved);
        query = query.Include(x => x.Category).Include(x => x.Organization);
        if (categoryId is not null) query = query.Where(x => x.CategoryId == categoryId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.Title.Contains(term) || x.Description.Contains(term) || x.Organization.Name.Contains(term));
        }
        var projects = await query.OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(token);
        return Ok(await BuildCardsForDashboardAsync(db, projects, token));
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<ProjectDetailsDto>> Details(int id, CancellationToken token)
    {
        var project = await db.Projects.AsNoTracking()
            .Include(x => x.Category).Include(x => x.Organization)
            .SingleOrDefaultAsync(x => x.ProjectId == id && x.ApprovalStatus == ProjectApprovalStatus.Approved, token);
        if (project is null) return NotFound(new MessageResponse("Project was not found."));
        var cards = await BuildCardsForDashboardAsync(db, [project], token);
        var expenses = await db.ProjectExpenses.AsNoTracking()
            .Where(x => x.ProjectId == id && x.ApprovalStatus == ExpenseApprovalStatus.Approved)
            .OrderByDescending(x => x.ExpenseDate)
            .Select(x => new ExpenseSummaryDto(x.ExpenseId, x.Description, x.Amount, x.ExpenseDate))
            .ToListAsync(token);
        var milestones = await db.ProjectMilestones.AsNoTracking().AsSplitQuery().Where(x => x.ProjectId == id)
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.MilestoneId)
            .Select(x => new MilestoneDto(x.MilestoneId, x.Title, x.Description, x.StartDate, x.DueDate, x.CompletedAt, x.DisplayOrder, x.Status,
                x.Updates.OrderByDescending(u => u.CreatedAt).Select(u => new MilestoneUpdateDto(u.UpdateId, u.Description, u.CreatedAt,
                    u.Media.OrderBy(m => m.MediaId).Select(m => new MilestoneMediaDto(m.MediaId, m.FileUrl, m.MediaType, m.Caption, m.UploadedAt)).ToList())).ToList()))
            .ToListAsync(token);
        var userId = User.Identity?.IsAuthenticated == true ? users.GetUserId(User) : null;
        var isFollowed = userId is not null && await db.ProjectFollows.AnyAsync(x => x.ProjectId == id && x.DonorId == userId, token);
        return Ok(new ProjectDetailsDto(cards[0], expenses, milestones, isFollowed));
    }

    [HttpGet("{id:int}/transparency")]
    [AllowAnonymous]
    public async Task<IActionResult> Transparency(int id, CancellationToken token)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(x => x.ProjectId == id && x.ApprovalStatus == ProjectApprovalStatus.Approved, token);
        if (project is null) return NotFound(new MessageResponse("Project was not found."));
        var confirmed = await db.Donations.AsNoTracking().Where(x => x.ProjectId == id && x.Status == DonationStatus.Confirmed)
            .SumAsync(x => (decimal?)x.Amount, token) ?? 0m;
        var approvedExpenses = await db.ProjectExpenses.AsNoTracking().Where(x => x.ProjectId == id && x.ApprovalStatus == ExpenseApprovalStatus.Approved)
            .SumAsync(x => (decimal?)x.Amount, token) ?? 0m;
        var expenseInfo = await db.ProjectExpenses.AsNoTracking().Where(x => x.ProjectId == id && x.ApprovalStatus == ExpenseApprovalStatus.Approved)
            .OrderByDescending(x => x.ExpenseDate).Select(x => new ExpenseSummaryDto(x.ExpenseId, x.Description, x.Amount, x.ExpenseDate)).ToListAsync(token);
        return Ok(new { ProjectId = id, ConfirmedDonations = confirmed, ApprovedExpenses = approvedExpenses,
            RemainingBalance = confirmed - approvedExpenses, Currency = "EGP", Expenses = expenseInfo });
    }

    [Authorize(Roles = ApplicationRoles.Donor)]
    [HttpPost("{id:int}/follow")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Follow(int id, CancellationToken token)
    {
        if (!await db.Projects.AnyAsync(x => x.ProjectId == id && x.ApprovalStatus == ProjectApprovalStatus.Approved, token))
            return NotFound(new MessageResponse("Project was not found."));
        var donorId = users.GetUserId(User)!;
        if (!await db.ProjectFollows.AnyAsync(x => x.ProjectId == id && x.DonorId == donorId, token))
        {
            db.ProjectFollows.Add(new ProjectFollow { DonorId = donorId, ProjectId = id });
            await db.SaveChangesAsync(token);
        }
        return Ok(new MessageResponse("You are following this project."));
    }

    [Authorize(Roles = ApplicationRoles.Donor)]
    [HttpDelete("{id:int}/follow")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unfollow(int id, CancellationToken token)
    {
        var donorId = users.GetUserId(User)!;
        var follow = await db.ProjectFollows.SingleOrDefaultAsync(x => x.ProjectId == id && x.DonorId == donorId, token);
        if (follow is null) return NotFound(new MessageResponse("Project is not in your followed list."));
        db.ProjectFollows.Remove(follow);
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    public static async Task<IReadOnlyList<ProjectCardDto>> BuildCardsForDashboardAsync(ApplicationDbContext db, IReadOnlyList<Project> projects, CancellationToken token)
    {
        var ids = projects.Select(x => x.ProjectId).ToArray();
        var donations = await db.Donations.AsNoTracking().Where(x => ids.Contains(x.ProjectId) && x.Status == DonationStatus.Confirmed)
            .GroupBy(x => x.ProjectId).Select(g => new { ProjectId = g.Key, Amount = g.Sum(x => x.Amount), Count = g.Select(x => x.DonorId).Distinct().Count() })
            .ToDictionaryAsync(x => x.ProjectId, token);
        var expenses = await db.ProjectExpenses.AsNoTracking().Where(x => ids.Contains(x.ProjectId) && x.ApprovalStatus == ExpenseApprovalStatus.Approved)
            .GroupBy(x => x.ProjectId).Select(g => new { ProjectId = g.Key, Amount = g.Sum(x => x.Amount) }).ToDictionaryAsync(x => x.ProjectId, token);
        return projects.Select(p =>
        {
            donations.TryGetValue(p.ProjectId, out var donation);
            expenses.TryGetValue(p.ProjectId, out var expense);
            var donationsTotal = donation?.Amount ?? 0m;
            var expensesTotal = expense?.Amount ?? 0m;
            return new ProjectCardDto(p.ProjectId, p.Title, p.Description, p.TargetAmount, p.CoverImageUrl, p.StartDate, p.EndDate,
                p.ProjectStatus, p.CategoryId, p.Category.Name, p.OrganizationId, p.Organization.Name, donationsTotal, expensesTotal,
                donationsTotal - expensesTotal, donation?.Count ?? 0);
        }).ToArray();
    }
}

[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> List(CancellationToken token) =>
        Ok(await db.ProjectCategories.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name)
            .Select(x => new CategoryDto(x.CategoryId, x.Name, x.Description)).ToListAsync(token));
}
