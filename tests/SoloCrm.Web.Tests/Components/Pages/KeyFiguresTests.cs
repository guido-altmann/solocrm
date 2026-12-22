using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Dashboard;
using SoloCrm.Domain.Opportunities;
using SoloCrm.Web.Components.Pages.Dashboard;

namespace SoloCrm.Web.Tests.Components.Pages;

public sealed class KeyFiguresTests : BunitContext
{
    private readonly IQueryHandler<GetDashboard.Query, GetDashboard.Result> _dashboard =
        Substitute.For<IQueryHandler<GetDashboard.Query, GetDashboard.Result>>();

    public KeyFiguresTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_dashboard);
    }

    [Fact]
    public void Render_Result_ShowsFormattedKeyFigures()
    {
        Returns(new GetDashboard.Result(
            GetDashboard.Period.Last12Months,
            new DateOnly(2025, 12, 1),
            new GetDashboard.WinRate(Won: 3, Lost: 1, DeclinedByMe: 2),
            [new GetDashboard.RateAverage("EUR", 97.5m, 4)],
            [new GetDashboard.RateAverage("EUR", 95m, 9), new GetDashboard.RateAverage("CHF", 120m, 1)],
            new GetDashboard.PipelineValue([new GetDashboard.MoneyTotal("CHF", 5_000m), new GetDashboard.MoneyTotal("EUR", 46_000.4m)], 5, 1),
            new GetDashboard.RecurringRevenue([new GetDashboard.MoneyTotal("EUR", 2_500m)], 1),
            [new GetDashboard.LostReasonCount(LostReason.Price, 2), new GetDashboard.LostReasonCount(LostReason.DeclinedByMe, 1)],
            new GetDashboard.OpenRequests(5, [new GetDashboard.StageCount(Guid.CreateVersion7(), "Beworben", 5)]),
            []));

        var page = Render<KeyFigures>();

        page.Find("[data-test=period-hint]").TextContent.Should().Be("seit 01.12.2025");
        page.Find("[data-figure=win-rate]").TextContent.Should()
            .Contain("75 %").And.Contain("3 gewonnen · 1 verloren").And.Contain("2 von mir abgelehnt (nicht gezählt)");
        page.Find("[data-figure=hourly-rate]").TextContent.Should()
            .Contain("97,50 €/h").And.Contain("aus 4 gewonnenen Anfragen").And.Contain("Alle Anfragen: 95 €/h · 120 CHF/h (10)");
        page.FindAll("[data-figure=pipeline] [data-test=value]").Select(e => e.TextContent).Should().Equal("5.000 CHF", "46.000 €");
        page.Find("[data-figure=pipeline]").TextContent.Should().Contain("5 offene Anfragen").And.Contain("davon 1 ohne Wert");
        page.Find("[data-figure=mrr]").TextContent.Should().Contain("2.500 €/Monat").And.Contain("1 laufender Retainer");
        page.FindComponent<LostReasonChart>().Instance.Reasons.Should().HaveCount(2);
        page.FindComponent<OpenRequestsCard>().Instance.Open.Count.Should().Be(5);
    }

    [Fact]
    public void Render_NoData_ShowsPlaceholders()
    {
        Returns(new GetDashboard.Result(
            GetDashboard.Period.All,
            null,
            new GetDashboard.WinRate(0, 0, 0),
            [],
            [],
            new GetDashboard.PipelineValue([], 0, 0),
            new GetDashboard.RecurringRevenue([], 0), [], NoOpenRequests, []));

        var page = Render<KeyFigures>();

        page.Find("[data-test=period-hint]").TextContent.Should().Be("gesamter Zeitraum");
        page.Find("[data-figure=win-rate]").TextContent.Should().Contain("–").And.Contain("Keine abgeschlossenen Anfragen im Zeitraum")
            .And.NotContain("von mir abgelehnt");
        page.Find("[data-figure=hourly-rate]").TextContent.Should().Contain("Keine gewonnenen Anfragen");
        page.Find("[data-figure=pipeline]").TextContent.Should().Contain("0 offene Anfragen").And.NotContain("ohne Wert");
        page.Find("[data-figure=mrr]").TextContent.Should().Contain("0 laufende Retainer");
        page.Find("[data-figure=lost-reasons]").TextContent.Should().Contain("Keine verlorenen Anfragen im Zeitraum.");
    }

    [Fact]
    public async Task ChangePeriod_SelectsPeriod_ReloadsWithPeriod()
    {
        Returns(new GetDashboard.Result(GetDashboard.Period.Last12Months, null, new GetDashboard.WinRate(0, 0, 0), [], [],
            new GetDashboard.PipelineValue([], 0, 0), new GetDashboard.RecurringRevenue([], 0), [], NoOpenRequests, []));
        var page = Render<KeyFigures>();

        await page.InvokeAsync(() => page.FindComponent<MudSelect<GetDashboard.Period>>().Instance.ValueChanged.InvokeAsync(GetDashboard.Period.Last3Months));

        await _dashboard.Received(1).Handle(new GetDashboard.Query(GetDashboard.Period.Last12Months), Arg.Any<CancellationToken>());
        await _dashboard.Received(1).Handle(new GetDashboard.Query(GetDashboard.Period.Last3Months), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePeriod_EarlierLoadFinishesLast_ShowsFiguresOfLatestSelection()
    {
        var slow = new TaskCompletionSource<Result<GetDashboard.Result>>();
        _dashboard.Handle(new GetDashboard.Query(GetDashboard.Period.Last12Months), Arg.Any<CancellationToken>())
            .Returns(Result<GetDashboard.Result>.Success(Empty(GetDashboard.Period.Last12Months, won: 0)));
        _dashboard.Handle(new GetDashboard.Query(GetDashboard.Period.All), Arg.Any<CancellationToken>()).Returns(slow.Task);
        _dashboard.Handle(new GetDashboard.Query(GetDashboard.Period.Last3Months), Arg.Any<CancellationToken>())
            .Returns(Result<GetDashboard.Result>.Success(Empty(GetDashboard.Period.Last3Months, won: 3)));
        var page = Render<KeyFigures>();
        var select = page.FindComponent<MudSelect<GetDashboard.Period>>();

        var all = page.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(GetDashboard.Period.All));
        await page.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(GetDashboard.Period.Last3Months));
        slow.SetResult(Result<GetDashboard.Result>.Success(Empty(GetDashboard.Period.All, won: 9)));
        await all;

        page.Find("[data-figure=win-rate]").TextContent.Should().Contain("3 gewonnen");
    }

    [Fact]
    public void Render_LoadFails_ShowsErrorInsteadOfProgress()
    {
        _dashboard.Handle(Arg.Any<GetDashboard.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetDashboard.Result>.Failure(Error.Failure("dashboard.failed", "Fehler")));

        var page = Render<KeyFigures>();

        page.Find("[data-test=load-failed]").TextContent.Should().Contain("nicht geladen werden");
        page.FindAll(".mud-progress-linear").Should().BeEmpty();
    }

    [Fact]
    public void Render_WinRateAtMidpoint_RoundsHalfUp()
    {
        Returns(Empty(GetDashboard.Period.Last12Months, won: 1) with { WinRate = new GetDashboard.WinRate(1, 7, 0) });

        var page = Render<KeyFigures>();

        page.Find("[data-figure=win-rate]").TextContent.Should().Contain("13 %");
    }

    private static readonly GetDashboard.OpenRequests NoOpenRequests = new(0, []);

    private static GetDashboard.Result Empty(GetDashboard.Period period, int won) => new(period, null,
        new GetDashboard.WinRate(won, 0, 0), [], [], new GetDashboard.PipelineValue([], 0, 0), new GetDashboard.RecurringRevenue([], 0), [], NoOpenRequests, []);

    private void Returns(GetDashboard.Result result) =>
        _dashboard.Handle(Arg.Any<GetDashboard.Query>(), Arg.Any<CancellationToken>()).Returns(Result<GetDashboard.Result>.Success(result));
}
