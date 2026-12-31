using DriveShield.Api.Application;
using DriveShield.Api.Auth;
using DriveShield.Api.Domain;
using DriveShield.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DriveShield.Api.Endpoints;

/// <summary>
/// Registration payments, for admins to check against the bank account.
///
///   GET  /api/admin/payments?status=&amp;purpose=&amp;search=&amp;take=&amp;skip=
///   POST /api/admin/payments/{id}/verify
///   POST /api/admin/payments/{id}/reject   { note? }
///
/// Verifying a customer's payment completes their registration, so they can ask for help. Verifying a provider's payment approves
/// the provider. Rejecting it sends the customer back to the payment step
/// (their details and saved vehicles are kept). A rejected provider payment keeps the provider pending until they pay again.
/// Approvals still approves or rejects a provider directly, and approving there also verifies their payment.
/// </summary>
public static class AdminPaymentsEndpoints
{
    public record RejectRequest(string? Note);

    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/payments", List);
        g.MapPost("/payments/{id:guid}/verify", Verify);
        g.MapPost("/payments/{id:guid}/reject", Reject);
    }

    private static async Task<AppUser?> StaffAsync(HttpContext http, UserResolver users, CancellationToken ct)
    {
        var user = await users.ResolveAsync(http.User, ct);
        return user.Role.IsStaff() ? user : null;
    }

    private static async Task<IResult> List(
        HttpContext http, UserResolver users, AppDbContext db, string? status, string? purpose, string? search,
        int? take, int? skip, CancellationToken ct)
    {
        if (await StaffAsync(http, users, ct) is null) return Results.StatusCode(StatusCodes.Status403Forbidden);

        var q = db.Payments.AsNoTracking().AsQueryable();
        if (Enum.TryParse<PaymentStatus>(status, true, out var st)) q = q.Where(p => p.Status == st);
        if (Enum.TryParse<PaymentPurpose>(purpose, true, out var pu)) q = q.Where(p => p.Purpose == pu);

        var joined = q.Join(db.Users.AsNoTracking(), p => p.UserId, u => u.Id, (p, u) => new { p, u });
        if (!string.IsNullOrWhiteSpace(search))
        {
            var like = "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            joined = joined.Where(x =>
                EF.Functions.ILike(x.p.Reference, like) ||
                EF.Functions.ILike(x.u.DisplayName, like) ||
                (x.u.Email != null && EF.Functions.ILike(x.u.Email, like)) ||
                (x.u.ContactEmail != null && EF.Functions.ILike(x.u.ContactEmail, like)));
        }

        var total = await joined.CountAsync(ct);
        var items = await joined
            .OrderByDescending(x => x.p.CreatedAt)
            .Skip(Math.Max(0, skip ?? 0))
            .Take(Math.Clamp(take ?? 40, 1, 100))
            .Select(x => new
            {
                x.p.Id,
                x.p.Purpose,
                x.p.Amount,
                x.p.Currency,
                x.p.Reference,
                x.p.Status,
                x.p.Note,
                x.p.CreatedAt,
                x.p.VerifiedAt,
                UserId = x.u.Id,
                x.u.DisplayName,
                Email = x.u.ContactEmail ?? x.u.Email,
                Phone = x.u.Phone ?? x.u.LoginPhone
            })
            .ToListAsync(ct);
        return Results.Ok(new { items, total });
    }

    private static async Task<IResult> Verify(
        Guid id, HttpContext http, UserResolver users, AppDbContext db, CancellationToken ct)
    {
        var admin = await StaffAsync(http, users, ct);
        if (admin is null) return Results.StatusCode(StatusCodes.Status403Forbidden);

        var p = await db.Payments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return Results.NotFound();

        p.Status = PaymentStatus.Verified;
        p.VerifiedBy = admin.Id;
        p.VerifiedAt = DateTimeOffset.UtcNow;

        if (p.Purpose == PaymentPurpose.CustomerRegistration)
        {
            var customer = await db.Users.FirstOrDefaultAsync(u => u.Id == p.UserId, ct);
            if (customer is { RegistrationStatus: RegistrationStatus.Pending }) customer.RegistrationStatus = RegistrationStatus.Registered;
        }
        else
        {
            // A provider is approved once their payment is: they can then go available and receive requests.
            var profile = await db.ProviderProfiles.FirstOrDefaultAsync(x => x.UserId == p.UserId, ct);
            if (profile is { ApprovalStatus: ProviderApprovalStatus.Pending }) profile.ApprovalStatus = ProviderApprovalStatus.Approved;
        }
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Reject(
        Guid id, RejectRequest? req, HttpContext http, UserResolver users, AppDbContext db, CancellationToken ct)
    {
        var admin = await StaffAsync(http, users, ct);
        if (admin is null) return Results.StatusCode(StatusCodes.Status403Forbidden);

        var p = await db.Payments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return Results.NotFound();

        var note = req?.Note?.Trim();
        p.Status = PaymentStatus.Rejected;
        p.Note = string.IsNullOrEmpty(note) ? "We could not find this payment. Please pay again and enter the new reference." : (note.Length > 300 ? note[..300] : note);
        p.VerifiedBy = admin.Id;
        p.VerifiedAt = DateTimeOffset.UtcNow;

        if (p.Purpose == PaymentPurpose.CustomerRegistration)
        {
            var customer = await db.Users.FirstOrDefaultAsync(u => u.Id == p.UserId, ct);
            if (customer is not null) customer.RegistrationStatus = RegistrationStatus.PaymentDue; // details and vehicles are kept: pay again
        }
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
