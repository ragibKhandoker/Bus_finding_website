using System.ComponentModel.DataAnnotations;

namespace SmartCommute.Server.Models;

// Bus Owner - Bus Management. An OwnerBus is a vehicle an approved transport owner registered: its plate, seats,
// photo and papers. It is separate from Bus (a public route and its fares) and IndividualBus (a vehicle followed live
// on one of those routes), so adding, changing or removing one never touches routes, bookings or trips.

public static class OwnerBusTypes
{
    public const string Ac = "AC";
    public const string NonAc = "Non-AC";

    public static readonly string[] All = [Ac, NonAc];
}

public static class OwnerBusStatus
{
    public const string Active = "ACTIVE";
    public const string Inactive = "INACTIVE";

    public static readonly string[] All = [Active, Inactive];
}

public static class OwnerBusDocumentTypes
{
    public const string RegistrationCertificate = "registration_certificate";
    public const string FitnessCertificate = "fitness_certificate";
    public const string RoutePermit = "route_permit";
    public const string Other = "other";

    public static readonly string[] All = [RegistrationCertificate, FitnessCertificate, RoutePermit, Other];

    // Every bus has its registration certificate; the rest are optional.
    public static readonly string[] Required = [RegistrationCertificate];
}

public class OwnerBus
{
    public Guid Id { get; set; }

    // The organisation the bus belongs to. Always set from the signed-in owner, never from a request.
    public Guid TransportOwnerId { get; set; }
    public TransportOwner? TransportOwner { get; set; }

    // As the owner typed it, for display.
    [MaxLength(40)]
    public string RegistrationNumber { get; set; } = "";

    // Letters and digits only, upper case: the same plate in another spelling is the same bus.
    [MaxLength(40)]
    public string RegistrationKey { get; set; } = "";

    [MaxLength(100)]
    public string Model { get; set; } = "";

    public int Capacity { get; set; }

    [MaxLength(10)]
    public string BusType { get; set; } = OwnerBusTypes.NonAc;

    [MaxLength(10)]
    public string Status { get; set; } = OwnerBusStatus.Active;

    public int? ManufacturingYear { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    // The photo is a file in private storage; only this reference is in the database.
    [MaxLength(100)]
    public string ImageStorageKey { get; set; } = "";

    [MaxLength(30)]
    public string ImageContentType { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Set when the owner deletes the bus. The row and its papers are kept for past records; the owner no longer sees
    // it and its registration number can be used again.
    public DateTime? DeletedAt { get; set; }

    public uint Version { get; set; }

    // ---- Live fleet tracking ----

    // The driver of this bus, linked by the owner. Only after the driver accepts (DriverLinkStatus ACCEPTED) does the
    // owner see their position during trips. A driver is linked to at most one bus at a time.
    public Guid? AssignedDriverId { get; set; }
    public User? AssignedDriver { get; set; }

    [MaxLength(10)]
    public string? DriverLinkStatus { get; set; }

    // When the owner asked, and when the driver accepted.
    public DateTime? DriverLinkRequestedAt { get; set; }
    public DateTime? DriverLinkAcceptedAt { get; set; }

    public List<OwnerBusDocument> Documents { get; set; } = [];
}

// One of a bus's papers. The file is in private storage with a random name and is only streamed to the bus's owner.
public class OwnerBusDocument
{
    public Guid Id { get; set; }
    public Guid OwnerBusId { get; set; }
    public OwnerBus? OwnerBus { get; set; }

    [MaxLength(30)]
    public string DocumentType { get; set; } = "";

    [MaxLength(100)]
    public string PrivateStorageKey { get; set; } = "";

    [MaxLength(30)]
    public string ContentType { get; set; } = "";

    public long FileSize { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}
