using System.Text.Json.Serialization;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using Rafeeq.API.Data;
using Rafeeq.API.Models;
using Rafeeq.API.Services;

var builder = WebApplication.CreateBuilder(args);

if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DefaultConnection")))
    throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be configured for this environment.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddDataProtection();

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = !builder.Environment.IsDevelopment();
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Password.RequiredLength = 12;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "__Host-Rafeeq.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.None;
    options.Cookie.Path = "/";
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "__Host-Rafeeq.Xsrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.None;
    options.Cookie.Path = "/";
});

var frontendOrigin = builder.Configuration["Frontend:Origin"];
if (string.IsNullOrWhiteSpace(frontendOrigin))
    throw new InvalidOperationException("Frontend:Origin must be configured for this environment.");
builder.Services.AddCors(options => options.AddPolicy("RafeeqFrontend", policy =>
    policy.WithOrigins(frontendOrigin).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("authentication", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 180, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
});

builder.Services.AddControllersWithViews().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHttpClient("PaymobSandbox", client => { client.Timeout = TimeSpan.FromSeconds(25); });
builder.Services.AddScoped<DevelopmentDataSeeder>();
builder.Services.AddSingleton<DevelopmentCredentialVault>();
builder.Services.AddSingleton<DevelopmentDonationTestSecretVault>();
builder.Services.AddSingleton<IdempotencyKeyService>();
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<DevelopmentEmailVault>();
    builder.Services.AddSingleton<IEmailSenderService, DevelopmentEmailSender>();
}
else
    builder.Services.AddSingleton<IEmailSenderService, SmtpEmailSender>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // Read the protected credential vault without invoking migrations, seeding, or account updates.
    if (args.Contains("--show-development-test-credentials", StringComparer.OrdinalIgnoreCase))
    {
        var vault = app.Services.GetRequiredService<DevelopmentCredentialVault>();
        try
        {
            foreach (var account in vault.Read())
                Console.WriteLine($"{account.Role} | {account.Email} | {account.Password}");
        }
        catch (FileNotFoundException)
        {
            Console.WriteLine("TEST_ACCOUNT_PASSWORDS_UNAVAILABLE | Existing Identity passwords cannot be recovered from the protected vault. No account or password was changed.");
        }
        catch (CryptographicException)
        {
            Console.WriteLine("TEST_ACCOUNT_PASSWORDS_UNAVAILABLE | The protected vault cannot be decrypted in this Windows profile. No account or password was changed.");
        }
        return;
    }
    await PrepareDevelopmentDatabaseAsync(app.Services, app.Logger);
    if (args.Contains("--show-development-email-inbox", StringComparer.OrdinalIgnoreCase))
    {
        var vault = app.Services.GetRequiredService<DevelopmentEmailVault>();
        var messages = await vault.ReadAsync();
        foreach (var message in messages)
            Console.WriteLine("RAFE_EQ_DEV_EMAIL:" + System.Text.Json.JsonSerializer.Serialize(message));
        return;
    }
    if (args.Contains("--setup-development", StringComparer.OrdinalIgnoreCase))
    {
        app.Logger.LogInformation("Development database is migrated and seeded. Setup-only mode is complete.");
        return;
    }

}
else if (args.Contains("--setup-development", StringComparer.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("The Development setup command cannot run outside the Development environment.");
}

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var failure = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    if (failure is not null) app.Logger.LogError(failure, "Unhandled API request failure {TraceIdentifier}", context.TraceIdentifier);
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/problem+json";
    await context.Response.WriteAsJsonAsync(new { title = "An unexpected error occurred.", status = 500 });
}));
if (!app.Environment.IsDevelopment()) app.UseHsts();

app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});
app.UseRouting();
app.UseRateLimiter();
app.UseCors("RafeeqFrontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "ok", environment = app.Environment.EnvironmentName }));
if (app.Environment.IsDevelopment())
{
    app.MapGet("/api/dev/authorization/seeded-role-matrix", async (
        UserManager<ApplicationUser> users,
        IAuthorizationService authorization) =>
    {
        var fixtures = new (string Email, string Role)[]
        {
            ("admin@rafeeq.test", ApplicationRoles.Admin),
            ("donor@rafeeq.test", ApplicationRoles.Donor),
            ("organization@rafeeq.test", ApplicationRoles.OrganizationManager),
            ("finance@rafeeq.test", ApplicationRoles.FinanceManager)
        };
        var matrix = new List<object>();
        foreach (var fixture in fixtures)
        {
            var user = await users.FindByEmailAsync(fixture.Email);
            if (user is null) return Results.Problem($"Missing Development fixture account: {fixture.Email}", statusCode: 500);
            var assignedRoles = await users.GetRolesAsync(user);
            if (assignedRoles.Count != 1 || assignedRoles[0] != fixture.Role)
                return Results.Problem($"Invalid role assignment for Development fixture account: {fixture.Email}", statusCode: 500);

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, assignedRoles[0])], "Development role check");
            var principal = new ClaimsPrincipal(identity);
            var checks = new Dictionary<string, bool>();
            foreach (var target in ApplicationRoles.All)
            {
                var result = await authorization.AuthorizeAsync(principal, null, new RolesAuthorizationRequirement([target]));
                checks[target] = result.Succeeded;
            }
            matrix.Add(new { fixture.Email, assignedRole = assignedRoles[0], authorization = checks });
        }
        return Results.Ok(matrix);
    }).AllowAnonymous();
}
app.MapControllers();
await app.RunAsync();

static async Task PrepareDevelopmentDatabaseAsync(IServiceProvider services, ILogger logger)
{
    await using var scope = services.CreateAsyncScope();
    var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
    if (!environment.IsDevelopment())
        throw new InvalidOperationException("Development data bootstrap refused outside Development.");

    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
    var seeder = scope.ServiceProvider.GetRequiredService<DevelopmentDataSeeder>();
    var result = await seeder.SeedAsync();
    var credentials = scope.ServiceProvider.GetRequiredService<DevelopmentCredentialVault>();
    await credentials.RenameEmailsAsync(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["admin@test.com"] = "admin@rafeeq.test", ["donor@test.com"] = "donor@rafeeq.test",
        ["org@test.com"] = "organization@rafeeq.test", ["finance@test.com"] = "finance@rafeeq.test"
    });
    await ActivateDevelopmentAccountsAsync(scope.ServiceProvider);
    scope.ServiceProvider.GetRequiredService<DevelopmentDonationTestSecretVault>().GetOrCreate();
    if (result.NewAccounts.Count > 0)
    {
        await credentials.SaveNewAsync(result.NewAccounts);
        Console.WriteLine("New Development test credentials were stored in this Windows user's DPAPI-protected credential vault.");
        Console.WriteLine("Run scripts\\Show-DevelopmentCredentials.ps1 in your managed local PowerShell session to view them.");
    }
    logger.LogInformation("Development bootstrap complete. {NewRecordCount} sample records added.", result.NewRecordCount);
}

static async Task ActivateDevelopmentAccountsAsync(IServiceProvider services)
{
    await using var scope = services.CreateAsyncScope();
    var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
    if (!environment.IsDevelopment())
        throw new InvalidOperationException("Development account activation refused outside Development.");

    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var unconfirmedUsers = await userManager.Users.Where(user => !user.EmailConfirmed).ToListAsync();
    foreach (var user in unconfirmedUsers)
    {
        user.EmailConfirmed = true;
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException($"Could not activate Development account {user.Id}: {string.Join("; ", result.Errors.Select(error => error.Code))}");
    }
}
