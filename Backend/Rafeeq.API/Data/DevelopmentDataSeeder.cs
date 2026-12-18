using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Rafeeq.API.Models;

namespace Rafeeq.API.Data;

public sealed record ProvisionedAccount(string Email, string Role, string Password);
public sealed record SeedResult(IReadOnlyList<ProvisionedAccount> NewAccounts, int NewRecordCount);

public sealed class DevelopmentDataSeeder(
    ApplicationDbContext db,
    RoleManager<IdentityRole> roleManager,
    UserManager<ApplicationUser> userManager,
    IWebHostEnvironment environment,
    IConfiguration configuration)
{
    private static readonly (string Email, string Name, string Role, string LegacyEmail)[] TestAccounts =
    [
        ("admin@rafeeq.test", "Rafeeq Administrator", ApplicationRoles.Admin, "admin@test.com"),
        ("donor@rafeeq.test", "Rafeeq Test Donor", ApplicationRoles.Donor, "donor@test.com"),
        ("organization@rafeeq.test", "Rafeeq Organization Manager", ApplicationRoles.OrganizationManager, "org@test.com"),
        ("finance@rafeeq.test", "Rafeeq Finance Manager", ApplicationRoles.FinanceManager, "finance@test.com")
    ];

    public async Task<SeedResult> SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!environment.IsDevelopment())
            throw new InvalidOperationException("Development seed data is only available in the Development environment.");
        if (configuration.GetValue<bool>("DevelopmentSeed:Enabled") is false)
            throw new InvalidOperationException("Development seed data is disabled by configuration.");

        foreach (var role in ApplicationRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(role));
                EnsureSuccess(result, $"creating role {role}");
            }
        }

        var newlyProvisioned = new List<ProvisionedAccount>();
        var accounts = new Dictionary<string, ApplicationUser>(StringComparer.OrdinalIgnoreCase);
        foreach (var (email, name, role, legacyEmail) in TestAccounts)
        {
            var user = await userManager.FindByEmailAsync(email);
            var legacyUser = await userManager.FindByEmailAsync(legacyEmail);
            if (user is not null && legacyUser is not null && user.Id != legacyUser.Id)
                throw new InvalidOperationException($"Both {email} and legacy account {legacyEmail} exist. No account was merged or removed; resolve this duplicate explicitly before Development seeding.");
            user ??= legacyUser;
            if (user is null)
            {
                var password = CreateStrongPassword();
                user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    FullName = name,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                EnsureSuccess(await userManager.CreateAsync(user, password), $"creating test account {email}");
                newlyProvisioned.Add(new ProvisionedAccount(email, role, password));
            }
            else if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                EnsureSuccess(await userManager.SetUserNameAsync(user, email), $"renaming Development test account {legacyEmail}");
                EnsureSuccess(await userManager.SetEmailAsync(user, email), $"updating Development test account email {legacyEmail}");
            }
            await EnsureSingleRoleAsync(user, role);
            accounts[email] = user;
        }

        const string sampleContributorEmail = "sample.contributor@rafeeq.test";
        var sampleContributor = await userManager.FindByEmailAsync(sampleContributorEmail);
        if (sampleContributor is null)
        {
            sampleContributor = new ApplicationUser { UserName = sampleContributorEmail, Email = sampleContributorEmail,
                EmailConfirmed = false, FullName = "Sample Group Contributor", CreatedAt = DateTimeOffset.UtcNow,
                LockoutEnabled = true, LockoutEnd = DateTimeOffset.MaxValue };
            EnsureSuccess(await userManager.CreateAsync(sampleContributor, CreateStrongPassword()), "creating locked sample contributor");
            EnsureSuccess(await userManager.AddToRoleAsync(sampleContributor, ApplicationRoles.Donor), "assigning sample contributor role");
        }
        else if (sampleContributor.LockoutEnd != DateTimeOffset.MaxValue || !sampleContributor.LockoutEnabled)
            throw new InvalidOperationException($"Reserved sample contributor account {sampleContributorEmail} exists but is not locked; no existing account settings were changed.");
        await EnsureSingleRoleAsync(sampleContributor, ApplicationRoles.Donor);

        // An extra locked, non-loginable manager owns the pending organization fixture.
        // It is sample data, not one of the four interactive test accounts.
        const string pendingManagerEmail = "sample.pending-org@rafeeq.test";
        var pendingManager = await userManager.FindByEmailAsync(pendingManagerEmail);
        if (pendingManager is null)
        {
            pendingManager = new ApplicationUser
            {
                UserName = pendingManagerEmail,
                Email = pendingManagerEmail,
                EmailConfirmed = false,
                FullName = "Sample Pending Organization Manager",
                CreatedAt = DateTimeOffset.UtcNow,
                LockoutEnabled = true,
                LockoutEnd = DateTimeOffset.MaxValue
            };
            EnsureSuccess(await userManager.CreateAsync(pendingManager, CreateStrongPassword()), "creating sample organization manager");
            EnsureSuccess(await userManager.AddToRoleAsync(pendingManager, ApplicationRoles.OrganizationManager), "assigning sample organization role");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var newRecords = await SeedRecordsAsync(accounts, pendingManager, sampleContributor, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new SeedResult(newlyProvisioned, newRecords);
    }

    private async Task<int> SeedRecordsAsync(
        IReadOnlyDictionary<string, ApplicationUser> users,
        ApplicationUser pendingManager,
        ApplicationUser sampleContributor,
        CancellationToken cancellationToken)
    {
        var count = 0;
        var donor = users["donor@rafeeq.test"];
        var orgManager = users["organization@rafeeq.test"];
        var finance = users["finance@rafeeq.test"];
        var admin = users["admin@rafeeq.test"];

        var health = await db.ProjectCategories.SingleOrDefaultAsync(x => x.Name == "Community Health", cancellationToken);
        if (health is null)
        {
            health = new ProjectCategory { Name = "Community Health", Description = "Accessible local health and wellness services.", IsActive = true };
            db.ProjectCategories.Add(health);
            count++;
        }
        var education = await db.ProjectCategories.SingleOrDefaultAsync(x => x.Name == "Education", cancellationToken);
        if (education is null)
        {
            education = new ProjectCategory { Name = "Education", Description = "Learning spaces, supplies, and opportunity.", IsActive = true };
            db.ProjectCategories.Add(education);
            count++;
        }
        var heritage = await db.ProjectCategories.SingleOrDefaultAsync(x => x.Name == "Community Support", cancellationToken);
        if (heritage is null)
        {
            heritage = new ProjectCategory { Name = "Community Support", Description = "Practical support for neighbors and families.", IsActive = false };
            db.ProjectCategories.Add(heritage);
            count++;
        }
        var food = await db.ProjectCategories.SingleOrDefaultAsync(x => x.Name == "Food Support", cancellationToken);
        if (food is null)
        {
            food = new ProjectCategory { Name = "Food Support", Description = "Community meals and essential food assistance.", IsActive = true };
            db.ProjectCategories.Add(food);
            count++;
        }
        var water = await db.ProjectCategories.SingleOrDefaultAsync(x => x.Name == "Clean Water", cancellationToken);
        if (water is null) { water = new ProjectCategory { Name = "Clean Water", Description = "Reliable water access and practical sanitation improvements.", IsActive = true }; db.ProjectCategories.Add(water); count++; }
        var shelter = await db.ProjectCategories.SingleOrDefaultAsync(x => x.Name == "Housing and Shelter", cancellationToken);
        if (shelter is null) { shelter = new ProjectCategory { Name = "Housing and Shelter", Description = "Safer homes and essential shelter repairs for families.", IsActive = true }; db.ProjectCategories.Add(shelter); count++; }
        var emergency = await db.ProjectCategories.SingleOrDefaultAsync(x => x.Name == "Emergency Relief", cancellationToken);
        if (emergency is null) { emergency = new ProjectCategory { Name = "Emergency Relief", Description = "Time-sensitive support for households facing urgent hardship.", IsActive = true }; db.ProjectCategories.Add(emergency); count++; }
        await db.SaveChangesAsync(cancellationToken);

        var organization = await db.Organizations.SingleOrDefaultAsync(x => x.ManagerUserId == orgManager.Id, cancellationToken);
        if (organization is null)
        {
            organization = new Organization
            {
                ManagerUserId = orgManager.Id,
                Name = "Nile Community Care",
                Description = "A local nonprofit supporting accessible health and education programs.",
                Email = "contact@nile-community-care.test",
                PhoneNumber = "+201000000001",
                Address = "Garden City, Cairo, Egypt",
                LogoUrl = "/assets/clinic-photo.jpg",
                VerificationStatus = OrganizationVerificationStatus.Approved,
                CreatedAt = DateTimeOffset.UtcNow.AddMonths(-8)
            };
            db.Organizations.Add(organization);
            count++;
            await db.SaveChangesAsync(cancellationToken);
        }

        var pendingOrganization = await db.Organizations.SingleOrDefaultAsync(x => x.ManagerUserId == pendingManager.Id, cancellationToken);
        if (pendingOrganization is null)
        {
            pendingOrganization = new Organization
            {
                ManagerUserId = pendingManager.Id,
                Name = "Sample Pending Community Foundation",
                Description = "Development fixture awaiting Admin verification.",
                Email = "pending-foundation@rafeeq.test",
                PhoneNumber = "+201000000002",
                Address = "Nasr City, Cairo, Egypt",
                VerificationStatus = OrganizationVerificationStatus.Pending,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-3)
            };
            db.Organizations.Add(pendingOrganization);
            count++;
            await db.SaveChangesAsync(cancellationToken);
        }

        var projects = await db.Projects.Where(x => x.OrganizationId == organization.OrganizationId).ToListAsync(cancellationToken);
        var healthProject = projects.SingleOrDefault(x => x.Title == "Mobile Health Visits for Families");
        if (healthProject is null)
        {
            healthProject = new Project
            {
                OrganizationId = organization.OrganizationId, CategoryId = health.CategoryId,
                Title = "Mobile Health Visits for Families",
                Description = "Monthly neighborhood clinics offering basic screenings, health education, and referrals.",
                TargetAmount = 240000m, CoverImageUrl = "/assets/clinic-photo.jpg",
                StartDate = DateTimeOffset.UtcNow.AddMonths(-2), EndDate = DateTimeOffset.UtcNow.AddMonths(4),
                ApprovalStatus = ProjectApprovalStatus.Approved, ProjectStatus = ProjectExecutionStatus.Ongoing,
                CreatedAt = DateTimeOffset.UtcNow.AddMonths(-3), ReviewedAt = DateTimeOffset.UtcNow.AddMonths(-3),
                ReviewedByAdminId = admin.Id
            };
            db.Projects.Add(healthProject);
            count++;
        }
        var educationProject = projects.SingleOrDefault(x => x.Title == "A Safer Classroom for Every Child");
        if (educationProject is null)
        {
            educationProject = new Project
            {
                OrganizationId = organization.OrganizationId, CategoryId = education.CategoryId,
                Title = "A Safer Classroom for Every Child",
                Description = "Repairs and learning materials for a welcoming community classroom.",
                TargetAmount = 180000m, CoverImageUrl = "/assets/classroom-photo.jpg",
                StartDate = DateTimeOffset.UtcNow.AddMonths(-10), EndDate = DateTimeOffset.UtcNow.AddMonths(-1),
                ApprovalStatus = ProjectApprovalStatus.Approved, ProjectStatus = ProjectExecutionStatus.Completed,
                CreatedAt = DateTimeOffset.UtcNow.AddMonths(-12), ReviewedAt = DateTimeOffset.UtcNow.AddMonths(-12),
                ReviewedByAdminId = admin.Id
            };
            db.Projects.Add(educationProject);
            count++;
        }
        var pendingProject = projects.SingleOrDefault(x => x.Title == "After-School Reading Circle");
        if (pendingProject is null)
        {
            pendingProject = new Project
            {
                OrganizationId = organization.OrganizationId, CategoryId = education.CategoryId,
                Title = "After-School Reading Circle",
                Description = "A proposed weekly reading circle for children in the neighborhood.",
                TargetAmount = 95000m, CoverImageUrl = "/assets/classroom-photo.jpg",
                StartDate = DateTimeOffset.UtcNow.AddDays(20), EndDate = DateTimeOffset.UtcNow.AddMonths(8),
                ApprovalStatus = ProjectApprovalStatus.Pending, ProjectStatus = ProjectExecutionStatus.Ongoing,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-1)
            };
            db.Projects.Add(pendingProject);
            count++;
        }
        var rejectedProject = projects.SingleOrDefault(x => x.Title == "Community Garden Tools");
        if (rejectedProject is null)
        {
            rejectedProject = new Project
            {
                OrganizationId = organization.OrganizationId, CategoryId = heritage.CategoryId,
                Title = "Community Garden Tools",
                Description = "A sample rejected project retained for review-history testing.",
                TargetAmount = 30000m, CoverImageUrl = "/assets/community-garden-photo.jpg",
                StartDate = DateTimeOffset.UtcNow.AddDays(30), EndDate = DateTimeOffset.UtcNow.AddMonths(5),
                ApprovalStatus = ProjectApprovalStatus.Rejected, ProjectStatus = ProjectExecutionStatus.Ongoing,
                CreatedAt = DateTimeOffset.UtcNow.AddMonths(-1), ReviewedAt = DateTimeOffset.UtcNow.AddDays(-20),
                RejectionReason = "Please provide a clearer delivery timeline and itemized budget.",
                ReviewedByAdminId = admin.Id
            };
            db.Projects.Add(rejectedProject);
            count++;
        }
        var mealProject = projects.SingleOrDefault(x => x.Title == "Community Meals for Families");
        if (mealProject is null)
        {
            mealProject = new Project
            {
                OrganizationId = organization.OrganizationId, CategoryId = food.CategoryId,
                Title = "Community Meals for Families",
                Description = "Neighbors and volunteers prepare nutritious shared meals and distribute food support to families in the district.",
                TargetAmount = 60000m, CoverImageUrl = "/assets/community-meal-photo.jpg",
                StartDate = DateTimeOffset.UtcNow.AddMonths(-1), EndDate = DateTimeOffset.UtcNow.AddMonths(5),
                ApprovalStatus = ProjectApprovalStatus.Approved, ProjectStatus = ProjectExecutionStatus.Ongoing,
                CreatedAt = DateTimeOffset.UtcNow.AddMonths(-2), ReviewedAt = DateTimeOffset.UtcNow.AddMonths(-2),
                ReviewedByAdminId = admin.Id
            };
            db.Projects.Add(mealProject);
            count++;
        }
        var waterProject = projects.SingleOrDefault(x => x.Title == "Safe Water Point for Al-Salam District");
        if (waterProject is null)
        {
            waterProject = new Project { OrganizationId = organization.OrganizationId, CategoryId = water.CategoryId, Title = "Safe Water Point for Al-Salam District",
                Description = "Repair a shared neighborhood water point and provide safe storage guidance with local volunteers. Development sample project for demonstration purposes.", TargetAmount = 73500m,
                CoverImageUrl = "/assets/water-access-photo.jpg", StartDate = DateTimeOffset.UtcNow.AddMonths(-1), EndDate = DateTimeOffset.UtcNow.AddMonths(6),
                ApprovalStatus = ProjectApprovalStatus.Approved, ProjectStatus = ProjectExecutionStatus.Ongoing, CreatedAt = DateTimeOffset.UtcNow.AddMonths(-2),
                ReviewedAt = DateTimeOffset.UtcNow.AddMonths(-2), ReviewedByAdminId = admin.Id };
            db.Projects.Add(waterProject); count++;
        }
        var shelterProject = projects.SingleOrDefault(x => x.Title == "Safer Homes: Essential Winter Repairs");
        if (shelterProject is null)
        {
            shelterProject = new Project { OrganizationId = organization.OrganizationId, CategoryId = shelter.CategoryId, Title = "Safer Homes: Essential Winter Repairs",
                Description = "A proposed round of practical roof and window repairs to help households prepare for colder months. Development sample project for demonstration purposes.", TargetAmount = 218000m,
                CoverImageUrl = "/assets/community-garden-photo.jpg", StartDate = DateTimeOffset.UtcNow.AddDays(15), EndDate = DateTimeOffset.UtcNow.AddMonths(7),
                ApprovalStatus = ProjectApprovalStatus.Pending, ProjectStatus = ProjectExecutionStatus.Ongoing, CreatedAt = DateTimeOffset.UtcNow.AddDays(-2) };
            db.Projects.Add(shelterProject); count++;
        }
        var reliefProject = projects.SingleOrDefault(x => x.Title == "Emergency Food Kits for Local Families");
        if (reliefProject is null)
        {
            reliefProject = new Project { OrganizationId = organization.OrganizationId, CategoryId = emergency.CategoryId, Title = "Emergency Food Kits for Local Families",
                Description = "Prepare balanced food parcels with neighborhood volunteers and distribute them through the community center. Development sample project for demonstration purposes.", TargetAmount = 126400m,
                CoverImageUrl = "/assets/community-meal-photo.jpg", StartDate = DateTimeOffset.UtcNow.AddDays(-20), EndDate = DateTimeOffset.UtcNow.AddMonths(3),
                ApprovalStatus = ProjectApprovalStatus.Approved, ProjectStatus = ProjectExecutionStatus.Ongoing, CreatedAt = DateTimeOffset.UtcNow.AddMonths(-1),
                ReviewedAt = DateTimeOffset.UtcNow.AddMonths(-1), ReviewedByAdminId = admin.Id };
            db.Projects.Add(reliefProject); count++;
        }
        // Upgrade only unchanged illustration seed URLs. This keeps developer edits intact.
        ReplaceSeedImage(healthProject, "/assets/project-health.svg", "/assets/clinic-photo.jpg");
        ReplaceSeedImage(educationProject, "/assets/project-classroom.svg", "/assets/classroom-photo.jpg");
        ReplaceSeedImage(pendingProject, "/assets/project-reading.svg", "/assets/classroom-photo.jpg");
        ReplaceSeedImage(rejectedProject, "/assets/project-garden.svg", "/assets/community-garden-photo.jpg");
        ReplaceSeedImage(mealProject, "/assets/project-garden.svg", "/assets/community-meal-photo.jpg");
        if (organization.LogoUrl == "/assets/organization-nile.svg") organization.LogoUrl = "/assets/clinic-photo.jpg";
        await db.SaveChangesAsync(cancellationToken);

        var projectIds = new[] { healthProject.ProjectId, educationProject.ProjectId, pendingProject.ProjectId, mealProject.ProjectId, waterProject.ProjectId, shelterProject.ProjectId, reliefProject.ProjectId };
        var groups = await db.GroupDonations.Where(x => projectIds.Contains(x.ProjectId)).ToListAsync(cancellationToken);
        var healthGroup = groups.SingleOrDefault(x => x.Title == "Warm Meals and Wellness Together" && x.ProjectId == healthProject.ProjectId);
        if (healthGroup is null)
        {
            healthGroup = new GroupDonation
            {
                ProjectId = healthProject.ProjectId, CreatedByUserId = donor.Id,
                Title = "Warm Meals and Wellness Together",
                Description = "Friends and neighbors supporting the next mobile clinic visit.",
                TargetAmount = 40000m, StartDate = DateTimeOffset.UtcNow.AddDays(-12),
                EndDate = DateTimeOffset.UtcNow.AddDays(18), Status = GroupDonationStatus.Active,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-12)
            };
            db.GroupDonations.Add(healthGroup);
            count++;
        }
        var expiredGroup = groups.SingleOrDefault(x => x.Title == "Classroom Reading Corner" && x.ProjectId == educationProject.ProjectId);
        if (expiredGroup is null)
        {
            expiredGroup = new GroupDonation
            {
                ProjectId = educationProject.ProjectId, CreatedByUserId = donor.Id,
                Title = "Classroom Reading Corner",
                Description = "A completed group effort for a small classroom reading corner.",
                TargetAmount = 25000m, StartDate = DateTimeOffset.UtcNow.AddMonths(-5),
                EndDate = DateTimeOffset.UtcNow.AddMonths(-2), Status = GroupDonationStatus.Closed,
                CreatedAt = DateTimeOffset.UtcNow.AddMonths(-5)
            };
            db.GroupDonations.Add(expiredGroup);
            count++;
        }
        var mealGroup = groups.SingleOrDefault(x => x.Title == "Neighborhood Meal Circle" && x.ProjectId == mealProject.ProjectId);
        if (mealGroup is null)
        {
            mealGroup = new GroupDonation { ProjectId = mealProject.ProjectId, CreatedByUserId = donor.Id,
                Title = "Neighborhood Meal Circle", Description = "Help local volunteers prepare and share meals with families.",
                TargetAmount = 15000m, StartDate = DateTimeOffset.UtcNow.AddDays(-20), EndDate = DateTimeOffset.UtcNow.AddDays(25),
                Status = GroupDonationStatus.Active, CreatedAt = DateTimeOffset.UtcNow.AddDays(-20) };
            db.GroupDonations.Add(mealGroup);
            count++;
        }
        var waterGroup = groups.SingleOrDefault(x => x.Title == "Safe Water for Every Home" && x.ProjectId == waterProject.ProjectId);
        if (waterGroup is null)
        {
            waterGroup = new GroupDonation { ProjectId = waterProject.ProjectId, CreatedByUserId = donor.Id, Title = "Safe Water for Every Home",
                Description = "Invite neighbors to support repairs to a shared water point.", TargetAmount = 22000m, StartDate = DateTimeOffset.UtcNow.AddDays(-14),
                EndDate = DateTimeOffset.UtcNow.AddDays(30), Status = GroupDonationStatus.Active, CreatedAt = DateTimeOffset.UtcNow.AddDays(-14) };
            db.GroupDonations.Add(waterGroup); count++;
        }
        await db.SaveChangesAsync(cancellationToken);

        var existingDonations = await db.Donations
            .Select(x => new { x.DonorId, x.ProjectId, x.GroupDonationId, x.Amount, x.Status })
            .ToListAsync(cancellationToken);
        var existingDonationDates = existingDonations
            .Select(x => (x.DonorId, x.ProjectId, x.GroupDonationId, x.Amount, x.Status))
            .ToHashSet();

        var donationFixtures = new[]
        {
            new Donation { DonorId = donor.Id, ProjectId = healthProject.ProjectId, Amount = 12000m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddDays(-25), IsAnonymous = false },
            new Donation { DonorId = donor.Id, ProjectId = healthProject.ProjectId, Amount = 3500m, Status = DonationStatus.Pending, DonationDate = DateTimeOffset.UtcNow.AddDays(-1), IsAnonymous = false },
            new Donation { DonorId = donor.Id, ProjectId = healthGroup.ProjectId, GroupDonationId = healthGroup.GroupDonationId, Amount = 5000m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddDays(-6), IsAnonymous = false },
            new Donation { DonorId = finance.Id, ProjectId = healthGroup.ProjectId, GroupDonationId = healthGroup.GroupDonationId, Amount = 2500m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddDays(-3), IsAnonymous = true },
            new Donation { DonorId = donor.Id, ProjectId = educationProject.ProjectId, GroupDonationId = expiredGroup.GroupDonationId, Amount = 8000m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddMonths(-3), IsAnonymous = false },
            new Donation { DonorId = donor.Id, ProjectId = educationProject.ProjectId, Amount = 6000m, Status = DonationStatus.Rejected, DonationDate = DateTimeOffset.UtcNow.AddMonths(-2), IsAnonymous = false },
            new Donation { DonorId = donor.Id, ProjectId = mealProject.ProjectId, GroupDonationId = mealGroup.GroupDonationId, Amount = 15000m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddDays(-12), IsAnonymous = false },
            new Donation { DonorId = sampleContributor.Id, ProjectId = mealProject.ProjectId, GroupDonationId = mealGroup.GroupDonationId, Amount = 5000m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddDays(-10), IsAnonymous = true },
            new Donation { DonorId = donor.Id, ProjectId = mealProject.ProjectId, Amount = 40000m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddDays(-8), IsAnonymous = false },
            new Donation { DonorId = donor.Id, ProjectId = waterProject.ProjectId, GroupDonationId = waterGroup.GroupDonationId, Amount = 6500m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddDays(-11), IsAnonymous = false },
            new Donation { DonorId = donor.Id, ProjectId = waterProject.ProjectId, Amount = 1800m, Status = DonationStatus.Pending, DonationDate = DateTimeOffset.UtcNow.AddDays(-1), IsAnonymous = false },
            new Donation { DonorId = donor.Id, ProjectId = reliefProject.ProjectId, Amount = 4200m, Status = DonationStatus.Confirmed, DonationDate = DateTimeOffset.UtcNow.AddDays(-5), IsAnonymous = false }
        };
        foreach (var donation in donationFixtures)
        {
            var key = (donation.DonorId, donation.ProjectId, donation.GroupDonationId, donation.Amount, donation.Status);
            if (existingDonationDates.Add(key))
            {
                db.Donations.Add(donation);
                count++;
            }
        }
        await db.SaveChangesAsync(cancellationToken);

        if (!await db.ProjectFollows.AnyAsync(x => x.DonorId == donor.Id && x.ProjectId == healthProject.ProjectId, cancellationToken))
        {
            db.ProjectFollows.Add(new ProjectFollow { DonorId = donor.Id, ProjectId = healthProject.ProjectId });
            count++;
        }
        if (!await db.ProjectFollows.AnyAsync(x => x.DonorId == donor.Id && x.ProjectId == educationProject.ProjectId, cancellationToken))
        {
            db.ProjectFollows.Add(new ProjectFollow { DonorId = donor.Id, ProjectId = educationProject.ProjectId });
            count++;
        }
        if (!await db.ProjectFollows.AnyAsync(x => x.DonorId == donor.Id && x.ProjectId == waterProject.ProjectId, cancellationToken))
        {
            db.ProjectFollows.Add(new ProjectFollow { DonorId = donor.Id, ProjectId = waterProject.ProjectId }); count++;
        }
        await db.SaveChangesAsync(cancellationToken);

        var milestones = await db.ProjectMilestones.Where(x => x.ProjectId == healthProject.ProjectId).ToListAsync(cancellationToken);
        var clinicMilestone = milestones.SingleOrDefault(x => x.Title == "First neighborhood clinic");
        if (clinicMilestone is null)
        {
            clinicMilestone = new ProjectMilestone
            {
                ProjectId = healthProject.ProjectId, Title = "First neighborhood clinic",
                Description = "Set up the mobile clinic and welcome the first families.",
                StartDate = DateTimeOffset.UtcNow.AddMonths(-2), DueDate = DateTimeOffset.UtcNow.AddDays(-10),
                CompletedAt = DateTimeOffset.UtcNow.AddDays(-9), DisplayOrder = 1, Status = MilestoneStatus.Completed
            };
            db.ProjectMilestones.Add(clinicMilestone);
            count++;
        }
        var followUpMilestone = milestones.SingleOrDefault(x => x.Title == "Follow-up visits and referrals");
        if (followUpMilestone is null)
        {
            followUpMilestone = new ProjectMilestone
            {
                ProjectId = healthProject.ProjectId, Title = "Follow-up visits and referrals",
                Description = "Continue follow-up visits and connect families with local care.",
                StartDate = DateTimeOffset.UtcNow.AddDays(-5), DueDate = DateTimeOffset.UtcNow.AddMonths(2),
                DisplayOrder = 2, Status = MilestoneStatus.InProgress
            };
            db.ProjectMilestones.Add(followUpMilestone);
            count++;
        }
        var classroomMilestone = await db.ProjectMilestones.SingleOrDefaultAsync(x => x.ProjectId == educationProject.ProjectId && x.Title == "Repair and reopen the classroom", cancellationToken);
        if (classroomMilestone is null)
        {
            classroomMilestone = new ProjectMilestone
            {
                ProjectId = educationProject.ProjectId, Title = "Repair and reopen the classroom",
                Description = "Complete repairs and prepare the space for students.",
                StartDate = DateTimeOffset.UtcNow.AddMonths(-9), DueDate = DateTimeOffset.UtcNow.AddMonths(-3),
                CompletedAt = DateTimeOffset.UtcNow.AddMonths(-3), DisplayOrder = 1, Status = MilestoneStatus.Completed
            };
            db.ProjectMilestones.Add(classroomMilestone);
            count++;
        }
        var mealMilestone = await db.ProjectMilestones.SingleOrDefaultAsync(x => x.ProjectId == mealProject.ProjectId && x.Title == "Volunteer meal preparation", cancellationToken);
        if (mealMilestone is null)
        {
            mealMilestone = new ProjectMilestone { ProjectId = mealProject.ProjectId, Title = "Volunteer meal preparation",
                Description = "Coordinate volunteer shifts, meal planning, and distribution supplies.", StartDate = DateTimeOffset.UtcNow.AddMonths(-1),
                DueDate = DateTimeOffset.UtcNow.AddDays(-8), CompletedAt = DateTimeOffset.UtcNow.AddDays(-7), DisplayOrder = 1,
                Status = MilestoneStatus.Completed };
            db.ProjectMilestones.Add(mealMilestone);
            count++;
        }
        var mealDistributionMilestone = await db.ProjectMilestones.SingleOrDefaultAsync(x => x.ProjectId == mealProject.ProjectId && x.Title == "Weekly meal distribution", cancellationToken);
        if (mealDistributionMilestone is null)
        {
            mealDistributionMilestone = new ProjectMilestone { ProjectId = mealProject.ProjectId, Title = "Weekly meal distribution",
                Description = "Continue the neighborhood meal program and share regular progress updates.", StartDate = DateTimeOffset.UtcNow.AddDays(-6),
                DueDate = DateTimeOffset.UtcNow.AddMonths(4), DisplayOrder = 2, Status = MilestoneStatus.InProgress };
            db.ProjectMilestones.Add(mealDistributionMilestone);
            count++;
        }
        await db.SaveChangesAsync(cancellationToken);

        var updates = await db.MilestoneUpdates.Where(x => x.MilestoneId == clinicMilestone.MilestoneId).ToListAsync(cancellationToken);
        var clinicUpdate = updates.SingleOrDefault(x => x.Description.StartsWith("Our first mobile clinic", StringComparison.Ordinal));
        if (clinicUpdate is null)
        {
            clinicUpdate = new MilestoneUpdate
            {
                MilestoneId = clinicMilestone.MilestoneId, CreatedByUserId = orgManager.Id,
                Description = "Our first mobile clinic welcomed families for screenings and health guidance.",
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-8), UpdatedAt = DateTimeOffset.UtcNow.AddDays(-8)
            };
            db.MilestoneUpdates.Add(clinicUpdate);
            count++;
        }
        var followUpUpdates = await db.MilestoneUpdates.Where(x => x.MilestoneId == followUpMilestone.MilestoneId).ToListAsync(cancellationToken);
        var followUpUpdate = followUpUpdates.SingleOrDefault(x => x.Description.StartsWith("The team has begun", StringComparison.Ordinal));
        if (followUpUpdate is null)
        {
            followUpUpdate = new MilestoneUpdate
            {
                MilestoneId = followUpMilestone.MilestoneId, CreatedByUserId = orgManager.Id,
                Description = "The team has begun follow-up visits and is coordinating referrals with nearby clinics.",
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-2), UpdatedAt = DateTimeOffset.UtcNow.AddDays(-2)
            };
            db.MilestoneUpdates.Add(followUpUpdate);
            count++;
        }
        const string mealUpdateDescription = "Volunteers prepared the first community meal and organized weekly distribution with neighborhood families.";
        var mealUpdate = await db.MilestoneUpdates.SingleOrDefaultAsync(x => x.MilestoneId == mealMilestone.MilestoneId && x.Description == mealUpdateDescription, cancellationToken);
        if (mealUpdate is null)
        {
            mealUpdate = new MilestoneUpdate { MilestoneId = mealMilestone.MilestoneId, CreatedByUserId = orgManager.Id,
                Description = mealUpdateDescription,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-6), UpdatedAt = DateTimeOffset.UtcNow.AddDays(-6) };
            db.MilestoneUpdates.Add(mealUpdate);
            count++;
        }
        await db.SaveChangesAsync(cancellationToken);

        if (!await db.MilestoneMedia.AnyAsync(x => x.UpdateId == clinicUpdate.UpdateId, cancellationToken))
        {
            db.MilestoneMedia.Add(new MilestoneMedia
            {
                UpdateId = clinicUpdate.UpdateId, FileUrl = "/assets/clinic-photo.jpg", MediaType = "image/jpeg",
                Caption = "The mobile clinic team preparing for a neighborhood visit.", UploadedAt = clinicUpdate.CreatedAt
            });
            count++;
        }
        if (!await db.MilestoneMedia.AnyAsync(x => x.UpdateId == followUpUpdate.UpdateId, cancellationToken))
        {
            db.MilestoneMedia.Add(new MilestoneMedia
            {
                UpdateId = followUpUpdate.UpdateId, FileUrl = "/assets/clinic-followup-photo.jpg", MediaType = "image/jpeg",
                Caption = "Community health volunteers organizing follow-up visits.", UploadedAt = followUpUpdate.CreatedAt
            });
            count++;
        }
        if (!await db.MilestoneMedia.AnyAsync(x => x.UpdateId == mealUpdate.UpdateId, cancellationToken))
        {
            db.MilestoneMedia.Add(new MilestoneMedia { UpdateId = mealUpdate.UpdateId, FileUrl = "/assets/community-meal-photo.jpg",
                MediaType = "image/jpeg", Caption = "Volunteers sharing a community meal.", UploadedAt = mealUpdate.CreatedAt });
            count++;
        }
        var clinicMedia = await db.MilestoneMedia.Where(x => x.UpdateId == clinicUpdate.UpdateId).ToListAsync(cancellationToken);
        foreach (var media in clinicMedia.Where(x => x.FileUrl == "/assets/clinic-update.svg"))
        {
            media.FileUrl = "/assets/clinic-photo.jpg";
            media.MediaType = "image/jpeg";
        }
        var followUpMedia = await db.MilestoneMedia.Where(x => x.UpdateId == followUpUpdate.UpdateId).ToListAsync(cancellationToken);
        foreach (var media in followUpMedia.Where(x => x.FileUrl == "/assets/follow-up-update.svg"))
        {
            media.FileUrl = "/assets/clinic-followup-photo.jpg";
            media.MediaType = "image/jpeg";
        }
        await db.SaveChangesAsync(cancellationToken);

        var expenses = await db.ProjectExpenses.Where(x => x.ProjectId == healthProject.ProjectId).ToListAsync(cancellationToken);
        var approvedExpense = expenses.SingleOrDefault(x => x.Description == "Mobile clinic transport and supplies");
        if (approvedExpense is null)
        {
            approvedExpense = new ProjectExpense
            {
                ProjectId = healthProject.ProjectId, RecordedByUserId = orgManager.Id,
                Description = "Mobile clinic transport and supplies", Amount = 18500m,
                ExpenseDate = DateTimeOffset.UtcNow.AddDays(-7), ApprovalStatus = ExpenseApprovalStatus.Approved,
                ApprovedByUserId = finance.Id, ApprovedAt = DateTimeOffset.UtcNow.AddDays(-5),
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-7)
            };
            db.ProjectExpenses.Add(approvedExpense);
            count++;
        }
        var pendingExpense = expenses.SingleOrDefault(x => x.Description == "Health screening materials");
        if (pendingExpense is null)
        {
            pendingExpense = new ProjectExpense
            {
                ProjectId = healthProject.ProjectId, RecordedByUserId = orgManager.Id,
                Description = "Health screening materials", Amount = 6200m,
                ExpenseDate = DateTimeOffset.UtcNow.AddDays(-1), ApprovalStatus = ExpenseApprovalStatus.Pending,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-1)
            };
            db.ProjectExpenses.Add(pendingExpense);
            count++;
        }
        var rejectedExpense = expenses.SingleOrDefault(x => x.Description == "Unitemized equipment purchase");
        if (rejectedExpense is null)
        {
            rejectedExpense = new ProjectExpense
            {
                ProjectId = healthProject.ProjectId, RecordedByUserId = orgManager.Id,
                Description = "Unitemized equipment purchase", Amount = 4100m,
                ExpenseDate = DateTimeOffset.UtcNow.AddDays(-18), ApprovalStatus = ExpenseApprovalStatus.Rejected,
                RejectionReason = "Please attach an itemized receipt for the recorded amount.",
                ApprovedByUserId = finance.Id, ApprovedAt = DateTimeOffset.UtcNow.AddDays(-15),
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-18)
            };
            db.ProjectExpenses.Add(rejectedExpense);
            count++;
        }
        await db.SaveChangesAsync(cancellationToken);

        var privateRoot = Path.Combine(environment.ContentRootPath, "App_Data", "PrivateExpenseDocuments");
        Directory.CreateDirectory(privateRoot);
        var invoicePath = Path.Combine(privateRoot, "sample-invoice-transport.txt");
        if (!File.Exists(invoicePath))
        {
            await File.WriteAllTextAsync(invoicePath,
                "RAFEeq DEVELOPMENT SAMPLE INVOICE\r\n\r\nSupplier: Nile Community Transport (sample)\r\nItem: Mobile clinic transport and supplies\r\nAmount: EGP 18,500.00\r\nDate: Development sample record\r\n\r\nThis document is fictional seed data for local testing.\r\n",
                cancellationToken);
        }
        var pendingInvoicePath = Path.Combine(privateRoot, "sample-invoice-screening.txt");
        if (!File.Exists(pendingInvoicePath))
        {
            await File.WriteAllTextAsync(pendingInvoicePath,
                "RAFEeq DEVELOPMENT SAMPLE INVOICE\r\n\r\nSupplier: Community Health Supplies (sample)\r\nItem: Screening materials\r\nAmount: EGP 6,200.00\r\nStatus: Pending Finance review\r\n\r\nThis document is fictional seed data for local testing.\r\n",
                cancellationToken);
        }
        var rejectedInvoicePath = Path.Combine(privateRoot, "sample-invoice-unitemized.txt");
        if (!File.Exists(rejectedInvoicePath))
        {
            await File.WriteAllTextAsync(rejectedInvoicePath,
                "RAFEeq DEVELOPMENT SAMPLE INVOICE\r\n\r\nSupplier: Community Equipment Store (sample)\r\nDescription: General equipment purchase; item list not supplied\r\nAmount: EGP 4,100.00\r\nReview outcome: Rejected\r\nReason: Please attach an itemized receipt for the recorded amount.\r\n\r\nThis document is fictional seed data for local testing.\r\n",
                cancellationToken);
        }

        await AddDocumentIfMissing(approvedExpense, "PrivateExpenseDocuments/sample-invoice-transport.txt", "text/plain", cancellationToken);
        await AddDocumentIfMissing(pendingExpense, "PrivateExpenseDocuments/sample-invoice-screening.txt", "text/plain", cancellationToken);
        await AddDocumentIfMissing(rejectedExpense, "PrivateExpenseDocuments/sample-invoice-unitemized.txt", "text/plain", cancellationToken);
        await AddSamplePreview(approvedExpense, "sample-invoice-transport-preview.svg", "Nile Community Transport", cancellationToken);
        await AddSamplePreview(pendingExpense, "sample-invoice-screening-preview.svg", "Community Health Supplies", cancellationToken);
        await AddSamplePreview(rejectedExpense, "sample-invoice-unitemized-preview.svg", "Community Equipment Store", cancellationToken);

        if (!await db.AuditLogs.AnyAsync(x => x.EntityName == "Project" && x.EntityId == healthProject.ProjectId.ToString() && x.Action == "SeededDevelopmentProject", cancellationToken))
        {
            db.AuditLogs.Add(new AuditLog
            {
                UserId = admin.Id, Action = "SeededDevelopmentProject", EntityName = "Project",
                EntityId = healthProject.ProjectId.ToString(), Timestamp = DateTimeOffset.UtcNow,
                Details = "Development sample activity for the Admin audit-log screen."
            });
            count++;
        }
        await db.SaveChangesAsync(cancellationToken);
        return count;

        async Task AddDocumentIfMissing(ProjectExpense expense, string path, string type, CancellationToken token)
        {
            if (!await db.ExpenseDocuments.AnyAsync(x => x.ExpenseId == expense.ExpenseId && x.FileUrl == path, token))
            {
                db.ExpenseDocuments.Add(new ExpenseDocument
                {
                    ExpenseId = expense.ExpenseId, FileUrl = path, DocumentType = type, UploadedAt = DateTimeOffset.UtcNow.AddDays(-5)
                });
                count++;
                await db.SaveChangesAsync(token);
            }
        }

        async Task AddSamplePreview(ProjectExpense expense, string fileName, string supplier, CancellationToken token)
        {
            var path = Path.Combine(privateRoot, fileName);
            if (!File.Exists(path))
            {
                static string Xml(string value) => System.Net.WebUtility.HtmlEncode(value);
                var status = expense.ApprovalStatus.ToString().ToUpperInvariant();
                var reason = expense.RejectionReason is null ? "Sample document for local Development review." : Xml(expense.RejectionReason);
                var svg = $"""<svg xmlns="http://www.w3.org/2000/svg" width="620" height="800" viewBox="0 0 620 800"><rect width="620" height="800" fill="#f2f0e8"/><rect x="42" y="38" width="536" height="724" rx="18" fill="#fff" stroke="#d9ddd4" stroke-width="2"/><rect x="42" y="38" width="536" height="82" rx="18" fill="#343632"/><path d="M42 102h536v18H42z" fill="#343632"/><text x="76" y="88" fill="#fff" font-family="Arial,sans-serif" font-size="24" font-weight="700">RAFE EQ • DEVELOPMENT SAMPLE</text><text x="76" y="168" fill="#526653" font-family="Arial,sans-serif" font-size="13" font-weight="700">NOT A REAL INVOICE OR FINANCIAL RECORD</text><text x="76" y="220" fill="#343632" font-family="Arial,sans-serif" font-size="21" font-weight="700">Supporting expense document</text><text x="76" y="270" fill="#65746d" font-family="Arial,sans-serif" font-size="15">Supplier</text><text x="76" y="296" fill="#343632" font-family="Arial,sans-serif" font-size="18">{Xml(supplier)}</text><text x="76" y="350" fill="#65746d" font-family="Arial,sans-serif" font-size="15">Expense</text><text x="76" y="376" fill="#343632" font-family="Arial,sans-serif" font-size="18">{Xml(expense.Description)}</text><text x="76" y="430" fill="#65746d" font-family="Arial,sans-serif" font-size="15">Recorded amount</text><text x="76" y="462" fill="#343632" font-family="Arial,sans-serif" font-size="25" font-weight="700">EGP {expense.Amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture)}</text><rect x="76" y="502" width="190" height="42" rx="21" fill="#d1ddd0"/><text x="98" y="529" fill="#343632" font-family="Arial,sans-serif" font-size="15" font-weight="700">STATUS: {status}</text><text x="76" y="600" fill="#65746d" font-family="Arial,sans-serif" font-size="13">{reason}</text><path d="M76 658h468" stroke="#d9ddd4"/><text x="76" y="700" fill="#65746d" font-family="Arial,sans-serif" font-size="12">Fictional sample generated for Rafeeq Development testing.</text></svg>""";
                await File.WriteAllTextAsync(path, svg, token);
            }
            await AddDocumentIfMissing(expense, "PrivateExpenseDocuments/" + fileName, "image/svg+xml", token);
        }
    }

    private async Task EnsureSingleRoleAsync(ApplicationUser user, string expectedRole)
    {
        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count == 0)
            EnsureSuccess(await userManager.AddToRoleAsync(user, expectedRole), $"assigning role {expectedRole}");
        else if (roles.Count != 1 || !roles.Contains(expectedRole, StringComparer.Ordinal))
            throw new InvalidOperationException($"Account {user.Email} already has a role assignment that conflicts with the one-role seed policy.");
    }

    private static void ReplaceSeedImage(Project project, string oldUrl, string newUrl)
    {
        if (project.CoverImageUrl == oldUrl)
            project.CoverImageUrl = newUrl;
    }

    private static string CreateStrongPassword()
    {
        const string lower = "abcdefghijkmnopqrstuvwxyz";
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string digits = "23456789";
        const string symbols = "!#$%&*+-=?@_";
        var chars = new List<char>
        {
            Pick(lower), Pick(upper), Pick(digits), Pick(symbols)
        };
        var alphabet = lower + upper + digits + symbols;
        while (chars.Count < 28) chars.Add(Pick(alphabet));
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars.ToArray());

        static char Pick(string alphabet) => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
    }

    private static void EnsureSuccess(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"Identity failed while {operation}: {string.Join("; ", result.Errors.Select(x => x.Description))}");
    }
}
