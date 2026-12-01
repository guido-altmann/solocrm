using Bunit;
using MudBlazor.Services;
using SoloCrm.Application.Features.Dashboard;
using SoloCrm.Domain.Opportunities;
using SoloCrm.Web.Components.Pages.Dashboard;

namespace SoloCrm.Web.Tests.Components.Pages;

public sealed class LostReasonChartTests : BunitContext
{
    public LostReasonChartTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
    }

    [Fact]
    public void Render_Reasons_ShowsBarsWithCountShareAndRelativeWidth()
    {
        var chart = Render<LostReasonChart>(p => p.Add(c => c.Reasons,
        [
            new GetDashboard.LostReasonCount(LostReason.Price, 3),
            new GetDashboard.LostReasonCount(LostReason.DeclinedByMe, 2),
            new GetDashboard.LostReasonCount(null, 1),
        ]));

        chart.Find("[data-figure=lost-reasons]").TextContent.Should().Contain("6 verlorene Anfragen");
        var rows = chart.FindAll("[data-test=lost-reason]");
        rows.Select(r => r.QuerySelector(".lost-reason-label")!.TextContent).Should().Equal("Preis", "Von mir abgelehnt", "Ohne Angabe");
        rows.Select(r => r.QuerySelector(".lost-reason-value")!.TextContent).Should().Equal("3 · 50 %", "2 · 33 %", "1 · 17 %");
        rows.Select(r => r.QuerySelector(".lost-reason-bar")!.GetAttribute("style")).Should().Equal(
            "width: 100%", "width: 66.67%", "width: 33.33%");
        rows[0].GetAttribute("title").Should().Be("Preis: 3 (50 %)");
    }

    [Fact]
    public void Render_NoReasons_ShowsEmptyText()
    {
        var chart = Render<LostReasonChart>(p => p.Add(c => c.Reasons, []));

        chart.Find("[data-figure=lost-reasons]").TextContent.Should().Contain("Keine verlorenen Anfragen im Zeitraum.");
        chart.FindAll("[data-test=lost-reason]").Should().BeEmpty();
    }
}
