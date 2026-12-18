using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Rafeeq.API.Models;

namespace Rafeeq.API.Data;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<ProjectCategory> ProjectCategories => Set<ProjectCategory>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectFollow> ProjectFollows => Set<ProjectFollow>();
    public DbSet<Donation> Donations => Set<Donation>();
    public DbSet<DonationPaymentAttempt> DonationPaymentAttempts => Set<DonationPaymentAttempt>();
    public DbSet<GroupDonation> GroupDonations => Set<GroupDonation>();
    public DbSet<ProjectMilestone> ProjectMilestones => Set<ProjectMilestone>();
    public DbSet<MilestoneUpdate> MilestoneUpdates => Set<MilestoneUpdate>();
    public DbSet<MilestoneMedia> MilestoneMedia => Set<MilestoneMedia>();
    public DbSet<ProjectExpense> ProjectExpenses => Set<ProjectExpense>();
    public DbSet<ExpenseDocument> ExpenseDocuments => Set<ExpenseDocument>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(x => x.FullName).HasMaxLength(160).IsRequired();
            entity.Property(x => x.ProfileImageUrl).HasMaxLength(500);
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(0)");
            entity.HasIndex(x => x.Email).IsUnique();
        });

        builder.Entity<Organization>(entity =>
        {
            entity.ToTable("Organization");
            entity.HasKey(x => x.OrganizationId);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(256).IsRequired();
            entity.Property(x => x.PhoneNumber).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Address).HasMaxLength(500).IsRequired();
            entity.Property(x => x.LogoUrl).HasMaxLength(500);
            entity.Property(x => x.VerificationStatus).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(0)");
            entity.HasIndex(x => x.ManagerUserId).IsUnique();
            entity.HasOne(x => x.Manager).WithOne().HasForeignKey<Organization>(x => x.ManagerUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ProjectCategory>(entity =>
        {
            entity.ToTable("ProjectCategory");
            entity.HasKey(x => x.CategoryId);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(1000).IsRequired();
            entity.HasIndex(x => x.Name).IsUnique();
        });

        builder.Entity<Project>(entity =>
        {
            entity.ToTable("Project", table =>
            {
                table.HasCheckConstraint("CK_Project_TargetAmount_Positive", "[TargetAmount] > 0");
                table.HasCheckConstraint("CK_Project_EndDate_AfterStartDate", "[EndDate] >= [StartDate]");
            });
            entity.HasKey(x => x.ProjectId);
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(6000).IsRequired();
            entity.Property(x => x.TargetAmount).HasPrecision(18, 2);
            entity.Property(x => x.CoverImageUrl).HasMaxLength(500);
            entity.Property(x => x.StartDate).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.EndDate).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.ApprovalStatus).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.ProjectStatus).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.ReviewedAt).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.RejectionReason).HasMaxLength(2000);
            entity.HasOne(x => x.Organization).WithMany(x => x.Projects).HasForeignKey(x => x.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Category).WithMany(x => x.Projects).HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ReviewedByAdmin).WithMany().HasForeignKey(x => x.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.ApprovalStatus, x.ProjectStatus });
        });

        builder.Entity<ProjectFollow>(entity =>
        {
            entity.ToTable("ProjectFollow");
            entity.HasKey(x => new { x.DonorId, x.ProjectId });
            entity.HasOne(x => x.Donor).WithMany().HasForeignKey(x => x.DonorId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Project).WithMany(x => x.Follows).HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Donation>(entity =>
        {
            entity.ToTable("Donation", table => table.HasCheckConstraint("CK_Donation_Amount_Positive", "[Amount] > 0"));
            entity.HasKey(x => x.DonationId);
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.DonationDate).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.TransactionRef).HasMaxLength(200);
            entity.Property(x => x.RequestIdempotencyKey).HasMaxLength(64).HasDefaultValueSql("CONVERT(varchar(36), NEWID())").IsRequired();
            entity.HasOne(x => x.Donor).WithMany().HasForeignKey(x => x.DonorId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Project).WithMany(x => x.Donations).HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.GroupDonation).WithMany(x => x.Donations).HasForeignKey(x => x.GroupDonationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.ProjectId, x.Status });
            entity.HasIndex(x => new { x.DonorId, x.DonationDate });
            entity.HasIndex(x => x.RequestIdempotencyKey).IsUnique();
        });

        builder.Entity<DonationPaymentAttempt>(entity =>
        {
            entity.ToTable("DonationPaymentAttempt");
            entity.HasKey(x => x.PaymentAttemptId);
            entity.Property(x => x.Provider).HasMaxLength(40).IsRequired();
            entity.Property(x => x.ProviderOrderReference).HasMaxLength(160).IsRequired();
            entity.Property(x => x.ProviderTransactionReference).HasMaxLength(160);
            entity.Property(x => x.PaymentStatus).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.UpdatedAt).HasColumnType("datetimeoffset(0)");
            entity.HasOne(x => x.Donation).WithMany(x => x.PaymentAttempts).HasForeignKey(x => x.DonationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.Provider, x.ProviderOrderReference }).IsUnique();
            entity.HasIndex(x => x.ProviderTransactionReference).IsUnique()
                .HasFilter("[ProviderTransactionReference] IS NOT NULL");
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
        });

        builder.Entity<GroupDonation>(entity =>
        {
            entity.ToTable("GroupDonation", table =>
            {
                table.HasCheckConstraint("CK_GroupDonation_TargetAmount_Positive", "[TargetAmount] > 0");
                table.HasCheckConstraint("CK_GroupDonation_EndDate_AfterStartDate", "[EndDate] >= [StartDate]");
            });
            entity.HasKey(x => x.GroupDonationId);
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.TargetAmount).HasPrecision(18, 2);
            entity.Property(x => x.StartDate).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.EndDate).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(0)");
            entity.HasOne(x => x.Project).WithMany(x => x.GroupDonations).HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ProjectMilestone>(entity =>
        {
            entity.ToTable("ProjectMilestone");
            entity.HasKey(x => x.MilestoneId);
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(3000).IsRequired();
            entity.Property(x => x.StartDate).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.DueDate).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.CompletedAt).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            entity.HasOne(x => x.Project).WithMany(x => x.Milestones).HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MilestoneUpdate>(entity =>
        {
            entity.ToTable("MilestoneUpdate");
            entity.HasKey(x => x.UpdateId);
            entity.Property(x => x.Description).HasMaxLength(5000).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.UpdatedAt).HasColumnType("datetimeoffset(0)");
            entity.HasOne(x => x.Milestone).WithMany(x => x.Updates).HasForeignKey(x => x.MilestoneId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MilestoneMedia>(entity =>
        {
            entity.ToTable("MilestoneMedia");
            entity.HasKey(x => x.MediaId);
            entity.Property(x => x.FileUrl).HasMaxLength(500).IsRequired();
            entity.Property(x => x.MediaType).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Caption).HasMaxLength(500).IsRequired();
            entity.Property(x => x.UploadedAt).HasColumnType("datetimeoffset(0)");
            entity.HasOne(x => x.Update).WithMany(x => x.Media).HasForeignKey(x => x.UpdateId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ProjectExpense>(entity =>
        {
            entity.ToTable("ProjectExpense", table => table.HasCheckConstraint("CK_ProjectExpense_Amount_Positive", "[Amount] > 0"));
            entity.HasKey(x => x.ExpenseId);
            entity.Property(x => x.Description).HasMaxLength(3000).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.ExpenseDate).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.ApprovalStatus).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.RejectionReason).HasMaxLength(2000);
            entity.Property(x => x.ApprovedAt).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(0)");
            entity.HasOne(x => x.Project).WithMany(x => x.Expenses).HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.RecordedByUser).WithMany().HasForeignKey(x => x.RecordedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ApprovedByUser).WithMany().HasForeignKey(x => x.ApprovedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.ApprovalStatus, x.ProjectId });
        });

        builder.Entity<ExpenseDocument>(entity =>
        {
            entity.ToTable("ExpenseDocument");
            entity.HasKey(x => x.DocumentId);
            entity.Property(x => x.FileUrl).HasMaxLength(500).IsRequired();
            entity.Property(x => x.DocumentType).HasMaxLength(120).IsRequired();
            entity.Property(x => x.UploadedAt).HasColumnType("datetimeoffset(0)");
            entity.HasOne(x => x.Expense).WithMany(x => x.Documents).HasForeignKey(x => x.ExpenseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("AuditLog");
            entity.HasKey(x => x.AuditLogId);
            entity.Property(x => x.Action).HasMaxLength(120).IsRequired();
            entity.Property(x => x.EntityName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.EntityId).HasMaxLength(160).IsRequired();
            entity.Property(x => x.Timestamp).HasColumnType("datetimeoffset(0)");
            entity.Property(x => x.Details).HasMaxLength(4000).IsRequired();
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.EntityName, x.EntityId, x.Timestamp });
        });
    }
}
