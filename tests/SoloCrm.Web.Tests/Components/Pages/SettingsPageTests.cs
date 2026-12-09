using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Web.Components.Pages.Settings;

namespace SoloCrm.Web.Tests.Components.Pages;

public sealed class SettingsPageTests : BunitContext
{
    public SettingsPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        ComponentFactories.AddStub<StageSettingsSection>();
        ComponentFactories.AddStub<TagSettingsSection>();
        ComponentFactories.AddStub<PricingSettingsSection>();
        ComponentFactories.AddStub<TodaySettingsSection>();
        ComponentFactories.AddStub<MailSettingsSection>();
        ComponentFactories.AddStub<NextcloudSettingsSection>();
        ComponentFactories.AddStub<CalendarFeedSettingsSection>();
        ComponentFactories.AddStub<ApiKeySettingsSection>();
        ComponentFactories.AddStub<WebhookSettingsSection>();
        ComponentFactories.AddStub<ImportSettingsSection>();
        ComponentFactories.AddStub<AccountSettingsSection>();
        ComponentFactories.AddStub<CustomPropertySettingsSection>();
    }

    [Fact]
    public void Render_NoTab_OpensPipelineWithItsSections()
    {
        var page = Render<SettingsPage>();

        page.FindComponents<Stub<StageSettingsSection>>().Should().ContainSingle();
        page.FindComponents<Stub<TagSettingsSection>>().Should().ContainSingle();
        page.FindComponents<Stub<PricingSettingsSection>>().Should().ContainSingle();
        page.FindComponents<Stub<TodaySettingsSection>>().Should().ContainSingle();
        page.FindComponents<Stub<MailSettingsSection>>().Should().BeEmpty();
    }

    [Theory]
    [InlineData("integrations", "Verbindungen")]
    [InlineData("api", "Schnittstellen")]
    [InlineData("data", "Daten")]
    [InlineData("fields", "Felder")]
    [InlineData("ACCOUNT", "Konto")]
    public void Render_TabInRoute_OpensOnlyThatTab(string tab, string label)
    {
        var page = Render<SettingsPage>(p => p.Add(x => x.Tab, tab));

        page.Find(".mud-tab-active").TextContent.Trim().Should().Be(label);
        page.FindComponents<Stub<StageSettingsSection>>().Should().BeEmpty();
    }

    [Fact]
    public void Render_FieldsTab_ShowsOneSectionPerEntityType()
    {
        var page = Render<SettingsPage>(p => p.Add(x => x.Tab, "fields"));

        page.FindComponents<Stub<CustomPropertySettingsSection>>()
            .Select(s => s.Instance.Parameters.Get(x => x.EntityType))
            .Should().Equal(PropertyEntityType.Contact, PropertyEntityType.Organization, PropertyEntityType.Opportunity);
    }

    [Fact]
    public void Render_IntegrationsTab_ShowsConnectionSections()
    {
        var page = Render<SettingsPage>(p => p.Add(x => x.Tab, "integrations"));

        page.FindComponents<Stub<MailSettingsSection>>().Should().ContainSingle();
        page.FindComponents<Stub<NextcloudSettingsSection>>().Should().ContainSingle();
        page.FindComponents<Stub<CalendarFeedSettingsSection>>().Should().ContainSingle();
    }

    [Fact]
    public void Render_MailNotice_IsPassedToMailSection()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"settings/{SettingsPage.MailTab}?mail=connected");

        var page = Render<SettingsPage>(p => p.Add(x => x.Tab, SettingsPage.MailTab));

        page.FindComponent<Stub<MailSettingsSection>>().Instance.Parameters.Get(x => x.Notice).Should().Be("connected");
    }

    [Fact]
    public void Render_MailNotice_RemovesItFromUrlButKeepsShowingIt()
    {
        var navigation = (BunitNavigationManager)Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"settings/{SettingsPage.MailTab}?mail=failed");

        var page = Render<SettingsPage>(p => p.Add(x => x.Tab, SettingsPage.MailTab));

        navigation.History.First().Should().Match<NavigationHistory>(h =>
            h.Uri.EndsWith($"/settings/{SettingsPage.MailTab}", StringComparison.Ordinal) && h.Options.ReplaceHistoryEntry);
        page.FindComponent<Stub<MailSettingsSection>>().Instance.Parameters.Get(x => x.Notice).Should().Be("failed");
    }

    [Fact]
    public void Click_OtherTab_NavigatesToItsUrl()
    {
        var navigation = (BunitNavigationManager)Services.GetRequiredService<NavigationManager>();
        var page = Render<SettingsPage>();

        page.FindAll(".mud-tab").Single(t => t.TextContent.Contains("Schnittstellen", StringComparison.Ordinal)).Click();

        navigation.Uri.Should().EndWith("/settings/api");
    }

    [Fact]
    public void Click_OtherTab_KeepsSectionsOfVisitedTab()
    {
        var page = Render<SettingsPage>();
        var stages = page.FindComponent<Stub<StageSettingsSection>>().Instance;

        page.FindAll(".mud-tab").Single(t => t.TextContent.Contains("Schnittstellen", StringComparison.Ordinal)).Click();

        page.FindComponent<Stub<StageSettingsSection>>().Instance.Should().BeSameAs(stages);
        page.FindComponents<Stub<ApiKeySettingsSection>>().Should().ContainSingle();
    }

    // MudTabs deactivates (index -1) when its panels are removed on leaving the page, e.g. via the passkey link.
    [Theory]
    [InlineData("pipeline")]
    [InlineData("account")]
    public async Task DeactivatePanels_LeavingThePage_DoesNotNavigate(string tab)
    {
        var navigation = (BunitNavigationManager)Services.GetRequiredService<NavigationManager>();
        var page = Render<SettingsPage>(p => p.Add(x => x.Tab, tab));
        var tabs = page.FindComponent<MudTabs>().Instance;

        await page.InvokeAsync(() => tabs.ActivatePanelAsync(null));

        navigation.History.Should().BeEmpty();
    }

    [Fact]
    public void Click_ActiveTab_DoesNotNavigate()
    {
        var navigation = (BunitNavigationManager)Services.GetRequiredService<NavigationManager>();
        var page = Render<SettingsPage>(p => p.Add(x => x.Tab, "account"));

        page.Find(".mud-tab-active").Click();

        navigation.History.Should().BeEmpty();
    }

    [Fact]
    public void Render_UnknownTab_ReportsNotFound()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        var notFound = false;
        navigation.OnNotFound += (_, _) => notFound = true;

        Render<SettingsPage>(p => p.Add(x => x.Tab, "unknown"));

        notFound.Should().BeTrue();
    }
}
