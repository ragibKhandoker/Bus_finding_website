using System.ComponentModel.DataAnnotations;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Server.ViewModels;

// A bus owner application: the organisation, the representative and the documents (as data URLs). Sent on its own
// by an owner who already has an account (made with the basic sign-up form). The role, the status and the user id
// are never read from it.
public class BusOwnerCompletionRequest
{
    // A. Organisation
    [StringLength(150)] public string? OrganizationName { get; set; }
    [StringLength(40)] public string? OrganizationType { get; set; }
    [StringLength(40)] public string? RegistrationNumber { get; set; }
    [StringLength(40)] public string? TradeLicenseNumber { get; set; }
    [StringLength(300)] public string? OfficeAddress { get; set; }
    [StringLength(30)] public string? OrganizationPhone { get; set; }
    [StringLength(255)] public string? OrganizationEmail { get; set; }

    // B. Authorised representative
    [StringLength(100)] public string? RepresentativeName { get; set; }
    [StringLength(30)] public string? RepresentativePhone { get; set; }
    [StringLength(255)] public string? RepresentativeEmail { get; set; }
    [StringLength(100)] public string? RepresentativeDesignation { get; set; }
    [StringLength(30)] public string? NidNumber { get; set; }

    // C. Documents: type → data URL (TransportOwnerDocumentTypes).
    public Dictionary<string, string>? Documents { get; set; }

    public bool ConfirmAccuracy { get; set; }
    public bool AcceptTerms { get; set; }
}

// The application and a new account in one request.
public class BusOwnerRegistrationRequest : BusOwnerCompletionRequest
{
    // D. Account: the same sign-in fields and password rules as every other account.
    [Required(ErrorMessage = "Please enter your email address.")]
    [StringLength(255, ErrorMessage = "Email must be at most 255 characters.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    [RegularExpression(@"^\s*[^@\s]+@[^@\s]+\.[^@\s]+\s*$", ErrorMessage = "Please enter a valid email address.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Please choose a password.")]
    [StringLength(128, ErrorMessage = "Password is too long.")]
    public string Password { get; set; } = "";

    public string? ConfirmPassword { get; set; }
}

public class BusOwnerRejectRequest
{
    [StringLength(1000, ErrorMessage = "Keep the reason under 1000 characters.")]
    public string? Reason { get; set; }
}

public record BusOwnerDocumentViewModel(string Type, string ContentType, long FileSize, DateTime UploadedAt, string Url);

public record BusOwnerHistoryViewModel(Guid Id, string? PreviousStatus, string NewStatus, string? Reason, DateTime CreatedAt, bool ByAdmin, string? AdminName);

// What the owner sees about their own application. Never includes the NID or document links of other owners.
public record BusOwnerStatusViewModel(
    bool Registered, Guid? Id, string? ApplicationCode, string? OrganizationName, string? OrganizationType, string? VerificationStatus,
    string? RejectionReason, DateTime? SubmittedAt, DateTime? ReviewedAt, string NextStep, bool CanUseOwnerArea, string[] Documents)
{
    public static readonly BusOwnerStatusViewModel NotRegistered = new(false, null, null, null, null, null, null, null, null,
        "Your profile is not complete yet. Add your organisation details and documents so an administrator can verify you.", false, []);

    public static BusOwnerStatusViewModel From(TransportOwner o) => new(true, o.Id, o.ApplicationCode, o.OrganizationName, o.OrganizationType,
        o.VerificationStatus, o.VerificationStatus == TransportOwnerStatus.Rejected ? o.RejectionReason : null, o.SubmittedAt, o.ReviewedAt,
        o.VerificationStatus switch
        {
            TransportOwnerStatus.Approved => "Your organisation is verified. You can use the bus owner area.",
            TransportOwnerStatus.Rejected => "Your application was not approved. Read the administrator's reason below, then contact support if you need help.",
            _ => "An administrator will check your organisation details and documents. You will get a notification when they decide.",
        },
        o.VerificationStatus == TransportOwnerStatus.Approved,
        o.Documents.Select(d => d.DocumentType).OrderBy(t => Array.IndexOf(TransportOwnerDocumentTypes.All, t)).ToArray());
}

// One row of the admin's list.
public record BusOwnerRowViewModel(Guid UserId, string ApplicationCode, string OrganizationName, string OrganizationType, string RepresentativeName,
    string Email, string VerificationStatus, DateTime SubmittedAt, DateTime? ReviewedAt)
{
    public static BusOwnerRowViewModel From(TransportOwner o) => new(o.UserId, o.ApplicationCode, o.OrganizationName, o.OrganizationType,
        o.RepresentativeName, o.User?.Email ?? "", o.VerificationStatus, o.SubmittedAt, o.ReviewedAt);
}

// The full application. forAdmin adds the document links (admin endpoints); the NID is always masked.
public record BusOwnerApplicationViewModel(
    Guid Id, Guid UserId, string ApplicationCode, string AccountEmail,
    string OrganizationName, string OrganizationType, string? RegistrationNumber, string? TradeLicenseNumber, string OfficeAddress,
    string OrganizationPhone, string OrganizationEmail,
    string RepresentativeName, string RepresentativePhone, string RepresentativeEmail, string RepresentativeDesignation, string NidNumberMasked,
    string VerificationStatus, string? RejectionReason, DateTime SubmittedAt, DateTime? ReviewedAt, string[] AllowedActions,
    List<BusOwnerDocumentViewModel> Documents, List<BusOwnerHistoryViewModel> History)
{
    public static BusOwnerApplicationViewModel From(TransportOwner o, bool forAdmin) => new(
        o.Id, o.UserId, o.ApplicationCode, o.User?.Email ?? "",
        o.OrganizationName, o.OrganizationType, o.RegistrationNumber, o.TradeLicenseNumber, o.OfficeAddress, o.OrganizationPhone, o.OrganizationEmail,
        o.RepresentativeName, o.RepresentativePhone, o.RepresentativeEmail, o.RepresentativeDesignation, SensitiveDataProtector.Mask(o.NidNumberLast4),
        o.VerificationStatus, o.RejectionReason, o.SubmittedAt, o.ReviewedAt,
        forAdmin && o.VerificationStatus == TransportOwnerStatus.Pending ? [TransportOwnerStatus.Approved, TransportOwnerStatus.Rejected] : [],
        o.Documents.OrderBy(d => Array.IndexOf(TransportOwnerDocumentTypes.All, d.DocumentType)).Select(d => new BusOwnerDocumentViewModel(
            d.DocumentType, d.ContentType, d.FileSize, d.UploadedAt,
            forAdmin ? $"/api/admin/bus-owners/{o.UserId}/documents/{d.DocumentType}" : $"/api/bus-owner-registration/documents/{d.DocumentType}")).ToList(),
        o.History.OrderBy(h => h.CreatedAt).Select(h => new BusOwnerHistoryViewModel(h.Id, h.PreviousStatus, h.NewStatus, h.Reason, h.CreatedAt,
            h.AdminId is not null, forAdmin ? h.Admin?.Name : null)).ToList());
}
