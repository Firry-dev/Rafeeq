using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rafeeq.API.Data;
using Rafeeq.API.Models;
using Rafeeq.API.Services;

namespace Rafeeq.API.Controllers;

public sealed record StartPaymentRequest([Range(1, int.MaxValue)] int DonationId);
public sealed record PaymentStartResponse(int PaymentAttemptId, string IdempotencyKey, string CheckoutUrl, PaymentAttemptStatus Status);

[ApiController, Route("api/payments"), Authorize(Roles = ApplicationRoles.Donor)]
public sealed class PaymobController(ApplicationDbContext db, UserManager<ApplicationUser> users, IHttpClientFactory clients, IConfiguration config, IWebHostEnvironment environment, IdempotencyKeyService idempotencyKeys) : ControllerBase
{
    [HttpGet("paymob/idempotency-key")]
    public async Task<IActionResult> NewIdempotencyKey([FromQuery] int donationId, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || !string.Equals(config["Paymob:Mode"], "Sandbox", StringComparison.Ordinal)) return NotFound();
        var owned = await db.Donations.AnyAsync(x => x.DonationId == donationId && x.DonorId == users.GetUserId(User) && x.Status == DonationStatus.Pending, ct);
        return owned ? Ok(new { idempotencyKey = idempotencyKeys.Issue() }) : NotFound();
    }

    [HttpPost("paymob/start"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Start([FromBody] StartPaymentRequest request, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || !string.Equals(config["Paymob:Mode"], "Sandbox", StringComparison.Ordinal))
            return StatusCode(404);
        var donorId = users.GetUserId(User)!;
        var donation = await db.Donations.SingleOrDefaultAsync(x => x.DonationId == request.DonationId && x.DonorId == donorId, ct);
        if (donation is null) return NotFound();
        if (donation.Status != DonationStatus.Pending) return Conflict(new { message = "Only pending donations can start a sandbox payment." });
        var requestKey = Request.Headers["Idempotency-Key"].ToString();
        if (!idempotencyKeys.TryNormalize(requestKey, out var normalizedKey)) return BadRequest(new { message = "Idempotency-Key must be a valid backend-issued key for this payment attempt." });
        var scopedKey = $"{donation.DonationId}:{normalizedKey}";
        if (scopedKey.Length > 128) return BadRequest(new { message = "Idempotency key is too long." });
        var existing = await db.DonationPaymentAttempts.Include(x => x.Donation).SingleOrDefaultAsync(x => x.IdempotencyKey == scopedKey, ct);
        if (existing is not null)
        {
            if (existing.DonationId != donation.DonationId) return Conflict();
            if (existing.PaymentStatus == PaymentAttemptStatus.Pending && existing.ProviderOrderReference.StartsWith("pending-", StringComparison.Ordinal)) return Conflict(new { message = "The idempotent payment request is being initialized." });
            var reusable = await GetCheckoutAsync(existing, ct); if (reusable is not null) return Ok(reusable);
            return Conflict(new { message = "This payment attempt no longer has an active checkout." });
        }

        var secret = config["Paymob:SecretKey"]; var publicKey = config["Paymob:PublicKey"]; var integration = config["Paymob:IntegrationId"]; var hmac = config["Paymob:HmacSecret"];
        if (string.IsNullOrWhiteSpace(secret) || !secret.StartsWith("sk_test_", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(publicKey) || !publicKey.StartsWith("pk_test_", StringComparison.Ordinal) || !int.TryParse(integration, out var integrationId) || string.IsNullOrWhiteSpace(hmac))
            return StatusCode(503, new { message = "Paymob Development sandbox credentials are not configured. No payment attempt was created." });

        var attempt = new DonationPaymentAttempt { DonationId = donation.DonationId, Provider = "PaymobSandbox", ProviderOrderReference = "pending-" + Guid.NewGuid().ToString("N"), PaymentStatus = PaymentAttemptStatus.Pending, IdempotencyKey = scopedKey, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow };
        db.DonationPaymentAttempts.Add(attempt);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            var raced = await db.DonationPaymentAttempts.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == scopedKey, ct);
            if (raced is not null) return Conflict(new { message = "This idempotent payment request is already being processed or has completed." });
            throw;
        }
        db.AuditLogs.Add(new AuditLog { UserId = donorId, Action = "SandboxPaymentAttemptStarted", EntityName = "DonationPaymentAttempt", EntityId = attempt.PaymentAttemptId.ToString(), Timestamp = DateTimeOffset.UtcNow, Details = "Development Paymob Sandbox attempt initialized." });
        await db.SaveChangesAsync(ct);
        try
        {
            var requestBody = new
            {
                amount = checked((long)decimal.Round(donation.Amount * 100m, 0, MidpointRounding.AwayFromZero)), currency = "EGP", payment_methods = new[] { integrationId },
                items = new[] { new { name = "Rafeeq Donation", amount = checked((long)(donation.Amount * 100m)), description = "Development sandbox donation", quantity = 1 } },
                billing_data = new { apartment = "NA", first_name = "Rafeeq", last_name = "Donor", street = "NA", building = "NA", phone_number = "01000000000", city = "Cairo", country = "EG", email = User.Identity?.Name ?? "donor@example.test", floor = "NA", state = "Cairo" },
                special_reference = attempt.IdempotencyKey, expiration = 3600,
                notification_url = config["Paymob:NotificationUrl"], redirection_url = new Uri(new Uri(config["Frontend:BaseUrl"]!.TrimEnd('/') + "/"), "donor/dashboard.html?payment=returned").ToString()
            };
            if (string.IsNullOrWhiteSpace((string?)requestBody.notification_url)) throw new InvalidOperationException("A public HTTPS Paymob notification URL must be configured through the local HTTPS tunnel.");
            if (!Uri.TryCreate(requestBody.notification_url, UriKind.Absolute, out var callback) || callback.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("Paymob callback URL must use HTTPS.");
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://accept.paymob.com/v1/intention/");
            message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Token", secret);
            message.Content = JsonContent.Create(requestBody);
            using var response = await clients.CreateClient("PaymobSandbox").SendAsync(message, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Paymob Sandbox returned HTTP {(int)response.StatusCode}.");
            using var parsed = JsonDocument.Parse(body); var root = parsed.RootElement;
            var order = root.TryGetProperty("intention_order_id", out var orderEl) ? orderEl.ToString() : null;
            var clientSecret = root.TryGetProperty("client_secret", out var cs) ? cs.GetString() : null;
            if (string.IsNullOrWhiteSpace(order) || string.IsNullOrWhiteSpace(clientSecret)) throw new InvalidOperationException("Paymob Sandbox response did not contain an intention order and client secret.");
            attempt.ProviderOrderReference = order; attempt.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct);
            return Ok(new PaymentStartResponse(attempt.PaymentAttemptId, attempt.IdempotencyKey, $"https://accept.paymob.com/unifiedcheckout/?publicKey={Uri.EscapeDataString(publicKey)}&clientSecret={Uri.EscapeDataString(clientSecret)}", attempt.PaymentStatus));
        }
        catch
        {
            attempt.PaymentStatus = PaymentAttemptStatus.Failed; attempt.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    [HttpGet("paymob/attempts/{id:int}")]
    public async Task<IActionResult> Attempt(int id, CancellationToken ct)
    {
        var row = await db.DonationPaymentAttempts.AsNoTracking().Where(x => x.PaymentAttemptId == id && x.Donation.DonorId == users.GetUserId(User))
            .Select(x => new { x.PaymentAttemptId, x.DonationId, x.PaymentStatus, x.CreatedAt, x.UpdatedAt }).SingleOrDefaultAsync(ct);
        return row is null ? NotFound() : Ok(row);
    }

    private static Task<PaymentStartResponse?> GetCheckoutAsync(DonationPaymentAttempt attempt, CancellationToken ct) => Task.FromResult<PaymentStartResponse?>(null);
}

[ApiController, Route("api/webhooks/paymob")]
public sealed class PaymobWebhookController(ApplicationDbContext db, IConfiguration config, IWebHostEnvironment environment) : ControllerBase
{
    private static readonly string[] HmacKeys = ["amount_cents", "created_at", "currency", "error_occured", "has_parent_transaction", "id", "integration_id", "is_3d_secure", "is_auth", "is_capture", "is_refunded", "is_standalone_payment", "is_voided", "order.id", "owner", "pending", "source_data.pan", "source_data.sub_type", "source_data.type", "success"];

    [HttpPost, AllowAnonymous, IgnoreAntiforgeryToken, RequestSizeLimit(256_000)]
    public async Task<IActionResult> Transaction([FromQuery] string? hmac, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || !string.Equals(config["Paymob:Mode"], "Sandbox", StringComparison.Ordinal)) return NotFound();
        if (string.IsNullOrWhiteSpace(hmac) || string.IsNullOrWhiteSpace(config["Paymob:HmacSecret"])) return Unauthorized();
        using var json = await JsonDocument.ParseAsync(Request.Body, cancellationToken: ct); var root = json.RootElement;
        if (root.TryGetProperty("type", out var callbackType) && callbackType.GetString() != "TRANSACTION") return BadRequest();
        var obj = root.TryGetProperty("obj", out var nested) ? nested : root;
        var orderObject = obj.TryGetProperty("order", out var ord) ? ord : default;
        var orderId = orderObject.ValueKind == JsonValueKind.Object && orderObject.TryGetProperty("id", out var orderValue) ? orderValue.ToString() : null;
        var txId = obj.TryGetProperty("id", out var idValue) ? idValue.ToString() : null;
        if (string.IsNullOrWhiteSpace(orderId) || string.IsNullOrWhiteSpace(txId)) return BadRequest();
        string computed;
        try { computed = ComputeHmac(obj, orderId); }
        catch (InvalidDataException) { return BadRequest(); }
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(hmac.ToLowerInvariant()))) return Unauthorized();
        if (!int.TryParse(config["Paymob:IntegrationId"], out var expectedIntegration) || !int.TryParse(Property(obj, "integration_id"), out var receivedIntegration) || receivedIntegration != expectedIntegration) return BadRequest();
        var attempt = await db.DonationPaymentAttempts.Include(x => x.Donation).SingleOrDefaultAsync(x => x.Provider == "PaymobSandbox" && x.ProviderOrderReference == orderId, ct);
        if (attempt is null) return NotFound();
        if (!long.TryParse(Property(obj, "amount_cents"), out var cents) || cents != checked((long)(attempt.Donation.Amount * 100m)) || Property(obj, "currency") != "EGP") return BadRequest();
        if (attempt.ProviderTransactionReference is not null)
        {
            if (attempt.ProviderTransactionReference == txId) return Ok(new { processed = true, duplicate = true });
            return Conflict();
        }
        if (await db.DonationPaymentAttempts.AnyAsync(x => x.ProviderTransactionReference == txId, ct)) return Conflict();
        var success = bool.TryParse(Property(obj, "success"), out var succeeded) && succeeded;
        var pending = bool.TryParse(Property(obj, "pending"), out var isPending) && isPending;
        if (pending) return Ok(new { processed = false, pending = true });
        attempt.ProviderTransactionReference = txId;
        attempt.PaymentStatus = success ? PaymentAttemptStatus.Succeeded : PaymentAttemptStatus.Failed;
        attempt.UpdatedAt = DateTimeOffset.UtcNow;
        // Sandbox payment result never confirms the business Donation. Production confirmation is not defined.
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            var persisted = await db.DonationPaymentAttempts.AsNoTracking().SingleOrDefaultAsync(x => x.PaymentAttemptId == attempt.PaymentAttemptId, ct);
            if (persisted?.ProviderTransactionReference == txId) return Ok(new { processed = true, duplicate = true });
            return Conflict();
        }
        db.AuditLogs.Add(new AuditLog { UserId = attempt.Donation.DonorId, Action = "SandboxPaymentAttemptUpdated", EntityName = "DonationPaymentAttempt", EntityId = attempt.PaymentAttemptId.ToString(), Timestamp = DateTimeOffset.UtcNow, Details = "Development Paymob Sandbox callback validated and processed." });
        await db.SaveChangesAsync(ct);
        return Ok(new { processed = true, paymentStatus = attempt.PaymentStatus.ToString(), donationStatus = attempt.Donation.Status.ToString() });
    }

    private string ComputeHmac(JsonElement obj, string orderId)
    {
        var values = new List<string>(HmacKeys.Length);
        foreach (var key in HmacKeys)
        {
            if (key == "order.id") { values.Add(orderId); continue; }
            var value = Property(obj, key);
            if (value is null) throw new InvalidDataException("Paymob callback is missing a signed transaction field.");
            values.Add(value);
        }
        using var sha = new HMACSHA512(Encoding.UTF8.GetBytes(config["Paymob:HmacSecret"]!));
        return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Concat(values)))).ToLowerInvariant();
    }
    private static string? Property(JsonElement obj, string name)
    {
        var value = obj;
        foreach (var segment in name.Split('.'))
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(segment, out value)) return null;
        }
        return value.ValueKind switch { JsonValueKind.String => value.GetString(), JsonValueKind.True => "true", JsonValueKind.False => "false", JsonValueKind.Null => null, _ => value.ToString() };
    }
}

