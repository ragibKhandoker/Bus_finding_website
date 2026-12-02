using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SmartCommute.Server.Data;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

public record BusOwnerRegistered(SignedIn SignedIn, TransportOwner Owner);

public record BusOwnerFilter(string? Search = null, string? Status = null, int Page = 1, int PageSize = 15);

public record BusOwnerStats(int Total, int Pending, int Approved, int Rejected);

// Bus owner registration and its admin verification.
//
// Registering creates an ordinary user account (the same password hashing, sessions and JWT as every other account)
// with the bus_owner role, plus the organisation record, which starts PENDING. The role and status are set here and
// never read from the request. Everything is checked before anything is written; documents go to private storage
// and are removed again if the save fails. The representative's NID is stored encrypted and never returned.
//
// An admin then approves or rejects the application once. Each decision is written to the history with the admin
// and reason, and the owner is notified, in the same save; the row version stops two admins deciding at once.
public class BusOwnerService(
    AppDbContext db,
    AccountService accounts,
    FriendCodeGenerator friendCodes,
    SensitiveDataProtector protector,
    IPrivateDocumentStore store,
    NotificationService notifications,
    IOptions<DriverVerificationOptions> options)
{
    public const string NidPurpose = "owner-nid";
    public const int MinReasonLength = 5;
    public const string DuplicateOrganizationMessage =
        "An organisation with this registration number or trade licence number is already registered. Contact support if you think this is a mistake.";
    public const string DuplicateNidMessage =
        "This representative NID is already registered with another bus owner account. Contact support if you think this is a mistake.";

    private DriverVerificationOptions Options => options.Value;

    // ---- Registering ----

    public async Task<ServiceResult<BusOwnerRegistered>> RegisterAsync(BusOwnerRegistrationRequest r, ClientInfo client, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        if (!r.ConfirmAccuracy || !r.AcceptTerms)
        {
            return ServiceResult<BusOwnerRegistered>.BadRequest("Please tick both declarations to submit your application.");
        }
        var (organization, problem) = TransportOwnerRules.CheckOrganization(r);
        if (problem is not null)
        {
            return ServiceResult<BusOwnerRegistered>.BadRequest(problem);
        }
        var (representative, representativeProblem) = TransportOwnerRules.CheckRepresentative(r, Options.NidPattern);
        if (representativeProblem is not null)
        {
            return ServiceResult<BusOwnerRegistered>.BadRequest(representativeProblem);
        }
        if (TransportOwnerRules.NormalizeEmail(r.Email) is not { } email)
        {
            return ServiceResult<BusOwnerRegistered>.BadRequest("Please enter a valid email address.");
        }
        if (DriverRules.PasswordProblem(r.Password, r.ConfirmPassword ?? "") is { } passwordProblem)
        {
            return ServiceResult<BusOwnerRegistered>.BadRequest(passwordProblem);
        }
        var (documents, documentProblem) = TransportOwnerRules.CheckDocuments(r.Documents,
            TransportOwnerRules.RequiredDocuments(organization!), Options.MaxImageBytes);
        if (documentProblem is not null)
        {
            return ServiceResult<BusOwnerRegistered>.BadRequest(documentProblem);
        }

        if (await db.Users.AnyAsync(u => u.Email == email))
        {
            return ServiceResult<BusOwnerRegistered>.Conflict("An account with this email already exists.");
        }
        var registration = organization!.RegistrationNumber;
        var tradeLicense = organization.TradeLicenseNumber;
        if (await db.TransportOwners.AnyAsync(o => (registration != null && o.RegistrationNumber == registration)
            || (tradeLicense != null && o.TradeLicenseNumber == tradeLicense)))
        {
            return ServiceResult<BusOwnerRegistered>.Conflict(DuplicateOrganizationMessage);
        }
        var nidHash = protector.Hash(NidPurpose, representative!.Nid);
        if (await db.TransportOwners.AnyAsync(o => o.NidNumberHash == nidHash))
        {
            return ServiceResult<BusOwnerRegistered>.Conflict(DuplicateNidMessage);
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = representative.Name,
            Email = email,
            Phone = representative.Phone,
            Role = UserRoles.BusOwner,
            PasswordHash = PasswordHashing.Hash(r.Password),
            FriendCode = await friendCodes.GenerateUniqueAsync(),
            CreatedAt = now,
            UpdatedAt = now,
        };
        var owner = new TransportOwner
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            User = user,
            OrganizationName = organization.Name,
            OrganizationType = organization.Type,
            RegistrationNumber = registration,
            TradeLicenseNumber = tradeLicense,
            OfficeAddress = organization.OfficeAddress,
            OrganizationPhone = organization.Phone,
            OrganizationEmail = organization.Email,
            RepresentativeName = representative.Name,
            RepresentativePhone = representative.Phone,
            RepresentativeEmail = representative.Email,
            RepresentativeDesignation = representative.Designation,
            NidNumberEncrypted = protector.Encrypt(representative.Nid),
            NidNumberHash = nidHash,
            NidNumberLast4 = SensitiveDataProtector.Last4(representative.Nid),
            VerificationStatus = TransportOwnerStatus.Pending,
            SubmittedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };
        owner.History.Add(new TransportOwnerVerificationHistory
        {
            NewStatus = TransportOwnerStatus.Pending, Reason = "Application submitted.", CreatedAt = now,
        });

        var written = new List<string>();
        try
        {
            foreach (var (type, image) in documents!)
            {
                var key = await store.SaveAsync(image.Bytes.AsMemory(0, image.Length), image.Extension);
                written.Add(key);
                owner.Documents.Add(new TransportOwnerDocument
                {
                    DocumentType = type, PrivateStorageKey = key, ContentType = image.ContentType, FileSize = image.Length, UploadedAt = now,
                });
            }

            db.Users.Add(user);
            db.Wallets.Add(new Wallet { User = user });
            db.TransportOwners.Add(owner);
            var admins = await db.Users.AsNoTracking().Where(u => u.Role == UserRoles.Admin).Select(u => u.Id).ToListAsync();
            foreach (var admin in admins)
            {
                notifications.Notify(admin, "New bus owner application",
                    $"{owner.OrganizationName} registered as a bus owner ({owner.ApplicationCode}). Review their documents.",
                    NotificationTypes.Info, $"/admin/bus-owner-verification/{user.Id}", NotificationCategories.Account, user.Id, owner.Id);
            }
            notifications.Notify(user.Id, "Application submitted",
                $"Your bus owner application {owner.ApplicationCode} has been received. An administrator will verify your organisation and documents.",
                NotificationTypes.Info, "/bus-owner/status", NotificationCategories.Account, user.Id, owner.Id);

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await db.SaveChangesAsync();
                    break;
                }
                catch (DbUpdateException ex) when (FriendCodeGenerator.IsCodeClash(ex) && attempt < 5)
                {
                    user.FriendCode = await friendCodes.GenerateUniqueAsync();
                }
            }
        }
        catch (DbUpdateException ex) when (UniqueViolation(ex) is { } constraint)
        {
            // Another registration with the same email, numbers or NID won the race between the checks and the insert.
            Cleanup(written);
            db.ChangeTracker.Clear();
            return ServiceResult<BusOwnerRegistered>.Conflict(constraint.Contains("email") ? "An account with this email already exists."
                : constraint.Contains("nid") ? DuplicateNidMessage : DuplicateOrganizationMessage);
        }
        catch
        {
            Cleanup(written);
            throw;
        }

        // Signed straight in with the ordinary session, so the owner lands on their verification status page.
        var signedIn = await accounts.StartSessionAsync(user, client);
        return ServiceResult<BusOwnerRegistered>.Created(new BusOwnerRegistered(signedIn, owner),
            $"Registration submitted. Your application ID is {owner.ApplicationCode}. An administrator will verify your organisation.");
    }

    // ---- Reading ----

    public Task<TransportOwner?> OwnerOfAsync(Guid userId) => db.TransportOwners
        .Include(o => o.User).Include(o => o.Documents).Include(o => o.History).ThenInclude(h => h.Admin)
        .AsSplitQuery().AsNoTracking().FirstOrDefaultAsync(o => o.UserId == userId);

    // A document for its owner or an admin (the controllers decide who may ask). Null when it does not exist.
    public async Task<StoredImage?> DocumentAsync(Guid userId, string documentType)
    {
        var type = documentType.Trim().ToLowerInvariant();
        if (!TransportOwnerDocumentTypes.All.Contains(type))
        {
            return null;
        }
        var document = await db.TransportOwnerDocuments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.TransportOwner!.UserId == userId && d.DocumentType == type);
        return document is null ? null : store.Open(document.PrivateStorageKey, document.ContentType);
    }

    public async Task<(List<TransportOwner> Items, int Total)> ListAsync(BusOwnerFilter f)
    {
        var query = db.TransportOwners.AsNoTracking().AsQueryable();
        if (f.Status is { Length: > 0 } status)
        {
            query = query.Where(o => o.VerificationStatus == status);
        }
        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var like = f.Search.ContainsPattern();
            query = query.Where(o => EF.Functions.ILike(o.OrganizationName, like) || EF.Functions.ILike(o.RepresentativeName, like)
                || EF.Functions.ILike(o.User!.Email, like));
        }
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(o => o.SubmittedAt).ThenByDescending(o => o.Id).Include(o => o.User)
            .Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).ToListAsync();
        return (items, total);
    }

    public async Task<BusOwnerStats> StatsAsync()
    {
        var counts = await db.TransportOwners.AsNoTracking().GroupBy(o => o.VerificationStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync();
        int Count(string status) => counts.FirstOrDefault(c => c.Status == status)?.Count ?? 0;
        return new BusOwnerStats(counts.Sum(c => c.Count), Count(TransportOwnerStatus.Pending), Count(TransportOwnerStatus.Approved),
            Count(TransportOwnerStatus.Rejected));
    }

    // ---- Decisions ----

    public Task<ServiceResult<TransportOwner>> ApproveAsync(Guid adminId, Guid ownerUserId) =>
        DecideAsync(adminId, ownerUserId, TransportOwnerStatus.Approved, "Application approved.");

    public Task<ServiceResult<TransportOwner>> RejectAsync(Guid adminId, Guid ownerUserId, string? reason)
    {
        var text = reason?.Trim() ?? "";
        return text.Length < MinReasonLength
            ? Task.FromResult(ServiceResult<TransportOwner>.BadRequest("Give a reason for the rejection (at least 5 characters)."))
            : DecideAsync(adminId, ownerUserId, TransportOwnerStatus.Rejected, text);
    }

    private async Task<ServiceResult<TransportOwner>> DecideAsync(Guid adminId, Guid ownerUserId, string to, string reason)
    {
        var owner = await db.TransportOwners.FirstOrDefaultAsync(o => o.UserId == ownerUserId);
        if (owner is null)
        {
            return ServiceResult<TransportOwner>.NotFound("Bus owner application not found.");
        }
        if (adminId == owner.UserId)
        {
            return ServiceResult<TransportOwner>.Forbidden("You cannot review your own application.");
        }
        var from = owner.VerificationStatus;
        if (!TransportOwnerStatus.AdminCanMove(from, to))
        {
            return ServiceResult<TransportOwner>.Conflict($"This application is already {from.ToLowerInvariant()}.");
        }

        var now = DateTime.UtcNow;
        owner.VerificationStatus = to;
        owner.RejectionReason = to == TransportOwnerStatus.Rejected ? reason : null;
        owner.ReviewedAt = now;
        owner.ReviewedById = adminId;
        owner.UpdatedAt = now;
        db.TransportOwnerVerificationHistory.Add(new TransportOwnerVerificationHistory
        {
            TransportOwnerId = owner.Id, AdminId = adminId, PreviousStatus = from, NewStatus = to, Reason = reason, CreatedAt = now,
        });
        if (to == TransportOwnerStatus.Approved)
        {
            notifications.Notify(owner.UserId, "Bus owner account verified",
                $"{owner.OrganizationName} has been verified. You can now use the bus owner area.",
                NotificationTypes.Success, "/bus-owner/status", NotificationCategories.Account, adminId, owner.Id);
        }
        else
        {
            notifications.Notify(owner.UserId, "Bus owner application not approved",
                $"Unfortunately, your bus owner application was not approved. Reason: {reason}",
                NotificationTypes.Warning, "/bus-owner/status", NotificationCategories.Account, adminId, owner.Id);
        }
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return ServiceResult<TransportOwner>.Conflict("Another administrator decided on this application at the same time. Reload it to see the decision.");
        }

        return ServiceResult<TransportOwner>.Ok((await OwnerOfAsync(ownerUserId))!, to == TransportOwnerStatus.Approved
            ? "Bus owner approved. They were notified."
            : "Application rejected. The bus owner was notified.");
    }

    // ---- Helpers ----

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
