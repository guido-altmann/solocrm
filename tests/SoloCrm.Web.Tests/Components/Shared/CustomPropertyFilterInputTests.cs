using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Web.Components.Shared;

namespace SoloCrm.Web.Tests.Components.Shared;

/// <summary>List filter „Feld“ (SPEC 2.7).</summary>
public sealed class CustomPropertyFilterInputTests : BunitContext
{
    private static readonly PropertyDefinitionItem Level =
        new(Guid.CreateVersion7(), PropertyEntityType.Contact, "stufe", "Stufe", PropertyType.Select, ["Gold", "Silber"], 0, false);

    private static readonly PropertyDefinitionItem Newsletter =
        new(Guid.CreateVersion7(), PropertyEntityType.Contact, "newsletter", "Newsletter", PropertyType.Boolean, [], 1, false);

    private readonly IQueryHandler<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result> _get =
        Substitute.For<IQueryHandler<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result>>();

    public CustomPropertyFilterInputTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_get);
    }

    [Fact]
    public void ChoicesFor_EachType_OffersTheSpecifiedConditions()
    {
        CustomPropertyFilterInput.ChoicesFor(Level).Select(c => c.Text).Should().Equal("Gold", "Silber", "ausgefüllt", "leer");
        CustomPropertyFilterInput.ChoicesFor(Newsletter).Should().Equal(
            new CustomPropertyFilterInput.Choice("ja", CustomPropertyFilterKind.Filled),
            new CustomPropertyFilterInput.Choice("nein", CustomPropertyFilterKind.Empty));
        CustomPropertyFilterInput.ChoicesFor(Level with { Type = PropertyType.Date, Options = [] })
            .Select(c => c.Kind).Should().Equal(CustomPropertyFilterKind.Filled, CustomPropertyFilterKind.Empty);
    }

    [Fact]
    public void Render_NoDefinitions_RendersNothing()
    {
        Arrange();

        var input = Render<CustomPropertyFilterInput>(p => p.Add(c => c.EntityType, PropertyEntityType.Contact));

        input.Markup.Trim().Should().BeEmpty();
    }

    [Fact]
    public async Task Select_PropertyAndOption_AddsEqualsFilter()
    {
        Arrange(Level, Newsletter);
        IReadOnlyList<CustomPropertyFilter>? changed = null;
        var popovers = Render<MudPopoverProvider>();
        var input = Render<CustomPropertyFilterInput>(p => p
            .Add(c => c.EntityType, PropertyEntityType.Contact)
            .Add(c => c.FiltersChanged, filters => changed = filters));

        await ChooseAsync(input, popovers, 0, "Stufe");
        await ChooseAsync(input, popovers, 1, "Gold");

        changed.Should().Equal(new CustomPropertyFilter("stufe", CustomPropertyFilterKind.Equals, PropertyValue.Of("Gold")));
    }

    [Fact]
    public void Render_ActiveFilters_ShowsChipsAndRemovesOnClose()
    {
        Arrange(Level, Newsletter);
        IReadOnlyList<CustomPropertyFilter>? changed = null;
        var gold = new CustomPropertyFilter("stufe", CustomPropertyFilterKind.Equals, PropertyValue.Of("Gold"));
        var noNewsletter = new CustomPropertyFilter("newsletter", CustomPropertyFilterKind.Empty);
        var input = Render<CustomPropertyFilterInput>(p => p
            .Add(c => c.EntityType, PropertyEntityType.Contact)
            .Add(c => c.Filters, [gold, noNewsletter])
            .Add(c => c.FiltersChanged, filters => changed = filters));

        input.Markup.Should().Contain("Stufe: Gold").And.Contain("Newsletter: nein");
        input.FindAll(".mud-chip-close-button")[0].Click();

        changed.Should().Equal(noNewsletter);
    }

    private void Arrange(params PropertyDefinitionItem[] items) =>
        _get.Handle(Arg.Any<GetPropertyDefinitions.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetPropertyDefinitions.Result>.Success(new GetPropertyDefinitions.Result(items)));

    private static async Task ChooseAsync(
        IRenderedComponent<CustomPropertyFilterInput> input, IRenderedComponent<MudPopoverProvider> popovers, int select, string text)
    {
        await input.WaitForElements(".mud-input-control.mud-select")[select].MouseDownAsync(new());
        popovers.WaitForAssertion(() => popovers.FindAll(".mud-list-item").Should().Contain(i => i.TextContent.Trim() == text));
        popovers.FindAll(".mud-list-item").First(i => i.TextContent.Trim() == text).Click();
    }
}
