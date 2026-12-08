using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MudBlazor.Services;
using NSubstitute;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.ActivitySummaries;
using SoloCrm.Application.Features.Timeline;
using SoloCrm.Web.Components.Shared;

namespace SoloCrm.Web.Tests.Components.Shared;

public sealed class ActivitySummaryCardTests : BunitContext
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly Guid _recordId = Guid.CreateVersion7();
    private readonly IActivitySummaryAvailability _availability = Substitute.For<IActivitySummaryAvailability>();
    private readonly IQueryHandler<GetActivitySummary.Query, GetActivitySummary.Result> _get =
        Substitute.For<IQueryHandler<GetActivitySummary.Query, GetActivitySummary.Result>>();
    private readonly ICommandHandler<RefreshActivitySummary.Command, RefreshActivitySummary.Result> _refresh =
        Substitute.For<ICommandHandler<RefreshActivitySummary.Command, RefreshActivitySummary.Result>>();

    public ActivitySummaryCardTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_availability);
        Services.AddSingleton(_get);
        Services.AddSingleton(_refresh);
        Services.AddSingleton(new AppClock(new FakeTimeProvider(Now), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
        _availability.IsAvailable.Returns(true);
    }

    private static GetActivitySummary.Summary Summary(string text = "**Stand:** Angebot verschickt.", int count = 3) =>
        new(text, Now.AddDays(-1), count);

    private void Returns(GetActivitySummary.Summary? summary, bool isStale, bool hasActivities = true) =>
        _get.Handle(Arg.Any<GetActivitySummary.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetActivitySummary.Result>.Success(new GetActivitySummary.Result(summary, isStale, hasActivities)));

    private void ReturnsInOrder(GetActivitySummary.Result first, params GetActivitySummary.Result[] next) =>
        _get.Handle(Arg.Any<GetActivitySummary.Query>(), Arg.Any<CancellationToken>()).Returns(
            Result<GetActivitySummary.Result>.Success(first),
            [.. next.Select(Result<GetActivitySummary.Result>.Success)]);

    private void Refreshes(GetActivitySummary.Summary? summary) =>
        _refresh.Handle(Arg.Any<RefreshActivitySummary.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<RefreshActivitySummary.Result>.Success(new RefreshActivitySummary.Result(summary)));

    private IRenderedComponent<ActivitySummaryCard> RenderCard() =>
        Render<ActivitySummaryCard>(p => p
            .Add(c => c.RecordType, TimelineRecordType.Contact)
            .Add(c => c.RecordId, _recordId));

    [Fact]
    public void Render_NotConfigured_ShowsNothingAndQueriesNothing()
    {
        _availability.IsAvailable.Returns(false);

        var card = RenderCard();

        card.FindAll("[data-test=summary-card]").Should().BeEmpty();
        _get.ReceivedCalls().Should().BeEmpty();
        _refresh.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public void Render_NoActivities_ShowsNothing()
    {
        Returns(null, isStale: false, hasActivities: false);

        var card = RenderCard();

        card.FindAll("[data-test=summary-card]").Should().BeEmpty();
        _refresh.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public void Render_UpToDateSummary_ShowsItWithoutCallingTheModel()
    {
        Returns(Summary(), isStale: false);

        var card = RenderCard();

        card.Find("[data-test=summary-text]").InnerHtml.Should().Contain("<strong>Stand:</strong> Angebot verschickt.");
        card.Markup.Should().Contain("KI-Zusammenfassung aus 3 Aktivitäten");
        _refresh.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public void Render_StaleSummary_WritesItAnewAutomatically()
    {
        ReturnsInOrder(
            new GetActivitySummary.Result(Summary("Alt."), true, true),
            new GetActivitySummary.Result(Summary("Neu.", 4), false, true));
        Refreshes(Summary("Neu.", 4));

        var card = RenderCard();

        card.WaitForAssertion(() => card.Find("[data-test=summary-text]").TextContent.Should().Contain("Neu."));
        _refresh.Received(1).Handle(
            new RefreshActivitySummary.Command(TimelineRecordType.Contact, _recordId, Force: false), Arg.Any<CancellationToken>());
        card.FindAll("[data-test=summary-stale]").Should().BeEmpty();
    }

    [Fact]
    public void Render_ModelFails_ShowsTheErrorAndKeepsTheOldSummary()
    {
        Returns(Summary("Alt."), isStale: true);
        _refresh.Handle(Arg.Any<RefreshActivitySummary.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<RefreshActivitySummary.Result>.Failure(RefreshActivitySummary.Failed("Das Modell ist gerade nicht verfügbar.")));

        var card = RenderCard();

        card.WaitForAssertion(() => card.Find("[data-test=summary-error]").TextContent.Should().Contain("nicht verfügbar"));
        card.Find("[data-test=summary-text]").TextContent.Should().Contain("Alt.");
    }

    [Fact]
    public void Click_Refresh_ForcesANewSummary()
    {
        ReturnsInOrder(
            new GetActivitySummary.Result(Summary("Alt."), false, true),
            new GetActivitySummary.Result(Summary("Neu."), false, true));
        Refreshes(Summary("Neu."));
        var card = RenderCard();

        card.Find("[data-test=summary-refresh]").Click();

        card.WaitForAssertion(() => card.Find("[data-test=summary-text]").TextContent.Should().Contain("Neu."));
        _refresh.Received(1).Handle(
            new RefreshActivitySummary.Command(TimelineRecordType.Contact, _recordId, Force: true), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_ActivitiesChangedDuringTheRefresh_StaysStale()
    {
        // The handler stores the fingerprint from before the call, so the state read afterwards is still stale.
        ReturnsInOrder(
            new GetActivitySummary.Result(Summary("Alt."), true, true),
            new GetActivitySummary.Result(Summary("Neu."), true, true));
        Refreshes(Summary("Neu."));

        var card = RenderCard();

        card.WaitForAssertion(() => card.Find("[data-test=summary-text]").TextContent.Should().Contain("Neu."));
        card.Find("[data-test=summary-stale]").TextContent.Should().Contain("neue oder geänderte Aktivitäten");
        _refresh.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task CheckAsync_FirstActivityLogged_SaysThereIsNoSummaryYet()
    {
        Returns(null, isStale: false, hasActivities: false);
        var card = RenderCard();
        Returns(null, isStale: true);

        await card.InvokeAsync(() => card.Instance.CheckAsync());

        card.Find("[data-test=summary-stale]").TextContent.Should().Contain("Noch keine Zusammenfassung");
        card.FindAll("[data-test=summary-text]").Should().BeEmpty();
        _refresh.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task CheckAsync_ActivitiesChanged_MarksTheSummaryAsStaleWithoutCallingTheModel()
    {
        Returns(Summary(), isStale: false);
        var card = RenderCard();
        Returns(Summary(), isStale: true);

        await card.InvokeAsync(() => card.Instance.CheckAsync());

        card.Find("[data-test=summary-stale]").TextContent.Should().Contain("neue oder geänderte Aktivitäten");
        _refresh.ReceivedCalls().Should().BeEmpty();
    }
}
