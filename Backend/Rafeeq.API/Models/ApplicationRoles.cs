namespace Rafeeq.API.Models;

public static class ApplicationRoles
{
    public const string Admin = "Admin";
    public const string Donor = "Donor";
    public const string OrganizationManager = "Organization Manager";
    public const string FinanceManager = "Finance Manager";

    public static readonly IReadOnlyList<string> All =
    [
        Admin,
        Donor,
        OrganizationManager,
        FinanceManager
    ];
}

public static class DashboardRoutes
{
    public static string ForRole(string role) => role switch
    {
        ApplicationRoles.Admin => "/admin/dashboard.html",
        ApplicationRoles.Donor => "/donor/dashboard.html",
        ApplicationRoles.OrganizationManager => "/organization/dashboard.html",
        ApplicationRoles.FinanceManager => "/finance/dashboard.html",
        _ => "/"
    };
}
