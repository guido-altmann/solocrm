namespace SoloCrm.Domain.Opportunities;

/// <summary>
/// Calculates the derived values of an opportunity (SPEC 2.3, ADR-011). Never persisted.
/// </summary>
public static class OpportunityValuation
{
    private const int FullUtilization = 100;

    /// <summary>
    /// Estimated total value, or <c>null</c> if it cannot be calculated (no pricing; hourly/daily rate without duration).
    /// </summary>
    /// <remarks>
    /// Hourly: amount × hours/day × working days × utilization; daily: amount × working days × utilization;
    /// fixed price: amount; retainer: amount × months (without duration: × <see cref="ValuationSettings.RetainerValuationMonths"/>).
    /// Missing utilization counts as 100 %. With an on-site rate, hourly and daily rates use
    /// <see cref="Pricing.BlendedAmount"/> weighted by <paramref name="remotePercentage"/> (SOL-17).
    /// </remarks>
    public static decimal? EstimatedValue(
        Pricing? pricing,
        Duration? duration,
        int? utilization,
        int? remotePercentage,
        ValuationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (pricing is null)
        {
            return null;
        }

        var utilizationFactor = (utilization ?? FullUtilization) / (decimal)FullUtilization;

        return pricing.Model switch
        {
            PricingModel.Hourly => duration is null
                ? null
                : pricing.BlendedAmount(remotePercentage) * settings.HoursPerDay * duration.ToWorkingDays() * utilizationFactor,
            PricingModel.Daily => duration is null
                ? null
                : pricing.BlendedAmount(remotePercentage) * duration.ToWorkingDays() * utilizationFactor,
            PricingModel.FixedPrice => pricing.Amount,
            _ => pricing.Amount * (duration?.ToMonths() ?? settings.RetainerValuationMonths),
        };
    }

    /// <summary>Monthly recurring revenue: the monthly amount of a retainer, otherwise <c>null</c>.</summary>
    public static decimal? MonthlyRecurringValue(Pricing? pricing) =>
        pricing is { Model: PricingModel.Retainer } ? pricing.Amount : null;

    /// <summary>
    /// Rate normalized to an hourly rate (dashboard, SOL-10): hourly rate as given, daily rate divided by
    /// <see cref="ValuationSettings.HoursPerDay"/>; with an on-site rate the blend by <paramref name="remotePercentage"/>
    /// (SOL-17); fixed price, retainer and no pricing → <c>null</c>.
    /// </summary>
    public static decimal? HourlyRate(Pricing? pricing, int? remotePercentage, ValuationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return pricing?.Model switch
        {
            PricingModel.Hourly => pricing.BlendedAmount(remotePercentage),
            PricingModel.Daily => pricing.BlendedAmount(remotePercentage) / settings.HoursPerDay,
            _ => null,
        };
    }

    /// <summary>
    /// Whether a won retainer is running on <paramref name="today"/> and therefore counts towards the MRR (SOL-10).
    /// It runs from the start date (without one: from the day it was won) for <see cref="Duration.ToMonths"/> months,
    /// end exclusive; without duration it is open-ended.
    /// </summary>
    public static bool IsRunning(DateOnly? startDate, Duration? duration, DateOnly wonOn, DateOnly today)
    {
        var start = startDate ?? wonOn;
        if (today < start)
        {
            return false;
        }

        return duration is null || today < start.AddMonths(duration.ToMonths());
    }
}
