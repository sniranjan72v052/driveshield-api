using System.Text.RegularExpressions;
using DriveShield.Api.Domain;

namespace DriveShield.Api.Application;

/// <summary>Checks and cleans the business details a provider types, then copies them onto the profile.</summary>
public static class ProviderDetailsRules
{
    /// <summary>States and union territories of India, as shown in the state dropdown.</summary>
    public static readonly string[] States =
    [
        "Andhra Pradesh", "Arunachal Pradesh", "Assam", "Bihar", "Chhattisgarh", "Goa", "Gujarat", "Haryana",
        "Himachal Pradesh", "Jharkhand", "Karnataka", "Kerala", "Madhya Pradesh", "Maharashtra", "Manipur", "Meghalaya",
        "Mizoram", "Nagaland", "Odisha", "Punjab", "Rajasthan", "Sikkim", "Tamil Nadu", "Telangana", "Tripura",
        "Uttar Pradesh", "Uttarakhand", "West Bengal",
        "Andaman and Nicobar Islands", "Chandigarh", "Dadra and Nagar Haveli and Daman and Diu", "Delhi",
        "Jammu and Kashmir", "Ladakh", "Lakshadweep", "Puducherry"
    ];

    private static readonly Regex Pin = new(@"^[1-9][0-9]{5}$", RegexOptions.CultureInvariant);
    private static readonly Regex Pan = new(@"^[A-Z]{5}[0-9]{4}[A-Z]$", RegexOptions.CultureInvariant);
    private static readonly Regex Ifsc = new(@"^[A-Z]{4}0[A-Z0-9]{6}$", RegexOptions.CultureInvariant);
    private static readonly Regex Account = new(@"^[0-9]{9,18}$", RegexOptions.CultureInvariant);
    private static readonly Regex Email = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant);

    /// <summary>
    /// What a new provider must give before they can register: licence or GST, address, city, state, pin code, manager name and
    /// email, PAN and bank details. TDS, zone, paint discounts and IMD code stay optional (they are usually agreed with the admin).
    /// </summary>
    public static string? MissingForRegistration(ProviderProfile p)
    {
        var missing = new List<string>();
        void Need(string? v, string label) { if (string.IsNullOrWhiteSpace(v)) missing.Add(label); }
        Need(p.LicenseNumber, "Licence or GST No");
        Need(p.Address, "Address");
        Need(p.City, "City");
        Need(p.State, "State");
        Need(p.PinCode, "Pin code");
        Need(p.ManagerName, "Manager name");
        Need(p.ManagerEmail, "Manager email");
        Need(p.PanNumber, "PAN number");
        Need(p.BankAccountNumber, "Bank account number");
        Need(p.IfscCode, "IFSC code");
        return missing.Count == 0 ? null : "Please fill in: " + string.Join(", ", missing) + ".";
    }

    /// <summary>Returns an error message, or null after the details were copied onto the profile (the caller saves).</summary>
    public static string? Apply(ProviderProfile p, ProviderDetails d)
    {
        string? error = null;

        string? Text(string? v, int max, string label)
        {
            var t = v?.Trim();
            if (string.IsNullOrEmpty(t)) return null;
            if (t.Length > max) { error ??= $"{label} is too long (max {max} characters)."; return null; }
            return t;
        }

        string? Pattern(string? v, Regex re, string label, string hint, bool upper)
        {
            var t = v?.Replace(" ", "").Trim();
            if (string.IsNullOrEmpty(t)) return null;
            if (upper) t = t.ToUpperInvariant();
            if (!re.IsMatch(t)) { error ??= $"{label} is not valid. {hint}"; return null; }
            return t;
        }

        decimal? Percent(decimal? v, string label)
        {
            if (v is null) return null;
            if (v < 0 || v > 100) { error ??= $"{label} must be between 0 and 100."; return null; }
            return Math.Round(v.Value, 2);
        }

        var license = Text(d.LicenseNumber, 100, "Licence or GST No");
        var address = Text(d.Address, 300, "Address");
        var city = Text(d.City, 100, "City");
        var state = Text(d.State, 100, "State");
        if (state is not null)
        {
            var match = States.FirstOrDefault(s => s.Equals(state, StringComparison.OrdinalIgnoreCase));
            if (match is null) error ??= "Choose a state from the list.";
            state = match;
        }
        var pin = Pattern(d.PinCode, Pin, "Pin code", "It has 6 digits.", false);
        var manager = Text(d.ManagerName, 100, "Manager name");
        var managerEmail = Text(d.ManagerEmail, 254, "Manager email")?.ToLowerInvariant();
        if (managerEmail is not null && !Email.IsMatch(managerEmail)) error ??= "Manager email is not valid.";
        var pan = Pattern(d.PanNumber, Pan, "PAN number", "It looks like ABCDE1234F.", true);
        var account = Pattern(d.BankAccountNumber, Account, "Bank account number", "It has 9 to 18 digits.", false);
        var ifsc = Pattern(d.IfscCode, Ifsc, "IFSC code", "It looks like HDFC0001234.", true);
        var tds = Percent(d.TdsPercentage, "TDS percentage");
        var zone = Text(d.Zone, 50, "Zone");
        var paint = Percent(d.PaintDiscount, "Paint discount");
        var paintOem = Percent(d.PaintDiscountOem, "Paint discount OEM");
        var imd = Text(d.ImdCode, 30, "IMD code");

        if (error is not null) return error;

        p.LicenseNumber = license;
        p.Address = address;
        p.City = city;
        p.State = state;
        p.PinCode = pin;
        p.ManagerName = manager;
        p.ManagerEmail = managerEmail;
        p.PanNumber = pan;
        p.BankAccountNumber = account;
        p.IfscCode = ifsc;
        p.TdsPercentage = tds;
        p.Zone = zone;
        p.PaintDiscount = paint;
        p.PaintDiscountOem = paintOem;
        p.ImdCode = imd;
        return null;
    }
}
