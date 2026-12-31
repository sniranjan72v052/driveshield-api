using System.Text.RegularExpressions;

namespace DriveShield.Api.Domain;

/// <summary>Customers pay a registration fee and add a vehicle before they can ask for help.</summary>
/// <summary>
/// None: has not started. PaymentDue: details and vehicles are saved, the fee is not paid yet.
/// Pending: paid, waiting for an admin to confirm (only when payment verification is required). Registered: done.
/// </summary>
public enum RegistrationStatus { None, PaymentDue, Pending, Registered }

public enum PaymentPurpose { CustomerRegistration, ProviderRegistration }

/// <summary>Submitted: the person gave a payment reference. Verified/Rejected: an admin checked it against the bank account.</summary>
public enum PaymentStatus { Submitted, Verified, Rejected }

public enum UserRole { Customer, Provider, Admin, SuperAdmin }

public static class UserRoleExtensions
{
    /// <summary>Admins and super admins both run the service. Only super admins manage the admin list.</summary>
    public static bool IsStaff(this UserRole role) => role is UserRole.Admin or UserRole.SuperAdmin;
}

/// <summary>The four incident types from the flow diagram.</summary>
public enum IncidentType { Accident, Breakdown, NaturalCalamity, WrongParking }

/// <summary>The service branches from the flow diagram.</summary>
public enum ServiceCategory
{
    InsuranceClaimHelp,
    TowingOnSite,
    RoadsideAssistance,
    LegalSupport,
    WorkshopGuidance,
    EvVehicleAdvice,
    WarrantyAssistance
}

public enum ProviderApprovalStatus { Pending, Approved, Rejected, Suspended }

/// <summary>The progress steps the customer sees.</summary>
public enum CaseStatus
{
    Reported,
    Assessed,
    ProviderMatched,
    ProviderAccepted,
    EnRoute,
    InProgress,
    Resolved,
    Reviewed,
    Cancelled,
    Escalated
}

public enum OfferStatus { Offered, Accepted, Declined, Expired, Withdrawn }

/// <summary>Who is performing a status change. System = automated (matching, expiry, review).</summary>
public enum Actor { Customer, Provider, Admin, System }

public static class EnumText
{
    /// <summary>"TowingOnSite" -> "Towing On Site"</summary>
    public static string Humanize<T>(this T value) where T : struct, Enum =>
        Regex.Replace(value.ToString(), "(?<!^)([A-Z])", " $1");
}
