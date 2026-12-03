using SmartCommute.Server.Models;

namespace SmartCommute.Server.ViewModels;

// The add and edit form. There is no owner field on purpose: the bus always belongs to the signed-in owner.
// Image and Documents are data URLs. When editing, leaving one out keeps the file already stored.
public class OwnerBusRequest
{
    public string? RegistrationNumber { get; set; }
    public string? Model { get; set; }
    public int? Capacity { get; set; }
    public string? BusType { get; set; }
    public string? Status { get; set; }
    public int? ManufacturingYear { get; set; }
    public string? Description { get; set; }
    public string? Image { get; set; }
    public Dictionary<string, string>? Documents { get; set; }

    // Editing only: optional documents to take away.
    public List<string>? RemovedDocuments { get; set; }
}

public record OwnerBusDocumentViewModel(string Type, string Url, string ContentType, long FileSize, DateTime UploadedAt);

public record OwnerBusViewModel(Guid Id, string RegistrationNumber, string Model, int Capacity, string BusType, string Status,
    int? ManufacturingYear, string? Description, string ImageUrl, DateTime CreatedAt, DateTime UpdatedAt,
    IEnumerable<OwnerBusDocumentViewModel> Documents)
{
    // Files are served by the API to the owner only. The version in the address changes with the file, so a page
    // showing a photo loads it again after it is replaced.
    public static OwnerBusViewModel From(OwnerBus b) => new(b.Id, b.RegistrationNumber, b.Model, b.Capacity, b.BusType, b.Status,
        b.ManufacturingYear, b.Description, $"/api/bus-owner/buses/{b.Id}/image?v={b.ImageStorageKey[..Math.Min(8, b.ImageStorageKey.Length)]}",
        b.CreatedAt, b.UpdatedAt,
        b.Documents.OrderBy(d => Array.IndexOf(OwnerBusDocumentTypes.All, d.DocumentType)).Select(d => new OwnerBusDocumentViewModel(
            d.DocumentType, $"/api/bus-owner/buses/{b.Id}/documents/{d.DocumentType}?v={d.PrivateStorageKey[..Math.Min(8, d.PrivateStorageKey.Length)]}",
            d.ContentType, d.FileSize, d.UploadedAt)));
}
