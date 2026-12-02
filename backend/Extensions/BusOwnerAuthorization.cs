using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;

namespace SmartCommute.Server.Extensions;

// The token only says "bus_owner"; whether the organisation is approved is read from the database, so an admin's
// decision takes effect at once and a client cannot claim it. Restricted bus owner features use this policy.
public static class BusOwnerPolicies
{
    public const string Approved = "ApprovedBusOwner";
}

public class BusOwnerAccessRequirement : IAuthorizationRequirement;

public class BusOwnerAccessHandler(AppDbContext db, IMemoryCache cache) : AuthorizationHandler<BusOwnerAccessRequirement>
{
    // Only "approved" is cached (30 seconds): an approval cannot be withdrawn, so a newly approved owner gets access
    // on the next request and a pending or rejected one is never let through by the cache.
    public static string CacheKey(Guid userId) => $"bus-owner-approved:{userId}";

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, BusOwnerAccessRequirement requirement)
    {
        if (!string.Equals(context.User.FindFirst("role")?.Value, UserRoles.BusOwner, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        var userId = context.User.GetUserId();
        if (!cache.TryGetValue(CacheKey(userId), out _))
        {
            if (!await db.TransportOwners.AnyAsync(o => o.UserId == userId && o.VerificationStatus == TransportOwnerStatus.Approved))
            {
                return;
            }
            cache.Set(CacheKey(userId), true, TimeSpan.FromSeconds(30));
        }
        context.Succeed(requirement);
    }
}
