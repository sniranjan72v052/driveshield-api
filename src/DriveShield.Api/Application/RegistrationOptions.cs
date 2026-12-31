using System.Globalization;
using System.Text.RegularExpressions;

namespace DriveShield.Api.Application;

/// <summary>
/// The "Registration" section of the settings: where registration fees are paid (a UPI ID shown as a QR code) and how much.
/// Read straight from configuration, so no extra line is needed in Program.cs.
/// </summary>
public class RegistrationOptions
{
    /// <summary>Your UPI ID (VPA), for example yourshop@okaxis. Empty means payments are not set up.</summary>
    public string UpiId { get; set; } = "";
    /// <summary>The name the payer sees in their UPI app.</summary>
    public string PayeeName { get; set; } = "DriveShield";
    /// <summary>Customers pay this for each vehicle they register (500 means Rs 500 per vehicle).</summary>
    public decimal CustomerFeePerVehicle { get; set; }
    public decimal ProviderFee { get; set; }
    public string Currency { get; set; } = "INR";
    /// <summary>
    /// True (default): a customer can ask for help only after an admin verifies their payment.
    /// False: a customer becomes a registered user as soon as they submit the payment reference (admins can still reject it later).
    /// </summary>
    public bool RequirePaymentVerification { get; set; } = true;

    public static RegistrationOptions From(IConfiguration config) =>
        config.GetSection("Registration").Get<RegistrationOptions>() ?? new RegistrationOptions();

    private bool HasUpi => !string.IsNullOrWhiteSpace(UpiId);
    public bool CustomerPaymentsConfigured => HasUpi && CustomerFeePerVehicle > 0;
    public bool ProviderPaymentsConfigured => HasUpi && ProviderFee > 0;

    /// <summary>The text inside the QR code. UPI apps read it as a payment request for this amount.</summary>
    public string UpiUri(decimal amount, string note) =>
        "upi://pay?pa=" + Uri.EscapeDataString(UpiId.Trim()) +
        "&pn=" + Uri.EscapeDataString(PayeeName) +
        "&am=" + amount.ToString("0.00", CultureInfo.InvariantCulture) +
        "&cu=" + Uri.EscapeDataString(Currency) +
        "&tn=" + Uri.EscapeDataString(note);
}

public static partial class PaymentRules
{
    [GeneratedRegex(@"^[A-Z0-9]{8,30}$")]
    private static partial Regex ReferenceShape();

    /// <summary>The UPI reference the payer copies from their app, upper-cased. Null when it cannot be one.</summary>
    public static string? CleanReference(string? raw)
    {
        var t = Regex.Replace(raw ?? "", @"[\s\-]", "").ToUpperInvariant();
        return ReferenceShape().IsMatch(t) ? t : null;
    }

    public const string BadReference = "Enter the payment reference (UTR) from your UPI app: 8 to 30 letters or digits.";
}
