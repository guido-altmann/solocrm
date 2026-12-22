using Bunit;
using MudBlazor.Services;
using SoloCrm.Application.Features.Dashboard;
using SoloCrm.Web.Components.Pages.Dashboard;

namespace SoloCrm.Web.Tests.Components.Pages;

public sealed class OpenRequestsCardTests : BunitContext
{
    public OpenRequestsCardTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
    }

    [Fact]
    public void Render_OpenRequestsAndWeeks_ShowsStageSplitAndWeeklyBars()
    {
        var card = Render<OpenRequestsCard>(p => p
            .Add(c => c.Open, new GetDashboard.OpenRequests(7,
            [
                Stage("Neu", 0),
                Stage("Beworben", 6),
                Stage("Im Gespräch", 1),
            ]))
            .Add(c => c.Weeks, Weeks(2, 0, 4)));

        card.Find("[data-test=value]").TextContent.Should().Be("7");
        card.FindAll("[data-test=stage]").Select(l => l.TextContent.Trim()).Should().Equal("6 Beworben", "1 Im Gespräch");
        card.FindAll(".stage-segment").Select(s => s.GetAttribute("style")).Should().Equal(
            "flex-grow: 6; background: var(--stage-2)", "flex-grow: 1; background: var(--stage-3)");

        card.Find("[data-test=intake-total]").TextContent.Should().Be("6 in 3 Wochen");
        var weeks = card.FindAll("[data-test=week]");
        weeks.Select(w => w.QuerySelector(".intake-label")!.TextContent).Should().Equal("KW 49", "KW 50", "KW 51");
        weeks.Select(w => w.QuerySelector(".intake-bar")?.GetAttribute("style")).Should().Equal("height: 50%", null, "height: 100%");
        weeks.Select(w => w.ClassList.Contains("current")).Should().Equal(false, false, true);
        weeks[2].GetAttribute("title").Should().Be("KW 51 (14.12.2026 – 20.12.2026): 4 Anfragen, laufende Woche");
        weeks[0].TextContent.Should().Contain(": 2 Anfragen");
    }

    [Fact]
    public void Render_MoreThanEightOpenStages_FoldsRestIntoOther()
    {
        var stages = Enumerable.Range(1, 10).Select(i => Stage($"Stage {i}", 1)).ToList();

        var card = Render<OpenRequestsCard>(p => p
            .Add(c => c.Open, new GetDashboard.OpenRequests(10, stages))
            .Add(c => c.Weeks, Weeks(0)));

        var legend = card.FindAll("[data-test=stage]").Select(l => l.TextContent.Trim()).ToList();
        legend.Should().HaveCount(9);
        legend[7].Should().Be("1 Stage 8");
        legend[^1].Should().Be("2 Weitere");
        var segments = card.FindAll(".stage-segment");
        segments[7].GetAttribute("style").Should().Contain("var(--stage-8)");
        segments[^1].GetAttribute("style").Should().Contain("var(--stage-other)");
    }

    [Fact]
    public void Render_NothingOpenAndNoIntake_ShowsZeroWithoutBars()
    {
        var card = Render<OpenRequestsCard>(p => p
            .Add(c => c.Open, new GetDashboard.OpenRequests(0, [Stage("Neu", 0)]))
            .Add(c => c.Weeks, Weeks(0, 0)));

        card.Find("[data-test=value]").TextContent.Should().Be("0");
        card.FindAll(".stage-bar").Should().BeEmpty();
        card.FindAll(".intake-bar").Should().BeEmpty();
        card.Find("[data-test=intake-total]").TextContent.Should().Be("0 in 2 Wochen");
    }

    private static GetDashboard.StageCount Stage(string name, int count) => new(Guid.CreateVersion7(), name, count);

    // Consecutive weeks ending with KW 51 of 2026 (starting Monday, 2026-12-14).
    private static List<GetDashboard.WeekCount> Weeks(params int[] counts) =>
        counts
            .Select((count, i) => new { count, offset = counts.Length - 1 - i })
            .Select(w => new GetDashboard.WeekCount(2026, 51 - w.offset, new DateOnly(2026, 12, 14).AddDays(-7 * w.offset), w.count))
            .ToList();
}
