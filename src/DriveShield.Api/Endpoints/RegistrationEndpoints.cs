using DriveShield.Api.Application;
using DriveShield.Api.Auth;
using DriveShield.Api.Domain;
using DriveShield.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DriveShield.Api.Endpoints;

/// <summary>
/// Registration with a QR payment.
///
///   GET  /api/registration/payment-info      where to pay (UPI QR text) and how much
///   POST /api/registration/customer          { name, email, phone, vehicles[1..10] }   step 1: saves details and vehicles
///   POST /api/registration/customer/payment  { paymentReference }                      step 2: the QR payment
///   GET  /api/providers/me/payment           status of the provider's latest registration payment
///   POST /api/providers/me/payment           { paymentReference }  pay again after a rejected payment
///
/// A customer pays CustomerFeePerVehicle for every vehicle they have registered. Providers register through
/// POST /api/providers/register (which also takes the paymentReference) and an admin approves them.
/// </summary>
public static class RegistrationEndpoints
{
    public static void MapRegistrationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/registration").RequireAuthorization();
        g.MapGet("/payment-info", PaymentInfo);
        g.MapPost("/customer", SaveCustomerDetails);
        g.MapPost("/customer/payment", PayCustomerFee);

        app.MapGet("/api/providers/me/payment", MyProviderPayment).RequireAuthorization();
        app.MapPost("/api/providers/me/payment", ResubmitProviderPayment).RequireAuthorization();
    }

    private static readonly IResult NotSetUp = Results.Json(
        new { error = "Registration payments are not set up yet. Please try again later." },
        statusCode: StatusCodes.Status503ServiceUnavailable);

    private static async Task<IResult> PaymentInfo(HttpContext http, UserResolver users, AppDbContext db, IConfiguration config, CancellationToken ct)
    {
        var o = RegistrationOptions.From(config);
        if (string.IsNullOrWhiteSpace(o.UpiId)) return NotSetUp;

        var user = await users.ResolveAsync(http.User, ct);
        var vehicles = await db.Vehicles.CountAsync(v => v.OwnerId == user.Id, ct);
        var total = o.CustomerFeePerVehicle * vehicles;

        return Results.Ok(new
        {
            upiId = o.UpiId.Trim(),
            payeeName = o.PayeeName,
            currency = o.Currency,
            customerFeePerVehicle = o.CustomerFeePerVehicle,
            vehicleCount = vehicles,
            customerTotal = total,
            customerUri = o.CustomerPaymentsConfigured && vehicles > 0
                ? o.UpiUri(total, $"DriveShield registration {vehicles} vehicle(s)")
                : null,
            providerFee = o.ProviderFee,
            providerUri = o.ProviderPaymentsConfigured ? o.UpiUri(o.ProviderFee, "DriveShield provider registration") : null,
            requirePaymentVerification = o.RequirePaymentVerification
        });
    }

    private static bool LooksLikeEmail(string e) =>
        e.Length <= 254 && System.Text.RegularExpressions.Regex.IsMatch(e, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");

    /// <summary>Step 1: name, email, mobile number and one or more vehicles. Nothing is paid yet.</summary>
    private static async Task<IResult> SaveCustomerDetails(
        CustomerRegistrationRequest req, HttpContext http, UserResolver users, AppDbContext db,
        IConfiguration config, IOptions<AccountOptions> account, CancellationToken ct)
    {
        var options = RegistrationOptions.From(config);
        if (!options.CustomerPaymentsConfigured) return NotSetUp;

        var user = await users.ResolveAsync(http.User, ct);
        if (user.Role != UserRole.Customer)
            return Results.Json(new { error = "Customer registration is for customer accounts." }, statusCode: StatusCodes.Status403Forbidden);
        if (user.RegistrationStatus is RegistrationStatus.Pending or RegistrationStatus.Registered)
            return Results.Conflict(new { error = "You are already registered." });

        var name = AccountService.CleanName(req.Name);
        if (name.Length < 2) return Results.BadRequest(new { error = "Enter your name." });

        var email = (req.Email ?? "").Trim().ToLowerInvariant();
        if (!LooksLikeEmail(email)) return Results.BadRequest(new { error = "Enter a valid email address." });

        var phone = Identifiers.NormalisePhone(req.Phone ?? "", account.Value.DefaultCountryCode);
        if (phone is null) return Results.BadRequest(new { error = "Enter a valid mobile number." });

        // Vehicles: one or more. Ones already saved (for example when this step is repeated) are kept, not duplicated.
        var existing = await db.Vehicles.Where(v => v.OwnerId == user.Id).ToListAsync(ct);
        var drafts = new List<Vehicle>();
        foreach (var vr in req.Vehicles ?? [])
        {
            var vehicle = new Vehicle { OwnerId = user.Id };
            if (VehicleEndpoints.Apply(vr, vehicle) is { } problem) return Results.BadRequest(new { error = problem });
            if (existing.Any(v => v.RegistrationNumber == vehicle.RegistrationNumber) ||
                drafts.Any(v => v.RegistrationNumber == vehicle.RegistrationNumber))
                continue;
            drafts.Add(vehicle);
        }
        if (existing.Count + drafts.Count == 0)
            return Results.BadRequest(new { error = "Add at least one vehicle." });
        if (existing.Count + drafts.Count > VehicleEndpoints.MaxVehicles)
            return Results.BadRequest(new { error = $"You can register up to {VehicleEndpoints.MaxVehicles} vehicles." });

        db.Vehicles.AddRange(drafts);
        user.DisplayName = name;
        user.ContactEmail = email;
        user.Phone = phone;
        user.RegistrationStatus = RegistrationStatus.PaymentDue;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { error = "A vehicle was entered twice. Check the registration numbers." });
        }
        return Results.Ok(await MeEndpoints.BuildMeAsync(db, user, ct));
    }

    /// <summary>Step 2: the QR payment. The amount is the per-vehicle fee times the vehicles saved.</summary>
    private static async Task<IResult> PayCustomerFee(
        PaymentReferenceRequest req, HttpContext http, UserResolver users, AppDbContext db, IConfiguration config, CancellationToken ct)
    {
        var options = RegistrationOptions.From(config);
        if (!options.CustomerPaymentsConfigured) return NotSetUp;

        var user = await users.ResolveAsync(http.User, ct);
        if (user.Role != UserRole.Customer)
            return Results.Json(new { error = "Customer registration is for customer accounts." }, statusCode: StatusCodes.Status403Forbidden);
        if (user.RegistrationStatus is RegistrationStatus.Pending or RegistrationStatus.Registered)
            return Results.Conflict(new { error = "You are already registered." });
        if (user.RegistrationStatus != RegistrationStatus.PaymentDue)
            return Results.BadRequest(new { error = "Fill in your details and add your vehicle first." });

        var reference = PaymentRules.CleanReference(req.PaymentReference);
        if (reference is null) return Results.BadRequest(new { error = PaymentRules.BadReference });

        var vehicles = await db.Vehicles.CountAsync(v => v.OwnerId == user.Id, ct);
        if (vehicles == 0) return Results.BadRequest(new { error = "Add at least one vehicle." });

        if (await db.Payments.AnyAsync(p => p.Reference == reference && p.Status != PaymentStatus.Rejected, ct))
            return Results.Conflict(new { error = "That payment reference has already been used." });

        db.Payments.Add(new Payment
        {
            UserId = user.Id,
            Purpose = PaymentPurpose.CustomerRegistration,
            Amount = options.CustomerFeePerVehicle * vehicles,
            Currency = options.Currency,
            Reference = reference
        });
        user.RegistrationStatus = options.RequirePaymentVerification ? RegistrationStatus.Pending : RegistrationStatus.Registered;
        user.RegisteredAt = DateTimeOffset.UtcNow;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { error = "That payment reference has already been used." });
        }
        return Results.Ok(await MeEndpoints.BuildMeAsync(db, user, ct));
    }

    private static async Task<IResult> MyProviderPayment(HttpContext http, UserResolver users, AppDbContext db, CancellationToken ct)
    {
        var user = await users.ResolveAsync(http.User, ct);
        var p = await db.Payments.AsNoTracking()
            .Where(x => x.UserId == user.Id && x.Purpose == PaymentPurpose.ProviderRegistration)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);
        return Results.Ok(p is null
            ? new { status = (string?)null, reference = (string?)null, amount = (decimal?)null, note = (string?)null }
            : new { status = (string?)p.Status.ToString(), reference = (string?)p.Reference, amount = (decimal?)p.Amount, note = p.Note });
    }

    private static async Task<IResult> ResubmitProviderPayment(
        PaymentReferenceRequest req, HttpContext http, UserResolver users, AppDbContext db, IConfiguration config, CancellationToken ct)
    {
        var options = RegistrationOptions.From(config);
        if (!options.ProviderPaymentsConfigured) return NotSetUp;

        var user = await users.ResolveAsync(http.User, ct);
        if (!await db.ProviderProfiles.AnyAsync(p => p.UserId == user.Id, ct)) return Results.NotFound();

        var reference = PaymentRules.CleanReference(req.PaymentReference);
        if (reference is null) return Results.BadRequest(new { error = PaymentRules.BadReference });

        var latest = await db.Payments.AsNoTracking()
            .Where(x => x.UserId == user.Id && x.Purpose == PaymentPurpose.ProviderRegistration)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => (PaymentStatus?)x.Status)
            .FirstOrDefaultAsync(ct);
        if (latest is PaymentStatus.Submitted or PaymentStatus.Verified)
            return Results.Conflict(new { error = "Your payment is already on file." });

        if (await db.Payments.AnyAsync(p => p.Reference == reference && p.Status != PaymentStatus.Rejected, ct))
            return Results.Conflict(new { error = "That payment reference has already been used." });

        db.Payments.Add(new Payment
        {
            UserId = user.Id,
            Purpose = PaymentPurpose.ProviderRegistration,
            Amount = options.ProviderFee,
            Currency = options.Currency,
            Reference = reference
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { error = "That payment reference has already been used." }); }
        return Results.NoContent();
    }
}
