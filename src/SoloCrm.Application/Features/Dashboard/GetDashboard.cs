using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.Opportunities;

namespace SoloCrm.Application.Features.Dashboard;

/// <summary>
/// Key figures of the „Kennzahlen“ screen (SOL-10, SPEC 3.3 S7): win rate, average hourly rate (won and all requests,
/// daily rates normalized via <c>HoursPerDay</c>), pipeline value and MRR of running retainers, plus the open requests by
/// stage and the requests received per week (SOL-66). Win rate and average rate refer to the selected period, pipeline
/// value, MRR, open requests and weekly intake to today. Archived requests are not counted. Amounts are
/// grouped by currency (no conversion), like the pipeline board.
/// </summary>
public static class GetDashboard
{
    public enum Period
    {
        Last3Months,
        Last6Months,
        Last12Months,
        All,
    }

    public sealed record Query(Period Period = Period.Last12Months);

    public sealed record MoneyTotal(string Currency, decimal Amount);

    /// <summary>Average of <see cref="Count"/> hourly or daily rates in one currency, normalized to an hourly rate.</summary>
    public sealed record RateAverage(string Currency, decimal HourlyRate, int Count);

    /// <summary>
    /// Requests won and lost in the period (by <c>ClosedAt</c>). Requests I declined myself
    /// (<see cref="LostReason.DeclinedByMe"/>) are shown separately and do not count as lost.
    /// </summary>
    public sealed record WinRate(int Won, int Lost, int DeclinedByMe)
    {
        /// <summary>Won / (won + lost) between 0 and 1; <c>null</c> without closed requests.</summary>
        public decimal? Rate => Won + Lost == 0 ? null : decimal.Round((decimal)Won / (Won + Lost), 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>Sum of <c>EstimatedValue</c> of the open requests; <see cref="WithoutValueCount"/> have no value (yet).</summary>
    public sealed record PipelineValue(IReadOnlyList<MoneyTotal> Totals, int OpenCount, int WithoutValueCount);

    /// <summary>Monthly amounts of the won retainers running today.</summary>
    public sealed record RecurringRevenue(IReadOnlyList<MoneyTotal> Totals, int RetainerCount);

    /// <summary>
    /// Number of requests lost in the period (by <c>ClosedAt</c>) with this reason, including those I declined myself;
    /// <see cref="Reason"/> is <c>null</c> for requests without a reason (e.g. imported).
    /// </summary>
    public sealed record LostReasonCount(LostReason? Reason, int Count);

    /// <summary>Number of open requests in an open stage; all open stages in board order, also those without requests.</summary>
    public sealed record StageCount(Guid StageId, string Name, int Count);

    /// <summary>Open requests today, split by stage.</summary>
    public sealed record OpenRequests(int Count, IReadOnlyList<StageCount> Stages);

    /// <summary>Requests received (by <c>ReceivedOn</c>) in the ISO week starting on <see cref="Start"/> (Monday).</summary>
    public sealed record WeekCount(int Year, int Week, DateOnly Start, int Count);

    public sealed record Result(
        Period Period,
        DateOnly? From,
        WinRate WinRate,
        IReadOnlyList<RateAverage> WonHourlyRates,
        IReadOnlyList<RateAverage> AllHourlyRates,
        PipelineValue Pipeline,
        RecurringRevenue Mrr,
        IReadOnlyList<LostReasonCount> LostReasons,
        OpenRequests Open,
        IReadOnlyList<WeekCount> WeeklyIntake);

    /// <summary>Number of calendar weeks in <see cref="Result.WeeklyIntake"/>, the current (partial) week last.</summary>
    public const int IntakeWeeks = 8;

    public sealed class Validator : AbstractValidator<Query>
    {
        public Validator()
        {
            RuleFor(q => q.Period).IsInEnum().WithMessage("Unbekannter Zeitraum.");
        }
    }

    public sealed class Handler(ICrmDbContextFactory dbFactory, IAppSettings settings, AppClock clock, IValidator<Query> validator)
        : IQueryHandler<Query, Result>
    {
        public async Task<Result<Result>> Handle(Query query, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(query, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            var valuation = await settings.GetValuationSettingsAsync(cancellationToken);
            var today = clock.Today;
            var from = StartOf(query.Period, today);

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

            // A single user's requests: loading the few relevant columns and aggregating in memory keeps the
            // valuation in the domain (OpportunityValuation) instead of duplicating it in SQL.
            var opportunities = await db.Opportunities
                .AsNoTracking()
                .Where(o => !o.IsArchived)
                .Select(o => new Row(
                    o.StageId,
                    o.Stage!.Status,
                    o.Pricing,
                    o.Duration,
                    o.Utilization,
                    o.RemotePercentage,
                    o.StartDate,
                    o.ReceivedOn,
                    o.ClosedAt,
                    o.LostReason))
                .ToListAsync(cancellationToken);

            var openStages = await db.Stages
                .AsNoTracking()
                .Where(s => s.Status == StageStatus.Open)
                .OrderBy(s => s.SortOrder)
                .ThenBy(s => s.Id)
                .Select(s => new { s.Id, s.Name })
                .ToListAsync(cancellationToken);

            var open = opportunities.Where(o => o.Status == StageStatus.Open).ToList();
            var openByStage = open.CountBy(o => o.StageId).ToDictionary();
            var openRequests = new OpenRequests(
                open.Count,
                openStages.Select(s => new StageCount(s.Id, s.Name, openByStage.GetValueOrDefault(s.Id))).ToList());

            var inPeriod = opportunities.Where(o => from is null || o.ReceivedOn >= from).ToList();
            var closedInPeriod = opportunities
                .Where(o => o.ClosedAt is { } closedAt && (from is null || closedAt >= clock.StartOfDayUtc(from.Value)))
                .ToList();

            return new Result(
                query.Period,
                from,
                WinRateOf(closedInPeriod),
                Averages(inPeriod.Where(o => o.Status == StageStatus.Won), valuation),
                Averages(inPeriod, valuation),
                PipelineOf(open, valuation),
                MrrOf(opportunities.Where(o => o.Status == StageStatus.Won), today),
                LostReasonsOf(closedInPeriod),
                openRequests,
                WeeklyIntakeOf(opportunities, today));
        }

        // The last IntakeWeeks ISO weeks up to and including the current one, weeks without requests as 0.
        private static List<WeekCount> WeeklyIntakeOf(List<Row> opportunities, DateOnly today)
        {
            var currentWeek = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var firstWeek = currentWeek.AddDays(-7 * (IntakeWeeks - 1));
            var byWeek = opportunities
                .Where(o => o.ReceivedOn >= firstWeek && o.ReceivedOn <= today)
                .CountBy(o => (o.ReceivedOn.DayNumber - firstWeek.DayNumber) / 7)
                .ToDictionary();

            return Enumerable.Range(0, IntakeWeeks)
                .Select(i =>
                {
                    var start = firstWeek.AddDays(7 * i);
                    var date = start.ToDateTime(TimeOnly.MinValue);
                    return new WeekCount(ISOWeek.GetYear(date), ISOWeek.GetWeekOfYear(date), start, byWeek.GetValueOrDefault(i));
                })
                .ToList();
        }

        private static DateOnly? StartOf(Period period, DateOnly today) => period switch
        {
            Period.Last3Months => today.AddMonths(-3),
            Period.Last6Months => today.AddMonths(-6),
            Period.Last12Months => today.AddMonths(-12),
            _ => null,
        };

        private static WinRate WinRateOf(List<Row> closed) => new(
            closed.Count(o => o.Status == StageStatus.Won),
            closed.Count(o => o.Status == StageStatus.Lost && o.LostReason != LostReason.DeclinedByMe),
            closed.Count(o => o.Status == StageStatus.Lost && o.LostReason == LostReason.DeclinedByMe));

        // Most frequent reason first; ties in the order of the enum, requests without reason last.
        private static List<LostReasonCount> LostReasonsOf(List<Row> closed) =>
            closed
                .Where(o => o.Status == StageStatus.Lost)
                .GroupBy(o => o.LostReason)
                .Select(g => new LostReasonCount(g.Key, g.Count()))
                .OrderByDescending(c => c.Count)
                .ThenBy(c => c.Reason is null)
                .ThenBy(c => c.Reason)
                .ToList();

        private static List<RateAverage> Averages(IEnumerable<Row> opportunities, ValuationSettings valuation) =>
            opportunities
                .Select(o => (o.Pricing?.Currency, Rate: OpportunityValuation.HourlyRate(o.Pricing, o.RemotePercentage, valuation)))
                .Where(r => r.Rate is not null)
                .GroupBy(r => r.Currency!, StringComparer.Ordinal)
                .Select(g => new RateAverage(g.Key, decimal.Round(g.Average(r => r.Rate!.Value), 2, MidpointRounding.AwayFromZero), g.Count()))
                .OrderByDescending(a => a.Count)
                .ThenBy(a => a.Currency, StringComparer.Ordinal)
                .ToList();

        private static PipelineValue PipelineOf(List<Row> open, ValuationSettings valuation)
        {
            var values = open
                .Select(o => (o.Pricing?.Currency, Value: OpportunityValuation.EstimatedValue(o.Pricing, o.Duration, o.Utilization, o.RemotePercentage, valuation)))
                .ToList();

            var totals = Totals(values.Where(v => v.Value is not null).Select(v => (v.Currency!, v.Value!.Value)));
            return new PipelineValue(totals, open.Count, values.Count(v => v.Value is null));
        }

        private RecurringRevenue MrrOf(IEnumerable<Row> won, DateOnly today)
        {
            var running = won
                .Where(o => o.Pricing is { Model: PricingModel.Retainer }
                    && WonOn(o) is { } wonOn
                    && OpportunityValuation.IsRunning(o.StartDate, o.Duration, wonOn, today))
                .ToList();

            return new RecurringRevenue(Totals(running.Select(o => (o.Pricing!.Currency, o.Pricing.Amount))), running.Count);
        }

        // The won date is only needed without start date; a won row without ClosedAt (inconsistent data) then has no term.
        private DateOnly? WonOn(Row row) => row.ClosedAt is { } closedAt
            ? DateOnly.FromDateTime(clock.ToLocal(closedAt).DateTime)
            : row.StartDate;

        private static List<MoneyTotal> Totals(IEnumerable<(string Currency, decimal Amount)> amounts) =>
            amounts
                .GroupBy(a => a.Currency, StringComparer.Ordinal)
                .Select(g => new MoneyTotal(g.Key, decimal.Round(g.Sum(a => a.Amount), 2, MidpointRounding.AwayFromZero)))
                .OrderBy(t => t.Currency, StringComparer.Ordinal)
                .ToList();

        private sealed record Row(
            Guid StageId,
            StageStatus Status,
            Pricing? Pricing,
            Duration? Duration,
            int? Utilization,
            int? RemotePercentage,
            DateOnly? StartDate,
            DateOnly ReceivedOn,
            DateTimeOffset? ClosedAt,
            LostReason? LostReason);
    }
}
