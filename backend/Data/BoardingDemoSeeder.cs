using Microsoft.EntityFrameworkCore;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Server.Data;

public record BoardingDemoResult(int Reports, List<string> Routes);

// F20 demo data, for development only. Writes synthetic boarding reports for real Dhaka routes that pass Merul Badda,
// Badda, Rampura, Malibagh, Mouchak, Gulshan and Mohakhali, with realistic patterns: morning and evening rush hours are
// hard to board on working days, Fridays are easier, one route often passes one stop without stopping, and routes
// differ in how easy they are. Busy stops get enough reports for high-confidence predictions; a few quiet stops get
// only a handful, to show the low-data state.
//
// Every row is IsDemo = true, belongs to one demo account, and has no session. Statistics ignore demo rows unless
// Boarding:IncludeDemoData is on, and then keep them in memory only (BoardingInsightsService), so they never reach
// production predictions. The random seed is fixed, and each run first deletes the previous demo rows, so running it
// again gives the same data instead of adding more.
public static class BoardingDemoSeeder
{
    public const string DemoEmail = "boarding-demo@smartcommute.local";
    private const int Seed = 20261202;
    private const int Days = 56;

    private static readonly string[] Areas = ["Merul Badda", "Badda", "Rampura", "Malibagh", "Mouchak", "Gulshan", "Mohakhali"];

    private static bool InArea(string stop) => Areas.Any(a => stop.Contains(a, StringComparison.OrdinalIgnoreCase));

    public static async Task<BoardingDemoResult> SeedAsync(AppDbContext db, FriendCodeGenerator friendCodes, BoardingOptions options, DateTime nowUtc,
        CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == DemoEmail, ct);
        if (user is null)
        {
            user = new User
            {
                Name = "Demo passengers",
                Email = DemoEmail,
                Role = UserRoles.Commuter,
                FriendCode = await friendCodes.GenerateUniqueAsync(),
                // Nobody can sign in as this account: the password is random and never stored anywhere.
                PasswordHash = PasswordHashing.Hash(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")),
            };
            db.Users.Add(user);
            db.Wallets.Add(new Wallet { User = user });
            await db.SaveChangesAsync(ct);
        }

        await db.BoardingReports.Where(r => r.IsDemo).ExecuteDeleteAsync(ct);

        // Up to four routes with the most stops in the demo areas, in a fixed order.
        var routes = (await db.Buses.AsNoTracking().Include(b => b.Stops).ToListAsync(ct))
            .Select(b => (Bus: b, Stops: b.Stops.OrderBy(s => s.Order).ToList()))
            .Where(r => r.Stops.Count >= 3)
            .Select(r => (r.Bus, r.Stops, InArea: r.Stops.Count(s => InArea(s.Name))))
            .Where(r => r.InArea >= 2)
            .GroupBy(r => r.Bus.BusName).Select(g => g.OrderByDescending(r => r.InArea).ThenBy(r => r.Bus.RouteNumber).First())
            .OrderByDescending(r => r.InArea).ThenBy(r => r.Bus.RouteNumber)
            .Take(4)
            .ToList();
        if (routes.Count == 0)
        {
            return new BoardingDemoResult(0, []);
        }

        var random = new Random(Seed);
        double[] baseSuccess = [0.82, 0.68, 0.6, 0.76];
        var today = DhakaTime.FromUtc(nowUtc).Date;
        var rows = new List<BoardingReport>();
        for (var k = 0; k < routes.Count; k++)
        {
            var (bus, stops, _) = routes[k];
            // Boardable stops in the forward direction (not the last stop).
            var boardable = stops.Take(stops.Count - 1).ToList();
            var busy = boardable.Where(s => InArea(s.Name)).Take(5).ToList();
            var quiet = boardable.Where(s => !InArea(s.Name)).Take(2).ToList();
            // The first route often passes its first busy stop without stopping during rush hour.
            var skipStop = k == 0 && busy.Count > 1 ? busy[1].Id : Guid.Empty;

            foreach (var (stop, rate) in busy.Select(s => (s, 0.42)).Concat(quiet.Select(s => (s, 0.035))))
            {
                for (var day = Days; day >= 0; day--)
                {
                    var date = today.AddDays(-day);
                    for (var hour = 7; hour <= 21; hour++)
                    {
                        var local = date.AddHours(hour).AddMinutes(random.Next(60));
                        var utc = DhakaTime.ToUtc(local);
                        if (utc > nowUtc)
                        {
                            continue;
                        }
                        var dayType = BoardingPredictor.DayTypeOf(utc, options);
                        var rush = dayType == BoardingDayType.Workday && (hour is >= 8 and < 10 || hour is >= 17 and < 19);
                        // More people report when more people are waiting.
                        var reports = (random.NextDouble() < rate * (rush ? 1.6 : 1) ? 1 : 0) + (rush && random.NextDouble() < rate * 0.6 ? 1 : 0);
                        for (var n = 0; n < reports; n++)
                        {
                            var p = baseSuccess[k % baseSuccess.Length];
                            if (dayType == BoardingDayType.Workday && hour is >= 8 and < 10) p -= 0.42;
                            else if (dayType == BoardingDayType.Workday && hour is >= 17 and < 19) p -= 0.3;
                            else if (dayType == BoardingDayType.Saturday && hour is >= 9 and < 11) p -= 0.15;
                            else if (dayType == BoardingDayType.Friday) p += 0.1;
                            var boarded = random.NextDouble() < Math.Clamp(p, 0.05, 0.97);
                            string? reason = null, crowd = null;
                            if (!boarded)
                            {
                                var roll = random.NextDouble();
                                reason = stop.Id == skipStop && rush
                                    ? (roll < 0.65 ? BoardingFailureReason.DidNotStop : BoardingFailureReason.Crowded)
                                    : roll < 0.72 ? BoardingFailureReason.Crowded : roll < 0.88 ? BoardingFailureReason.DidNotStop : BoardingFailureReason.Other;
                                crowd = reason == BoardingFailureReason.Crowded ? (random.NextDouble() < 0.8 ? CrowdLevels.High : CrowdLevels.Medium) : null;
                            }
                            else if (random.NextDouble() < 0.4)
                            {
                                crowd = rush ? CrowdLevels.Medium : CrowdLevels.Low;
                            }
                            rows.Add(new BoardingReport
                            {
                                UserId = user.Id,
                                SessionId = null,
                                BusId = bus.Id,
                                BusStopId = stop.Id,
                                Direction = TravelDirections.Forward,
                                Outcome = boarded ? BoardingOutcome.Boarded : BoardingOutcome.CouldNotBoard,
                                Reason = reason,
                                CrowdLevel = crowd,
                                ReportedAt = utc,
                                LocalHour = hour,
                                DayType = dayType,
                                IsDemo = true,
                                CreatedAt = utc,
                            });
                        }
                    }
                }
            }
        }

        foreach (var chunk in rows.Chunk(1000))
        {
            db.BoardingReports.AddRange(chunk);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
        return new BoardingDemoResult(rows.Count, routes.Select(r => $"{r.Bus.BusName} ({r.Bus.RouteNumber})").ToList());
    }
}
