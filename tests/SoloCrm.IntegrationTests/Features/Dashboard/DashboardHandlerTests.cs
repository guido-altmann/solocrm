using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Dashboard;
using SoloCrm.Application.Features.Opportunities;
using SoloCrm.Application.Features.Pipeline;
using SoloCrm.Domain.Opportunities;
using SoloCrm.Infrastructure.Persistence.Seeding;

namespace SoloCrm.IntegrationTests.Features.Dashboard;

public sealed class DashboardHandlerTests(PostgresFixture postgres) : HandlerTest(postgres)
{
    [Fact]
    public async Task GetDashboard_MixedRequests_ComputesKeyFigures()
    {
        await CreateAsync(new CreateOpportunity.Command("Open hourly", PricingModel: PricingModel.Hourly, Amount: 100m,
            DurationValue: 1, DurationUnit: DurationUnit.Months));
        await CreateAsync(new CreateOpportunity.Command("Open without duration", PricingModel: PricingModel.Hourly, Amount: 90m));
        await CreateAsync(new CreateOpportunity.Command("Open fixed", PricingModel: PricingModel.FixedPrice, Amount: 5_000m, Currency: "CHF"));
        await WinAsync(new CreateOpportunity.Command("Won daily", PricingModel: PricingModel.Daily, Amount: 800m));
        await WinAsync(new CreateOpportunity.Command("Running retainer", PricingModel: PricingModel.Retainer, Amount: 2_500m,
            DurationValue: 6, DurationUnit: DurationUnit.Months));
        await WinAsync(new CreateOpportunity.Command("Ended retainer", PricingModel: PricingModel.Retainer, Amount: 1_000m,
            StartDate: new DateOnly(2026, 1, 1), DurationValue: 3, DurationUnit: DurationUnit.Months));
        await LoseAsync(new CreateOpportunity.Command("Lost", PricingModel: PricingModel.Hourly, Amount: 80m), LostReason.Price);
        await LoseAsync(new CreateOpportunity.Command("Declined", PricingModel: PricingModel.Hourly, Amount: 120m), LostReason.DeclinedByMe);
        var archived = await WinAsync(new CreateOpportunity.Command("Archived", PricingModel: PricingModel.Hourly, Amount: 200m));
        await SendAsync<ArchiveOpportunity.Command, ArchiveOpportunity.Result>(new ArchiveOpportunity.Command(archived));

        var dashboard = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query())).Value;

        dashboard.Period.Should().Be(GetDashboard.Period.Last12Months);
        dashboard.From.Should().Be(new DateOnly(2025, 9, 29));
        dashboard.WinRate.Should().Be(new GetDashboard.WinRate(Won: 3, Lost: 1, DeclinedByMe: 1));
        dashboard.WinRate.Rate.Should().Be(0.75m);
        dashboard.WonHourlyRates.Should().Equal(new GetDashboard.RateAverage("EUR", 100m, 1));
        dashboard.AllHourlyRates.Should().Equal(new GetDashboard.RateAverage("EUR", 98m, 5));
        dashboard.Pipeline.Should().BeEquivalentTo(new GetDashboard.PipelineValue(
            [new GetDashboard.MoneyTotal("CHF", 5_000m), new GetDashboard.MoneyTotal("EUR", 16_000m)], OpenCount: 3, WithoutValueCount: 1));
        dashboard.Mrr.Should().BeEquivalentTo(new GetDashboard.RecurringRevenue([new GetDashboard.MoneyTotal("EUR", 2_500m)], RetainerCount: 1));
        dashboard.LostReasons.Should().Equal(
            new GetDashboard.LostReasonCount(LostReason.Price, 1),
            new GetDashboard.LostReasonCount(LostReason.DeclinedByMe, 1));
    }

    [Fact]
    public async Task GetDashboard_LostRequests_GroupsByReasonMostFrequentFirst()
    {
        await LoseAsync(new CreateOpportunity.Command("Old"), LostReason.Price);
        Time.Advance(TimeSpan.FromDays(120));
        await LoseAsync(new CreateOpportunity.Command("A"), LostReason.Timing);
        await LoseAsync(new CreateOpportunity.Command("B"), LostReason.NoResponse);
        await LoseAsync(new CreateOpportunity.Command("C"), LostReason.NoResponse);
        await WinAsync(new CreateOpportunity.Command("Won"));

        var recent = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query(GetDashboard.Period.Last3Months))).Value;
        var all = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query(GetDashboard.Period.All))).Value;

        recent.LostReasons.Should().Equal(
            new GetDashboard.LostReasonCount(LostReason.NoResponse, 2),
            new GetDashboard.LostReasonCount(LostReason.Timing, 1));
        all.LostReasons.Should().Equal(
            new GetDashboard.LostReasonCount(LostReason.NoResponse, 2),
            new GetDashboard.LostReasonCount(LostReason.Price, 1),
            new GetDashboard.LostReasonCount(LostReason.Timing, 1));
    }

    [Fact]
    public async Task GetDashboard_Period_CountsOnlyRequestsOfThePeriod()
    {
        await WinAsync(new CreateOpportunity.Command("Old", PricingModel: PricingModel.Hourly, Amount: 80m));
        Time.Advance(TimeSpan.FromDays(120));
        await LoseAsync(new CreateOpportunity.Command("Recent", PricingModel: PricingModel.Hourly, Amount: 100m), LostReason.Timing);

        var recent = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query(GetDashboard.Period.Last3Months))).Value;
        var all = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query(GetDashboard.Period.All))).Value;

        recent.WinRate.Should().Be(new GetDashboard.WinRate(Won: 0, Lost: 1, DeclinedByMe: 0));
        recent.WinRate.Rate.Should().Be(0m);
        recent.WonHourlyRates.Should().BeEmpty();
        recent.AllHourlyRates.Should().Equal(new GetDashboard.RateAverage("EUR", 100m, 1));
        all.From.Should().BeNull();
        all.WinRate.Should().Be(new GetDashboard.WinRate(Won: 1, Lost: 1, DeclinedByMe: 0));
        all.WonHourlyRates.Should().Equal(new GetDashboard.RateAverage("EUR", 80m, 1));
        all.AllHourlyRates.Should().Equal(new GetDashboard.RateAverage("EUR", 90m, 2));
    }

    [Fact]
    public async Task GetDashboard_NoRequests_ReturnsEmptyFigures()
    {
        var dashboard = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query())).Value;

        dashboard.WinRate.Rate.Should().BeNull();
        dashboard.WonHourlyRates.Should().BeEmpty();
        dashboard.Pipeline.Should().BeEquivalentTo(new GetDashboard.PipelineValue([], 0, 0));
        dashboard.Mrr.Totals.Should().BeEmpty();
        dashboard.LostReasons.Should().BeEmpty();
    }

    [Fact]
    public async Task GetDashboard_UnknownPeriod_ReturnsValidationError()
    {
        var result = await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query((GetDashboard.Period)42));

        result.Error.Should().BeOfType<ValidationError>();
    }

    [Fact]
    public async Task GetDashboard_OpenRequestsAndIntake_CountsByStageAndCalendarWeek()
    {
        // Today is Tuesday, 2026-09-29 (KW 40); the eight weeks start on Monday, 2026-08-10 (KW 33).
        await CreateAsync(new CreateOpportunity.Command("A", StageId: DefaultStages.Applied));
        await CreateAsync(new CreateOpportunity.Command("B", StageId: DefaultStages.Applied, ReceivedOn: new DateOnly(2026, 9, 28)));
        await CreateAsync(new CreateOpportunity.Command("C", StageId: DefaultStages.InTalks, ReceivedOn: new DateOnly(2026, 9, 27)));
        await CreateAsync(new CreateOpportunity.Command("Before window", ReceivedOn: new DateOnly(2026, 8, 9)));
        await WinAsync(new CreateOpportunity.Command("Won", ReceivedOn: new DateOnly(2026, 8, 10)));
        var archived = await CreateAsync(new CreateOpportunity.Command("Archived", StageId: DefaultStages.Applied));
        await SendAsync<ArchiveOpportunity.Command, ArchiveOpportunity.Result>(new ArchiveOpportunity.Command(archived));

        var dashboard = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query(GetDashboard.Period.Last3Months))).Value;

        dashboard.Open.Count.Should().Be(4);
        dashboard.Open.Stages.Select(s => (s.StageId, s.Name, s.Count)).Should().Equal(
            (DefaultStages.New, "Neu", 1),
            (DefaultStages.Applied, "Beworben", 2),
            (DefaultStages.InTalks, "Im Gespräch", 1),
            (DefaultStages.Offer, "Angebot", 0));
        dashboard.WeeklyIntake.Should().HaveCount(GetDashboard.IntakeWeeks);
        dashboard.WeeklyIntake.Select(w => w.Week).Should().Equal(33, 34, 35, 36, 37, 38, 39, 40);
        dashboard.WeeklyIntake[0].Start.Should().Be(new DateOnly(2026, 8, 10));
        dashboard.WeeklyIntake[^1].Should().Be(new GetDashboard.WeekCount(2026, 40, new DateOnly(2026, 9, 28), 2));
        dashboard.WeeklyIntake.Select(w => w.Count).Should().Equal(1, 0, 0, 0, 0, 0, 1, 2);
    }

    [Fact]
    public async Task GetDashboard_AfterMidnightOnMondayInBerlin_StartsNewWeek()
    {
        Time.SetUtcNow(new DateTimeOffset(2026, 10, 4, 22, 30, 0, TimeSpan.Zero)); // Monday, 00:30 in Berlin (CEST)

        var dashboard = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query())).Value;

        dashboard.WeeklyIntake[^1].Should().Be(new GetDashboard.WeekCount(2026, 41, new DateOnly(2026, 10, 5), 0));
    }

    [Fact]
    public async Task GetDashboard_WeekAcrossNewYear_UsesIsoWeekYear()
    {
        Time.SetUtcNow(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero)); // Friday, KW 53 of 2026

        var dashboard = (await QueryAsync<GetDashboard.Query, GetDashboard.Result>(new GetDashboard.Query())).Value;

        dashboard.WeeklyIntake[^1].Should().Be(new GetDashboard.WeekCount(2026, 53, new DateOnly(2026, 12, 28), 0));
        dashboard.WeeklyIntake[0].Week.Should().Be(46);
    }

    private async Task<Guid> CreateAsync(CreateOpportunity.Command command)
    {
        var result = await SendAsync<CreateOpportunity.Command, CreateOpportunity.Result>(command);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Message : null);
        return result.Value.Id;
    }

    private async Task<Guid> WinAsync(CreateOpportunity.Command command)
    {
        var id = await CreateAsync(command);
        (await SendAsync<MoveOpportunity.Command, MoveOpportunity.Result>(new MoveOpportunity.Command(id, DefaultStages.Won)))
            .IsSuccess.Should().BeTrue();
        return id;
    }

    private async Task LoseAsync(CreateOpportunity.Command command, LostReason reason)
    {
        var id = await CreateAsync(command);
        (await SendAsync<MoveOpportunity.Command, MoveOpportunity.Result>(new MoveOpportunity.Command(id, DefaultStages.Lost, reason)))
            .IsSuccess.Should().BeTrue();
    }
}
