using Microsoft.EntityFrameworkCore;
using Tms.Modules.Transport.Core.Domain;

namespace Tms.Modules.Transport.Application;

/// <summary>Read models for the partner network (carrier statistics) and payroll (days abroad).</summary>
public sealed class NetworkQueries(ITransportDb db)
{
    private IQueryable<Trip> Trips => db.Trips.AsNoTracking().Include(t => t.Stops);

    /// <summary>
    /// Completed subcontracted trips since <c>since</c>. Lane = first and last stop country; on time = the last stop's work was done
    /// (or the trip completed) no later than its window end.
    /// </summary>
    public async Task<IReadOnlyList<CarrierTripStat>> CarrierStatsAsync(CarrierStatsRequest req, CancellationToken ct)
    {
        var ids = req.CarrierIds.ToList();
        var trips = await Trips.Where(t => t.CarrierType == CarrierType.Subcontracted && t.SubcontractorId != null && ids.Contains(t.SubcontractorId.Value)
                                           && t.ExecutionState == TripExecutionState.Completed && t.CompletedAt >= req.Since).ToListAsync(ct);
        return trips.Where(t => t.Stops.Count > 0).Select(t =>
        {
            var stops = t.OrderedStops;
            var last = stops[^1];
            var doneAt = last.WorkDoneAt ?? last.DepartedAt ?? t.CompletedAt!.Value;
            var onTime = last.WindowTo is null || doneAt <= last.WindowTo;
            return new CarrierTripStat(t.SubcontractorId!.Value, t.Id, t.Number, stops[0].Location.Country, last.Location.Country, t.CompletedAt!.Value, onTime);
        }).OrderByDescending(t => t.CompletedAt).ToList();
    }

    /// <summary>
    /// Days abroad per driver in [from, to]: distinct calendar days (Belgrade time) between the departure from the last domestic stop
    /// before a foreign stop and the arrival at the next domestic stop (or the trip end), from completed own trips.
    /// </summary>
    public async Task<IReadOnlyList<DriverDaysAbroadItem>> DriverDaysAbroadAsync(DriverDaysAbroadRequest req, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");
        DateOnly Day(DateTimeOffset t) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t, zone).DateTime);
        var trips = await Trips.Where(t => t.CarrierType == CarrierType.Own && t.DriverId != null
                                           && t.PlanDate >= req.From.AddDays(-7) && t.PlanDate <= req.To).ToListAsync(ct);
        var result = new List<DriverDaysAbroadItem>();
        foreach (var g in trips.GroupBy(t => t.DriverId!.Value))
        {
            var days = new HashSet<DateOnly>();
            var open = new List<string>();
            var completed = 0;
            foreach (var t in g)
            {
                if (t.ExecutionState != TripExecutionState.Completed)
                {
                    if (t.PlanDate >= req.From && t.PlanDate <= req.To && t.PlanState != TripPlanState.Draft) open.Add(t.Number);
                    continue;
                }
                var stops = t.OrderedStops;
                var any = false;
                for (var i = 0; i < stops.Count; i++)
                {
                    if (stops[i].Location.Country == "RS") continue;
                    any = true;
                    var prev = stops.Take(i).LastOrDefault(s => s.Location.Country == "RS");
                    var next = stops.Skip(i + 1).FirstOrDefault(s => s.Location.Country == "RS");
                    var start = prev?.DepartedAt ?? prev?.WorkDoneAt ?? stops[i].ArrivedAt ?? stops[i].WindowFrom;
                    var end = next?.ArrivedAt ?? stops[i].DepartedAt ?? t.CompletedAt;
                    if (start is null || end is null) continue;
                    for (var d = Day(start.Value); d <= Day(end.Value); d = d.AddDays(1))
                        if (d >= req.From && d <= req.To) days.Add(d);
                }
                if (any || t.PlanDate >= req.From) completed++;
            }
            var vehicle = g.Where(t => t.VehicleLabel != null).GroupBy(t => t.VehicleLabel).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault();
            result.Add(new DriverDaysAbroadItem(g.Key, days.Count, open.OrderBy(n => n).ToList(), vehicle, completed));
        }
        return result;
    }
}
