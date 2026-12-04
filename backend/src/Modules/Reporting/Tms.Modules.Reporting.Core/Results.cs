using System.Globalization;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Reporting.Core;

public sealed record WeeklyResultDto(DateOnly WeekStart, DateOnly WeekEnd, MoneyDto Revenue, MoneyDto Cost, bool CostIsActual, int Trips);
public sealed record MonthSummaryDto(string Month, MoneyDto Revenue, MoneyDto ExpectedResult, decimal? MarginPercent, int Trips, int ClosedSettlements,
    MoneyDto OpenReceivables, MoneyDto OverdueReceivables, int OpenInvoices);

internal sealed record TripsInRangeRequest(DateOnly From, DateOnly To);
internal sealed record TripInRangeItem(Guid TripId, string Number, DateOnly PlanDate, bool Completed);
internal sealed record TripAmountsRequest(IReadOnlyList<Guid> TripIds);
internal sealed record TripAmountItem(Guid TripId, string Revenue, string Cost, bool CostIsActual, bool SettlementClosed, string Currency);
internal sealed record ReceivablesRequest(DateOnly Today);
internal sealed record ReceivablesResponse(string Open, string Overdue, int OpenInvoices, string Currency);

/// <summary>
/// Results for the Today screen: revenue = revenue allocated to trips, cost = costs booked on trips, grouped by the trip's
/// plan (start) week (Monday–Sunday). Weeks without trips are returned with zeros, one row per currency.
/// </summary>
public sealed class ResultsService(IModuleClient modules, IClock clock)
{
    private static readonly TimeZoneInfo Belgrade = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");
    private static decimal D(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);
    private static DateOnly Monday(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    private async Task<(IReadOnlyList<TripInRangeItem> Trips, Dictionary<Guid, TripAmountItem> Amounts)> LoadAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var trips = await modules.SendAsync<IReadOnlyList<TripInRangeItem>>("transport/trips/in-range", new TripsInRangeRequest(from, to), ct);
        var amounts = trips.Count == 0 ? new Dictionary<Guid, TripAmountItem>()
            : (await modules.SendAsync<IReadOnlyList<TripAmountItem>>("finance/reporting/trip-amounts", new TripAmountsRequest(trips.Select(t => t.TripId).ToList()), ct))
              .ToDictionary(a => a.TripId);
        return (trips, amounts);
    }

    public async Task<IReadOnlyList<WeeklyResultDto>> WeeklyAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber > 400)
            throw new ValidationException("invalid_range", "Choose a range of at most 400 days.").P("maxDays", 400);
        var start = Monday(from);
        var end = Monday(to).AddDays(6);
        var (trips, amounts) = await LoadAsync(start, end, ct);
        var currencies = amounts.Values.Select(a => a.Currency).Distinct().DefaultIfEmpty("EUR").ToList();
        var result = new List<WeeklyResultDto>();
        for (var week = start; week <= end; week = week.AddDays(7))
        {
            var inWeek = trips.Where(t => t.PlanDate >= week && t.PlanDate <= week.AddDays(6)).ToList();
            foreach (var currency in currencies)
            {
                var a = inWeek.Select(t => amounts.GetValueOrDefault(t.TripId)).Where(x => x is not null && x.Currency == currency).ToList();
                var withCost = a.Where(x => D(x!.Cost) > 0).ToList();
                result.Add(new WeeklyResultDto(week, week.AddDays(6), MoneyDto.From(a.Sum(x => D(x!.Revenue)), currency),
                    MoneyDto.From(a.Sum(x => D(x!.Cost)), currency), withCost.Count > 0 && withCost.All(x => x!.CostIsActual), inWeek.Count));
            }
        }
        return result;
    }

    public async Task<MonthSummaryDto> MonthAsync(string? month, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, Belgrade).DateTime);
        var first = month is null ? new DateOnly(today.Year, today.Month, 1)
            : DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m
            : throw new ValidationException("invalid_month", "Month must be YYYY-MM.").P("month", month);
        var (trips, amounts) = await LoadAsync(first, first.AddMonths(1).AddDays(-1), ct);
        var receivables = await modules.SendAsync<ReceivablesResponse>("finance/reporting/receivables", new ReceivablesRequest(today), ct);
        var currency = amounts.Values.Select(a => a.Currency).FirstOrDefault() ?? receivables.Currency;
        var mine = amounts.Values.Where(a => a.Currency == currency).ToList();
        var revenue = mine.Sum(a => D(a.Revenue));
        var result = revenue - mine.Sum(a => D(a.Cost));
        return new MonthSummaryDto(first.ToString("yyyy-MM", CultureInfo.InvariantCulture), MoneyDto.From(revenue, currency), MoneyDto.From(result, currency),
            revenue > 0 ? decimal.Round(result * 100m / revenue, 1) : null, trips.Count, mine.Count(a => a.SettlementClosed),
            new MoneyDto(receivables.Open, receivables.Currency), new MoneyDto(receivables.Overdue, receivables.Currency), receivables.OpenInvoices);
    }
}