[ApiController, Route("api/dev/donation-status"), Authorize(Roles = ApplicationRoles.Donor)]
public sealed class DevelopmentDonationStatusController(ApplicationDbContext db, IWebHostEnvironment env, UserManager<ApplicationUser> users, DevelopmentDonationTestSecretVault vault) : ControllerBase
{
    [HttpGet("available")]
    public IActionResult Available() => env.IsDevelopment() ? Ok(new { available = true }) : NotFound();

    [HttpPost("{donationId:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Set(int donationId, [FromBody] DonationStatusRequest request, [FromHeader(Name = "X-Rafeeq-Local-Test-Secret")] string? secret, CancellationToken ct)
    {
        if (!env.IsDevelopment()) return NotFound(); var expected = vault.Read();
        if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(secret) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(secret))) return Unauthorized();
        var donation = await db.Donations.SingleOrDefaultAsync(x => x.DonationId == donationId && x.DonorId == users.GetUserId(User), ct); if (donation is null) return NotFound();
        donation.Status = request.Status; await db.SaveChangesAsync(ct);
        db.AuditLogs.Add(new AuditLog { UserId = donation.DonorId, Action = "DevelopmentDonationStatusChanged", EntityName = "Donation", EntityId = donation.DonationId.ToString(), Timestamp = DateTimeOffset.UtcNow, Details = $"Development-only donation status test set status to {donation.Status}." });
        await db.SaveChangesAsync(ct); return Ok(new { donation.DonationId, donation.Status });
    }
}
public sealed record DonationStatusRequest(DonationStatus Status);
