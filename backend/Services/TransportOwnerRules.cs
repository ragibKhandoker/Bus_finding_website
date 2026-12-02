using System.Text.RegularExpressions;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// The checks a bus owner application must pass, as pure functions so they can be tested without a database. Each
// returns the cleaned values, or a message for the person filling in the form. Phone, NID, password and document
// checks are the same ones the driver registration uses.
public static partial class TransportOwnerRules
{
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailFormat();

    // Registration and trade licence numbers: letters, digits and '/', 3 to 40 characters once spaces and dashes are
    // removed (Bangladesh trade licences are often written like "TRAD/DNCC/012345/2024").
    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9/]{1,38}[A-Z0-9]$")]
    private static partial Regex NumberFormat();

    public static string? NormalizeEmail(string? value)
    {
        var email = value?.Trim().ToLowerInvariant() ?? "";
        return email.Length is > 0 and <= 255 && EmailFormat().IsMatch(email) ? email : null;
    }

    // Upper case without spaces or dashes; null when empty.
    public static string? NormalizeNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        var number = SensitiveDataProtector.Normalize(value);
        return number.Length == 0 ? null : number;
    }

    public record Organization(string Name, string Type, string? RegistrationNumber, string? TradeLicenseNumber, string OfficeAddress,
        string Phone, string Email);

    public static (Organization? Value, string? Problem) CheckOrganization(BusOwnerRegistrationRequest r)
    {
        var name = r.OrganizationName?.Trim() ?? "";
        if (name.Length < 2)
        {
            return (null, "Enter the organisation name.");
        }
        if (name.Length > 150)
        {
            return (null, "Organisation name must be at most 150 characters.");
        }
        if (DriverRules.Match(TransportOrganizationTypes.All, r.OrganizationType) is not { } type)
        {
            return (null, "Choose the organisation type: Individual Bus Owner, Transport Company or Bus Owners' Association.");
        }
        var registration = NormalizeNumber(r.RegistrationNumber);
        if (registration is not null && !NumberFormat().IsMatch(registration))
        {
            return (null, "Enter the organisation registration number as printed (3 to 40 letters and digits), or leave it empty.");
        }
        var tradeLicense = NormalizeNumber(r.TradeLicenseNumber);
        if (tradeLicense is null && TransportOrganizationTypes.NeedsTradeLicense(type))
        {
            return (null, "A transport company or owners' association must enter its trade licence number.");
        }
        if (tradeLicense is not null && !NumberFormat().IsMatch(tradeLicense))
        {
            return (null, "Enter the trade licence number as printed (3 to 40 letters and digits).");
        }
        var address = r.OfficeAddress?.Trim() ?? "";
        if (address.Length < 5)
        {
            return (null, "Enter the office address (at least 5 characters).");
        }
        if (DriverRules.NormalizePhone(r.OrganizationPhone) is not { } phone)
        {
            return (null, "Enter a valid organisation phone number (Bangladesh mobile, like 01712-345678).");
        }
        if (NormalizeEmail(r.OrganizationEmail) is not { } email)
        {
            return (null, "Enter a valid organisation email address.");
        }
        return (new Organization(name, type, registration, tradeLicense, address, phone, email), null);
    }

    public record Representative(string Name, string Phone, string Email, string Designation, string Nid);

    public static (Representative? Value, string? Problem) CheckRepresentative(BusOwnerRegistrationRequest r, string nidPattern)
    {
        var name = r.RepresentativeName?.Trim() ?? "";
        if (name.Length is < 2 or > 100)
        {
            return (null, "Enter the representative's full name (2 to 100 characters).");
        }
        if (DriverRules.NormalizePhone(r.RepresentativePhone) is not { } phone)
        {
            return (null, "Enter a valid representative phone number (Bangladesh mobile, like 01712-345678).");
        }
        if (NormalizeEmail(r.RepresentativeEmail) is not { } email)
        {
            return (null, "Enter a valid representative email address.");
        }
        var designation = r.RepresentativeDesignation?.Trim() ?? "";
        if (designation.Length is < 2 or > 100)
        {
            return (null, "Enter the representative's designation, like Owner, Managing Director or Secretary.");
        }
        var nid = SensitiveDataProtector.Normalize(r.NidNumber ?? "");
        if (nid.Length == 0)
        {
            return (null, "Enter the representative's NID number.");
        }
        if (!Regex.IsMatch(nid, nidPattern, RegexOptions.None, TimeSpan.FromMilliseconds(200)))
        {
            return (null, "Enter a valid NID number (10, 13 or 17 digits).");
        }
        return (new Representative(name, phone, email, designation, nid), null);
    }

    // Which documents must be present: the representative's ID always, the trade licence when a trade licence
    // number is given, the registration certificate when a registration number is given. The logo is optional.
    public static string[] RequiredDocuments(Organization organization)
    {
        var required = new List<string>(TransportOwnerDocumentTypes.AlwaysRequired);
        if (organization.TradeLicenseNumber is not null)
        {
            required.Add(TransportOwnerDocumentTypes.TradeLicense);
        }
        if (organization.RegistrationNumber is not null)
        {
            required.Add(TransportOwnerDocumentTypes.RegistrationCertificate);
        }
        return [.. required];
    }

    // The decoded documents, after checking each one is a real JPEG, PNG or WebP image within the size limit.
    public static (List<(string Type, DecodedImage Image)>? Value, string? Problem) CheckDocuments(
        Dictionary<string, string>? documents, IReadOnlyCollection<string> required, int maxBytes)
    {
        var given = documents ?? [];
        if (given.Keys.Any(k => !TransportOwnerDocumentTypes.All.Contains(k)))
        {
            return (null, "Unknown document type.");
        }
        foreach (var type in required)
        {
            if (!given.TryGetValue(type, out var data) || string.IsNullOrWhiteSpace(data))
            {
                return (null, $"Upload the {Label(type)}.");
            }
        }
        var result = new List<(string, DecodedImage)>();
        foreach (var (type, data) in given)
        {
            if (string.IsNullOrWhiteSpace(data))
            {
                continue;
            }
            try
            {
                result.Add((type, ImageStorageService.Decode(data, maxBytes)));
            }
            catch (ArgumentException ex)
            {
                var label = Label(type);
                return (null, $"{char.ToUpperInvariant(label[0])}{label[1..]}: {ex.Message}");
            }
        }
        return (result, null);
    }

    public static string Label(string type) => type switch
    {
        TransportOwnerDocumentTypes.TradeLicense => "trade licence document",
        TransportOwnerDocumentTypes.RegistrationCertificate => "organisation registration certificate",
        TransportOwnerDocumentTypes.RepresentativeId => "representative's identification document",
        TransportOwnerDocumentTypes.Logo => "organisation logo",
        _ => type,
    };
}
