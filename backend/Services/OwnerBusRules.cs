using System.Text.RegularExpressions;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// The checks a bus must pass, as pure functions so they can be tested without a database. Each returns the cleaned
// values, or a message for the owner filling in the form.
public static partial class OwnerBusRules
{
    public const int MaxCapacity = 150;
    public const int FirstYear = 1970;
    // The bus description is short (the form counts down to it too).
    public const int MaxDescription = 260;

    // English or Bangla plates ("Dhaka Metro-Ba 11-1234", "ঢাকা মেট্রো-ব ১১-১২৩৪"): letters, digits, spaces, '-', '/', '.'.
    // The two \u characters are the invisible joiners Bangla keyboards write inside a word.
    [GeneratedRegex(@"^[\p{L}\p{M}\p{Nd}‌‍ /.\-]+$")]
    private static partial Regex RegistrationFormat();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // The plate without separators, in upper case, with Bangla digits as ordinary ones.
    public static string RegistrationKey(string? value) => string.Concat((value ?? "")
        .Where(c => char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark
            or System.Globalization.UnicodeCategory.SpacingCombiningMark)
        .Select(c => char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : char.ToUpperInvariant(c)));

    public record Details(string RegistrationNumber, string RegistrationKey, string Model, int Capacity, string BusType, string Status,
        int? ManufacturingYear, string? Description);

    public static (Details? Value, string? Problem) Check(OwnerBusRequest r, int currentYear)
    {
        var registration = Spaces().Replace(r.RegistrationNumber?.Trim() ?? "", " ");
        if (registration.Length == 0)
        {
            return (null, "Enter the bus registration number.");
        }
        var key = RegistrationKey(registration);
        if (registration.Length > 40 || key.Length < 4 || !RegistrationFormat().IsMatch(registration) || !key.Any(char.IsDigit))
        {
            return (null, "Enter the registration number as on the number plate, like Dhaka Metro-Ba 11-1234.");
        }
        var model = r.Model?.Trim() ?? "";
        if (model.Length is < 2 or > 100)
        {
            return (null, "Enter the bus model (2 to 100 characters).");
        }
        if (r.Capacity is not (>= 1 and <= MaxCapacity))
        {
            return (null, $"Capacity must be a whole number of seats from 1 to {MaxCapacity}.");
        }
        if (DriverRules.Match(OwnerBusTypes.All, r.BusType) is not { } type)
        {
            return (null, "Choose the bus type: AC or Non-AC.");
        }
        if (DriverRules.Match(OwnerBusStatus.All, r.Status) is not { } status)
        {
            return (null, "Choose the status: Active or Inactive.");
        }
        if (r.ManufacturingYear is { } year && (year < FirstYear || year > currentYear + 1))
        {
            return (null, $"Manufacturing year must be between {FirstYear} and {currentYear + 1}.");
        }
        var description = r.Description?.Trim();
        if (description?.Length > MaxDescription)
        {
            return (null, $"Description must be at most {MaxDescription} characters.");
        }
        return (new Details(registration, key, model, r.Capacity.Value, type, status, r.ManufacturingYear,
            string.IsNullOrEmpty(description) ? null : description), null);
    }

    // The photo: needed for a new bus, optional when editing.
    public static (DecodedImage? Value, string? Problem) CheckImage(string? data, bool required, int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(data))
        {
            return (null, required ? "Upload a photo of the bus." : null);
        }
        try
        {
            return (ImageStorageService.Decode(data, maxBytes), null);
        }
        catch (ArgumentException ex)
        {
            return (null, $"Bus photo: {ex.Message}");
        }
    }

    public static (List<(string Type, DecodedImage Image)>? Value, string? Problem) CheckDocuments(Dictionary<string, string>? documents,
        IEnumerable<string> required, int maxBytes)
    {
        var given = (documents ?? []).Where(d => !string.IsNullOrWhiteSpace(d.Value)).ToDictionary();
        if (given.Keys.Any(k => !OwnerBusDocumentTypes.All.Contains(k)))
        {
            return (null, "Unknown document type.");
        }
        if (required.FirstOrDefault(type => !given.ContainsKey(type)) is { } missing)
        {
            return (null, $"Upload the {Label(missing)}.");
        }
        var result = new List<(string, DecodedImage)>();
        foreach (var (type, data) in given)
        {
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
        OwnerBusDocumentTypes.RegistrationCertificate => "registration certificate",
        OwnerBusDocumentTypes.FitnessCertificate => "fitness certificate",
        OwnerBusDocumentTypes.RoutePermit => "route permit",
        _ => "other document",
    };
}
