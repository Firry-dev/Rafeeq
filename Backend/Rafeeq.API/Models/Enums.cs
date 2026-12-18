namespace Rafeeq.API.Models;

public enum OrganizationVerificationStatus { Pending, Approved, Rejected }
public enum ProjectApprovalStatus { Pending, Approved, Rejected }
public enum ProjectExecutionStatus { Ongoing, Completed }
public enum DonationStatus { Pending, Confirmed, Rejected }
public enum GroupDonationStatus { Active, Closed }
public enum MilestoneStatus { NotStarted, InProgress, Completed }
public enum ExpenseApprovalStatus { Pending, Approved, Rejected }
public enum PaymentAttemptStatus { Pending, Succeeded, Failed, Cancelled, Expired }
