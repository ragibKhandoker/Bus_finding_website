using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SmartCommute.Server.Data;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

public record OwnerBusFilter(string? Search = null, string? Status = null, int Page = 1, int PageSize = 12);

public record OwnerBusStats(int Total, int Active, int Inactive);

// A bus owner's own buses. Every method takes the signed-in user's id and starts from Mine(), which only finds
// buses of that user's approved organisation: another owner's bus looks exactly like one that does not exist.
// Photos and papers go to private storage; they are removed again if the save fails.
public class OwnerBusService(AppDbContext db, IPrivateDocumentStore store, IOptions<DriverVerificationOptions> options)
{
    public const string DuplicateMessage = "A bus with this registration number is already registered.";
    public const string NotFoundMessage = "Bus not found.";
    private const string ChangedMessage = "This bus was changed at the same time somewhere else. Reload it and try again.";

    private int MaxBytes => options.Value.MaxImageBytes;

    private IQueryable<OwnerBus> Mine(Guid userId) => db.OwnerBuses.Where(b => b.DeletedAt == null
        && b.TransportOwner!.UserId == userId && b.TransportOwner.VerificationStatus == TransportOwnerStatus.Approved);

    // ---- Reading ----

    public async Task<(List<OwnerBus> Items, int Total)> ListAsync(Guid userId, OwnerBusFilter f)
    {
        var query = Mine(userId).AsNoTracking();
        if (f.Status is { Length: > 0 } status)
        {
            query = query.Where(b => b.Status == status);
        }
        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var key = OwnerBusRules.RegistrationKey(f.Search);
            if (key.Length == 0)
            {
                return ([], 0);
            }
            query = query.Where(b => EF.Functions.ILike(b.RegistrationKey, key.ContainsPattern()));
        }
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id)
            .Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).Include(b => b.Documents).AsSplitQuery().ToListAsync();
        return (items, total);
    }

    public async Task<OwnerBusStats> StatsAsync(Guid userId)
    {
        var counts = await Mine(userId).GroupBy(b => b.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        int Count(string status) => counts.FirstOrDefault(c => c.Key == status)?.Count ?? 0;
        return new OwnerBusStats(counts.Sum(c => c.Count), Count(OwnerBusStatus.Active), Count(OwnerBusStatus.Inactive));
    }

    public Task<OwnerBus?> GetAsync(Guid userId, Guid id) =>
        Mine(userId).AsNoTracking().Include(b => b.Documents).FirstOrDefaultAsync(b => b.Id == id);

    public async Task<StoredImage?> ImageAsync(Guid userId, Guid id)
    {
        var bus = await Mine(userId).AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
        return bus is null ? null : store.Open(bus.ImageStorageKey, bus.ImageContentType);
    }

    public async Task<StoredImage?> DocumentAsync(Guid userId, Guid id, string documentType)
    {
        var document = await Mine(userId).AsNoTracking().Where(b => b.Id == id).SelectMany(b => b.Documents)
            .FirstOrDefaultAsync(d => d.DocumentType == documentType);
        return document is null ? null : store.Open(document.PrivateStorageKey, document.ContentType);
    }

    // ---- Changing ----

    public async Task<ServiceResult<OwnerBus>> AddAsync(Guid userId, OwnerBusRequest r)
    {
        var (details, problem) = OwnerBusRules.Check(r, DateTime.UtcNow.Year);
        if (problem is not null)
        {
            return ServiceResult<OwnerBus>.BadRequest(problem);
        }
        var (image, imageProblem) = OwnerBusRules.CheckImage(r.Image, required: true, MaxBytes);
        if (imageProblem is not null)
        {
            return ServiceResult<OwnerBus>.BadRequest(imageProblem);
        }
        var (documents, documentProblem) = OwnerBusRules.CheckDocuments(r.Documents, OwnerBusDocumentTypes.Required, MaxBytes);
        if (documentProblem is not null)
        {
            return ServiceResult<OwnerBus>.BadRequest(documentProblem);
        }
        var ownerId = await db.TransportOwners.Where(o => o.UserId == userId && o.VerificationStatus == TransportOwnerStatus.Approved)
            .Select(o => (Guid?)o.Id).FirstOrDefaultAsync();
        if (ownerId is null)
        {
            return ServiceResult<OwnerBus>.Forbidden("Only a verified bus owner can add buses.");
        }
        if (await IsTakenAsync(details!.RegistrationKey, null))
        {
            return ServiceResult<OwnerBus>.Conflict(DuplicateMessage);
        }

        var bus = new OwnerBus { Id = Guid.NewGuid(), TransportOwnerId = ownerId.Value };
        Apply(bus, details);
        bus.CreatedAt = bus.UpdatedAt;
        db.OwnerBuses.Add(bus);
        return await SaveAsync(bus, image, documents!, []) is { } failed
            ? failed
            : ServiceResult<OwnerBus>.Created(bus, $"{bus.RegistrationNumber} was added to your buses.");
    }

    public async Task<ServiceResult<OwnerBus>> UpdateAsync(Guid userId, Guid id, OwnerBusRequest r)
    {
        var bus = await Mine(userId).Include(b => b.Documents).FirstOrDefaultAsync(b => b.Id == id);
        if (bus is null)
        {
            return ServiceResult<OwnerBus>.NotFound(NotFoundMessage);
        }
        var (details, problem) = OwnerBusRules.Check(r, DateTime.UtcNow.Year);
        if (problem is not null)
        {
            return ServiceResult<OwnerBus>.BadRequest(problem);
        }
        var (image, imageProblem) = OwnerBusRules.CheckImage(r.Image, required: false, MaxBytes);
        if (imageProblem is not null)
        {
            return ServiceResult<OwnerBus>.BadRequest(imageProblem);
        }
        // A required paper already on file stays, so only a missing one has to be sent.
        var (documents, documentProblem) = OwnerBusRules.CheckDocuments(r.Documents,
            OwnerBusDocumentTypes.Required.Where(type => bus.Documents.All(d => d.DocumentType != type)), MaxBytes);
        if (documentProblem is not null)
        {
            return ServiceResult<OwnerBus>.BadRequest(documentProblem);
        }
        var removed = r.RemovedDocuments ?? [];
        if (removed.FirstOrDefault(OwnerBusDocumentTypes.Required.Contains) is { } needed)
        {
            return ServiceResult<OwnerBus>.BadRequest($"The {OwnerBusRules.Label(needed)} cannot be removed. Replace it instead.");
        }
        if (await IsTakenAsync(details!.RegistrationKey, bus.Id))
        {
            return ServiceResult<OwnerBus>.Conflict(DuplicateMessage);
        }

        Apply(bus, details);
        return await SaveAsync(bus, image, documents!, removed) is { } failed
            ? failed
            : ServiceResult<OwnerBus>.Ok(bus, $"{bus.RegistrationNumber} was updated.");
    }

    // A soft delete: the bus leaves the owner's list but its record and papers stay for past travel records.
    public async Task<ServiceResult<OwnerBus>> DeleteAsync(Guid userId, Guid id)
    {
        var bus = await Mine(userId).FirstOrDefaultAsync(b => b.Id == id);
        if (bus is null)
        {
            return ServiceResult<OwnerBus>.NotFound(NotFoundMessage);
        }
        bus.DeletedAt = bus.UpdatedAt = DateTime.UtcNow;
        bus.Status = OwnerBusStatus.Inactive;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return ServiceResult<OwnerBus>.Conflict(ChangedMessage);
        }
        return ServiceResult<OwnerBus>.Ok(bus, $"{bus.RegistrationNumber} was deleted.");
    }

    // ---- Helpers ----

    private Task<bool> IsTakenAsync(string key, Guid? exceptId) =>
        db.OwnerBuses.AnyAsync(b => b.DeletedAt == null && b.RegistrationKey == key && b.Id != exceptId);

    private static void Apply(OwnerBus bus, OwnerBusRules.Details d)
    {
        bus.RegistrationNumber = d.RegistrationNumber;
        bus.RegistrationKey = d.RegistrationKey;
        bus.Model = d.Model;
        bus.Capacity = d.Capacity;
        bus.BusType = d.BusType;
        bus.Status = d.Status;
        bus.ManufacturingYear = d.ManufacturingYear;
        bus.Description = d.Description;
        bus.UpdatedAt = DateTime.UtcNow;
    }

    // Writes the new files, saves, then removes the files they replaced. If the save fails the new files are removed
    // instead, so the bus always keeps a working set. Returns the failure, or null when saved.
    private async Task<ServiceResult<OwnerBus>?> SaveAsync(OwnerBus bus, DecodedImage? image, List<(string Type, DecodedImage Image)> documents,
        IReadOnlyCollection<string> removed)
    {
        var written = new List<string>();
        var replaced = new List<string>();
        async Task<string> StoreAsync(DecodedImage file)
        {
            var key = await store.SaveAsync(file.Bytes.AsMemory(0, file.Length), file.Extension);
            written.Add(key);
            return key;
        }
        try
        {
            if (image is not null)
            {
                replaced.Add(bus.ImageStorageKey);
                bus.ImageStorageKey = await StoreAsync(image);
                bus.ImageContentType = image.ContentType;
            }
            foreach (var (type, file) in documents)
            {
                var document = bus.Documents.FirstOrDefault(d => d.DocumentType == type);
                if (document is null)
                {
                    document = new OwnerBusDocument { OwnerBusId = bus.Id, DocumentType = type };
                    db.OwnerBusDocuments.Add(document);
                }
                else
                {
                    replaced.Add(document.PrivateStorageKey);
                }
                document.PrivateStorageKey = await StoreAsync(file);
                document.ContentType = file.ContentType;
                document.FileSize = file.Length;
                document.UploadedAt = DateTime.UtcNow;
            }
            foreach (var document in bus.Documents
                .Where(d => removed.Contains(d.DocumentType) && documents.All(n => n.Type != d.DocumentType)).ToList())
            {
                replaced.Add(document.PrivateStorageKey);
                db.OwnerBusDocuments.Remove(document);
            }
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || UniqueViolation(ex) is not null)
        {
            Cleanup(written);
            db.ChangeTracker.Clear();
            return ServiceResult<OwnerBus>.Conflict(UniqueViolation(ex)?.Contains("registration") == true ? DuplicateMessage : ChangedMessage);
        }
        catch
        {
            Cleanup(written);
            throw;
        }
        Cleanup(replaced);
        return null;
    }

    private void Cleanup(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            store.Delete(key);
        }
    }

    private static string? UniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg ? pg.ConstraintName ?? "" : null;
}
