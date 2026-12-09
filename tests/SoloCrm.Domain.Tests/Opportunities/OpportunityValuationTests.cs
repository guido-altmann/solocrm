using SoloCrm.Domain.Opportunities;

namespace SoloCrm.Domain.Tests.Opportunities;

/// <summary>
/// EstimatedValue for all four pricing models × duration units × missing values (SPEC 2.3), default settings 8 h/day, 12 months.
/// </summary>
public sealed class OpportunityValuationTests
{
    private static readonly ValuationSettings Settings = ValuationSettings.Default;

    public static TheoryData<PricingModel, decimal, int?, DurationUnit?, int?, decimal?> Cases => new()
    {
        // Hourly: amount × 8 h × working days × utilization
        { PricingModel.Hourly, 100m, 10, DurationUnit.Days, null, 8_000m },
        { PricingModel.Hourly, 100m, 2, DurationUnit.Weeks, null, 8_000m },
        { PricingModel.Hourly, 100m, 3, DurationUnit.Months, null, 48_000m },
        { PricingModel.Hourly, 100m, 1, DurationUnit.Months, 50, 8_000m },
        { PricingModel.Hourly, 95m, 4, DurationUnit.Weeks, 80, 12_160m },
        { PricingModel.Hourly, 100m, 1, DurationUnit.Days, 0, 0m },
        { PricingModel.Hourly, 100m, null, null, null, null },
        { PricingModel.Hourly, 100m, null, null, 80, null },

        // Daily: amount × working days × utilization
        { PricingModel.Daily, 800m, 10, DurationUnit.Days, null, 8_000m },
        { PricingModel.Daily, 800m, 4, DurationUnit.Weeks, null, 16_000m },
        { PricingModel.Daily, 800m, 2, DurationUnit.Months, null, 32_000m },
        { PricingModel.Daily, 800m, 1, DurationUnit.Weeks, 60, 2_400m },
        { PricingModel.Daily, 800m, null, null, null, null },

        // Fixed price: amount, independent of duration and utilization
        { PricingModel.FixedPrice, 8_000m, null, null, null, 8_000m },
        { PricingModel.FixedPrice, 8_000m, 3, DurationUnit.Months, 50, 8_000m },
        { PricingModel.FixedPrice, 8_000m, 10, DurationUnit.Days, null, 8_000m },

        // Retainer: amount × months; days/weeks → working days / 20 rounded up; no duration → 12 months
        { PricingModel.Retainer, 2_500m, null, null, null, 30_000m },
        { PricingModel.Retainer, 2_500m, 3, DurationUnit.Months, null, 7_500m },
        { PricingModel.Retainer, 2_500m, 20, DurationUnit.Days, null, 2_500m },
        { PricingModel.Retainer, 2_500m, 21, DurationUnit.Days, null, 5_000m },
        { PricingModel.Retainer, 2_500m, 4, DurationUnit.Weeks, null, 2_500m },
        { PricingModel.Retainer, 2_500m, 5, DurationUnit.Weeks, null, 5_000m },
        { PricingModel.Retainer, 2_500m, 6, DurationUnit.Months, 50, 15_000m },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void EstimatedValue_ModelDurationAndUtilization_MatchesFormula(
        PricingModel model,
        decimal amount,
        int? durationValue,
        DurationUnit? durationUnit,
        int? utilization,
        decimal? expected)
    {
        var duration = durationValue is { } value ? Duration.Create(value, durationUnit!.Value) : null;

        var result = OpportunityValuation.EstimatedValue(Pricing.Create(model, amount), duration, utilization, null, Settings);

        result.Should().Be(expected);
    }

    [Fact]
    public void EstimatedValue_NoPricing_ReturnsNull()
    {
        OpportunityValuation.EstimatedValue(null, Duration.Create(3, DurationUnit.Months), 100, null, Settings).Should().BeNull();
    }

    [Fact]
    public void EstimatedValue_CustomHoursPerDay_UsesSetting()
    {
        var result = OpportunityValuation.EstimatedValue(
            Pricing.Create(PricingModel.Hourly, 100m), Duration.Create(10, DurationUnit.Days), null, null, new ValuationSettings(7.5m, 12));

        result.Should().Be(7_500m);
    }

    [Fact]
    public void EstimatedValue_RetainerWithoutDuration_UsesValuationMonthsSetting()
    {
        var result = OpportunityValuation.EstimatedValue(Pricing.Create(PricingModel.Retainer, 2_500m), null, null, null, new ValuationSettings(8m, 6));

        result.Should().Be(15_000m);
    }

    [Theory]
    [InlineData(PricingModel.Hourly, 100, 120, 100, null, 8_000)]
    [InlineData(PricingModel.Hourly, 100, 120, 0, null, 9_600)]
    [InlineData(PricingModel.Hourly, 100, 120, 60, null, 8_640)]
    [InlineData(PricingModel.Hourly, 100, 120, 60, 50, 4_320)]
    [InlineData(PricingModel.Hourly, 100, 120, null, null, 8_000)]
    [InlineData(PricingModel.Daily, 800, 1_000, 75, null, 8_500)]
    [InlineData(PricingModel.Daily, 800, 1_000, null, null, 8_000)]
    public void EstimatedValue_OnSiteRate_BlendsByRemotePercentage(
        PricingModel model, int remote, int onSite, int? remotePercentage, int? utilization, int expected)
    {
        var result = OpportunityValuation.EstimatedValue(
            Pricing.Create(model, remote, onSiteAmount: onSite), Duration.Create(10, DurationUnit.Days), utilization, remotePercentage, Settings);

        result.Should().Be(expected);
    }

    [Fact]
    public void EstimatedValue_RemotePercentageWithoutOnSiteRate_UsesAmount()
    {
        var result = OpportunityValuation.EstimatedValue(
            Pricing.Create(PricingModel.Hourly, 100m), Duration.Create(10, DurationUnit.Days), null, 30, Settings);

        result.Should().Be(8_000m);
    }

    [Theory]
    [InlineData(PricingModel.Retainer, 2_500)]
    [InlineData(PricingModel.Hourly, null)]
    [InlineData(PricingModel.Daily, null)]
    [InlineData(PricingModel.FixedPrice, null)]
    public void MonthlyRecurringValue_Model_OnlyRetainerHasMrr(PricingModel model, int? expected)
    {
        OpportunityValuation.MonthlyRecurringValue(Pricing.Create(model, 2_500m)).Should().Be(expected);
    }

    [Fact]
    public void MonthlyRecurringValue_NoPricing_ReturnsNull()
    {
        OpportunityValuation.MonthlyRecurringValue(null).Should().BeNull();
    }

    [Theory]
    [InlineData(PricingModel.Hourly, 95, "8", 95)]
    [InlineData(PricingModel.Daily, 760, "8", 95)]
    [InlineData(PricingModel.Daily, 750, "7.5", 100)]
    [InlineData(PricingModel.FixedPrice, 8_000, "8", null)]
    [InlineData(PricingModel.Retainer, 2_500, "8", null)]
    public void HourlyRate_Model_NormalizesToHourlyRate(PricingModel model, int amount, string hoursPerDay, int? expected)
    {
        var settings = new ValuationSettings(decimal.Parse(hoursPerDay, System.Globalization.CultureInfo.InvariantCulture), 12);

        OpportunityValuation.HourlyRate(Pricing.Create(model, amount), null, settings).Should().Be(expected);
    }

    [Fact]
    public void HourlyRate_NoPricing_ReturnsNull()
    {
        OpportunityValuation.HourlyRate(null, null, Settings).Should().BeNull();
    }

    [Theory]
    [InlineData(PricingModel.Hourly, 100, 120, 50, 110)]
    [InlineData(PricingModel.Hourly, 100, 120, null, 100)]
    [InlineData(PricingModel.Daily, 800, 960, 0, 120)]
    public void HourlyRate_OnSiteRate_BlendsByRemotePercentage(PricingModel model, int remote, int onSite, int? remotePercentage, int expected)
    {
        OpportunityValuation.HourlyRate(Pricing.Create(model, remote, onSiteAmount: onSite), remotePercentage, Settings).Should().Be(expected);
    }

    public static TheoryData<string?, int?, DurationUnit?, string, string, bool> RunningCases => new()
    {
        // start date, duration, won on, today → running
        { "2026-10-01", 3, DurationUnit.Months, "2026-09-15", "2026-10-01", true },
        { "2026-10-01", 3, DurationUnit.Months, "2026-09-15", "2026-12-31", true },
        { "2026-10-01", 3, DurationUnit.Months, "2026-09-15", "2027-01-01", false },
        { "2026-10-01", 3, DurationUnit.Months, "2026-09-15", "2026-09-30", false },
        { "2026-10-01", null, null, "2026-09-15", "2030-01-01", true },
        { null, 1, DurationUnit.Months, "2026-09-15", "2026-09-15", true },
        { null, 1, DurationUnit.Months, "2026-09-15", "2026-10-15", false },
        { null, null, null, "2026-09-15", "2026-09-14", false },
        // days and weeks are rounded up to whole months like in EstimatedValue
        { "2026-10-01", 21, DurationUnit.Days, "2026-09-15", "2026-11-30", true },
        { "2026-10-01", 4, DurationUnit.Weeks, "2026-09-15", "2026-11-01", false },
    };

    [Theory]
    [MemberData(nameof(RunningCases))]
    public void IsRunning_StartDurationAndToday_MatchesTerm(
        string? startDate, int? durationValue, DurationUnit? durationUnit, string wonOn, string today, bool expected)
    {
        var duration = durationValue is { } value ? Duration.Create(value, durationUnit!.Value) : null;

        var result = OpportunityValuation.IsRunning(
            startDate is null ? null : DateOnly.Parse(startDate, System.Globalization.CultureInfo.InvariantCulture),
            duration,
            DateOnly.Parse(wonOn, System.Globalization.CultureInfo.InvariantCulture),
            DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture));

        result.Should().Be(expected);
    }
}
