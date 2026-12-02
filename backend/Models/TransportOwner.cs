using System.ComponentModel.DataAnnotations;

namespace SmartCommute.Server.Models;

// Bus owner / transport owner registration. A bus owner is an ordinary User with the "bus_owner" role plus one
// TransportOwner row holding the organisation and its authorised representative. The application starts PENDING;
// only an admin approves or rejects it, and every step is written to transport_owner_verification_history.
// Only an APPROVED owner may use restricted bus owner features (see BusOwnerPolicies.Approved).

public static class TransportOwnerStatus
{
    public const string Pending = "PENDING";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";

    public static readonly string[] All = [Pending, Approved, Rejected];

    // An admin decides once, on a pending application.
    public static bool AdminCanMove(string from, string to) => from == Pending && to is Approved or Rejected;
}

public static class TransportOrganizationTypes
{
    public const string Individual = "Individual Bus Owner";
    public const string Company = "Transport Company";
    public const string Association = "Bus Owners' Association";

    public static readonly string[] All = [Individual, Company, Association];

    // A company or association must give its trade licence number; an individual owner may not have one.
    public static bool NeedsTradeLicense(string type) => type is Company or Association;
}

public static class TransportOwnerDocumentTypes
{
    public const string TradeLicense = "trade_license";
    public const string RegistrationCertificate = "registration_certificate";
    public const string RepresentativeId = "representative_id";
    public const string Logo = "organization_logo";

    public static readonly string[] All = [TradeLicense, RegistrationCertificate, RepresentativeId, Logo];

    // The representative's ID is always needed. The trade licence and registration certificate are needed when the
    // matching number is given (see TransportOwnerRules.CheckDocuments).
    public static readonly string[] AlwaysRequired = [RepresentativeId];
}

public class TransportOwner
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public User? User { get; set; }

    // ---- Organisation ----

    [MaxLength(150)]
    public string OrganizationName { get; set; } = "";

    [MaxLength(40)]
    public string OrganizationType { get; set; } = "";

    // Stored normalised (upper case, no spaces or dashes) so the same number cannot be registered twice in a
    // different spelling. Null when the organisation has none.
    [MaxLength(40)]
    public string? RegistrationNumber { get; set; }

    [MaxLength(40)]
    public string? TradeLicenseNumber { get; set; }

    [MaxLength(300)]
    public string OfficeAddress { get; set; } = "";

    [MaxLength(20)]
    public string OrganizationPhone { get; set; } = "";

    [MaxLength(255)]
    public string OrganizationEmail { get; set; } = "";

    // ---- Authorised representative ----

    [MaxLength(100)]
    public string RepresentativeName { get; set; } = "";

    [MaxLength(20)]
    public string RepresentativePhone { get; set; } = "";

    [MaxLength(255)]
    public string RepresentativeEmail { get; set; } = "";

    [MaxLength(100)]
    public string RepresentativeDesignation { get; set; } = "";

    // The NID is encrypted at rest (SensitiveDataProtector), with a keyed hash for the duplicate check and the last
    // four digits for the masked display. The full number is never sent back by any API.
    [MaxLength(300)]
    public string NidNumberEncrypted { get; set; } = "";

    [MaxLength(64)]
    public string NidNumberHash { get; set; } = "";

    [MaxLength(4)]
    public string NidNumberLast4 { get; set; } = "";

    // ---- Verification ----

    [MaxLength(20)]
    public string VerificationStatus { get; set; } = TransportOwnerStatus.Pending;

    [MaxLength(1000)]
    public string? RejectionReason { get; set; }

    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedById { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Two admins deciding on the same application at once cannot both be saved.
    public uint Version { get; set; }

    public List<TransportOwnerDocument> Documents { get; set; } = [];
    public List<TransportOwnerVerificationHistory> History { get; set; } = [];

    public string ApplicationCode => $"BOW-{Id.ToString("N")[..8].ToUpperInvariant()}";
}

// A submitted document. The file is in private storage (never under wwwroot) with a random name and is only served
// through the API: to admins, and to the owner who uploaded it.
public class TransportOwnerDocument
{
    public Guid Id { get; set; }
    public Guid TransportOwnerId { get; set; }
    public TransportOwner? TransportOwner { get; set; }

    [MaxLength(30)]
    public string DocumentType { get; set; } = "";

    [MaxLength(100)]
    public string PrivateStorageKey { get; set; } = "";

    [MaxLength(30)]
    public string ContentType { get; set; } = "";

    public long FileSize { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

// Every step of an application: the submission and the admin's decision.
public class TransportOwnerVerificationHistory
{
    public Guid Id { get; set; }
    public Guid TransportOwnerId { get; set; }
    public TransportOwner? TransportOwner { get; set; }

    // The admin who decided; null for the owner's own submission.
    public Guid? AdminId { get; set; }
    public User? Admin { get; set; }

    [MaxLength(20)]
    public string? PreviousStatus { get; set; }

    [MaxLength(20)]
    public string NewStatus { get; set; } = "";

    [MaxLength(1000)]
    public string? Reason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
