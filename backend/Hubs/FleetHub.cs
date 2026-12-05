using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SmartCommute.Server.Data;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Models;

namespace SmartCommute.Server.Hubs;

// Live fleet tracking: pushes bus positions, statuses and alerts to the signed-in bus owner's dashboard.
//
// Only an approved bus owner can connect (the same policy as the REST endpoints). On connecting, the server puts the
// connection in its own organisation's group, worked out from the signed-in user; the client never names a group and
// the hub has no method to join one, so nobody can listen to another company's fleet.
//
// Messages (all camelCase JSON):
//   "busUpdated"  one bus's current snapshot (same shape as GET /api/tracking/owner/buses items)
//   "alert"       a new or changed alert (same shape as GET /api/tracking/alerts items)
[Authorize(Policy = BusOwnerPolicies.Approved)]
public class FleetHub(AppDbContext db) : Hub
{
    public const string Path = "/hubs/fleet";

    public static string Group(Guid transportOwnerId) => $"fleet:{transportOwnerId:N}";

    public override async Task OnConnectedAsync()
    {
        var userId = Context.User!.GetUserId();
        var ownerId = await db.TransportOwners.AsNoTracking()
            .Where(o => o.UserId == userId && o.VerificationStatus == TransportOwnerStatus.Approved)
            .Select(o => (Guid?)o.Id).FirstOrDefaultAsync();
        if (ownerId is null)
        {
            Context.Abort();
            return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(ownerId.Value));
        await base.OnConnectedAsync();
    }
}

// Sends to one organisation's dashboards. A failure to push never breaks the request that caused it: the dashboard
// also reloads its list on reconnect and every so often, so a missed message only delays an update.
public class FleetNotifier(IHubContext<FleetHub> hub, ILogger<FleetNotifier> logger)
{
    public async Task BusUpdatedAsync(Guid transportOwnerId, object bus)
    {
        try { await hub.Clients.Group(FleetHub.Group(transportOwnerId)).SendAsync("busUpdated", bus); }
        catch (Exception e) { logger.LogWarning(e, "Could not push a fleet bus update"); }
    }

    public async Task AlertAsync(Guid transportOwnerId, object alert)
    {
        try { await hub.Clients.Group(FleetHub.Group(transportOwnerId)).SendAsync("alert", alert); }
        catch (Exception e) { logger.LogWarning(e, "Could not push a fleet alert"); }
    }
}
