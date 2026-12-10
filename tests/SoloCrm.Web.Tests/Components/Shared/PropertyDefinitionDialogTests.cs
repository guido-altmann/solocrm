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

/// <summary>Creating and editing custom properties (SPEC 2.7).</summary>
public sealed class PropertyDefinitionDialogTests : BunitContext
{
    private static readonly PropertyDefinitionItem Level =
        new(Guid.CreateVersion7(), PropertyEntityType.Contact, "stufe", "Stufe", PropertyType.Select, ["Gold", "Silber"], 0, false);

    private readonly ICommandHandler<CreatePropertyDefinition.Command, CreatePropertyDefinition.Result> _create =
        Substitute.For<ICommandHandler<CreatePropertyDefinition.Command, CreatePropertyDefinition.Result>>();

    private readonly ICommandHandler<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result> _update =
        Substitute.For<ICommandHandler<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>>();

    private readonly IQueryHandler<GetPropertyDefinitionUsage.Query, GetPropertyDefinitionUsage.Result> _usage =
        Substitute.For<IQueryHandler<GetPropertyDefinitionUsage.Query, GetPropertyDefinitionUsage.Result>>();

    private static readonly string[] NewOptions = ["A", "B"];

    private IRenderedComponent<MudPopoverProvider>? _popovers;

    public PropertyDefinitionDialogTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_create);
        Services.AddSingleton(_update);
        Services.AddSingleton(_usage);
        _create.Handle(Arg.Any<CreatePropertyDefinition.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreatePropertyDefinition.Result>.Success(new CreatePropertyDefinition.Result(Guid.CreateVersion7(), "x")));
        _update.Handle(Arg.Any<UpdatePropertyDefinition.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdatePropertyDefinition.Result>.Success(new UpdatePropertyDefinition.Result(Level.Id, "Stufe", [], 0)));
        _usage.Handle(Arg.Any<GetPropertyDefinitionUsage.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetPropertyDefinitionUsage.Result>.Success(new GetPropertyDefinitionUsage.Result(
                Level.Id, 3, [new("Gold", 3), new("Silber", 0)])));
    }

    [Fact]
    public async Task Save_NewSelectProperty_CreatesItWithOptions()
    {
        var (provider, dialog) = await OpenAsync(null);

        await provider.Find("input[data-testid=property-label]").InputAsync(new() { Value = "Kundenstufe" });
        await provider.Find(".mud-input-control.mud-select").MouseDownAsync(new());
        var popovers = _popovers!;
        popovers.WaitForAssertion(() => popovers.FindAll(".mud-list-item").Should().NotBeEmpty());
        popovers.FindAll(".mud-list-item").Single(i => i.TextContent.Trim() == "Auswahlliste").Click();
        provider.WaitForElement("[data-testid=property-options]");
        await provider.Find("input[aria-label=Option]").InputAsync(new() { Value = "A" });
        Button(provider, "Option hinzufügen").Click();
        await provider.FindAll("input[aria-label=Option]")[1].InputAsync(new() { Value = "B" });
        Button(provider, "Speichern").Click();

        (await dialog.Result)!.Canceled.Should().BeFalse();
        await _create.Received(1).Handle(
            Arg.Is<CreatePropertyDefinition.Command>(c => c.EntityType == PropertyEntityType.Contact && c.Label == "Kundenstufe"
                && c.Type == PropertyType.Select && c.Options!.SequenceEqual(NewOptions)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Save_RenamedAndRemovedOptions_SendsOriginalNames()
    {
        var (provider, dialog) = await OpenAsync(Level);

        await provider.FindAll("input[aria-label=Option]")[0].InputAsync(new() { Value = "Platin" });
        provider.FindAll("button[aria-label='Option entfernen']")[1].Click();
        Button(provider, "Speichern").Click();

        (await dialog.Result)!.Canceled.Should().BeFalse();
        await _update.Received(1).Handle(
            Arg.Is<UpdatePropertyDefinition.Command>(c => c.Id == Level.Id && c.Label == "Stufe"
                && c.Options!.SequenceEqual(new[] { new UpdatePropertyDefinition.OptionChange("Gold", "Platin") })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Render_OptionInUse_ShowsCountAndBlocksRemoval()
    {
        var (provider, _) = await OpenAsync(Level);

        provider.WaitForAssertion(() => provider.Markup.Should().Contain("3 Datensätze"));
        var removeButtons = provider.FindAll("button[aria-label='Option entfernen']");
        removeButtons[0].HasAttribute("disabled").Should().BeTrue();
        removeButtons[1].HasAttribute("disabled").Should().BeFalse();
        provider.Markup.Should().Contain("stufe").And.NotContain("data-testid=\"property-type\"");
    }

    [Fact]
    public async Task Save_ValidationError_ShowsMessageAndStaysOpen()
    {
        _create.Handle(Arg.Any<CreatePropertyDefinition.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreatePropertyDefinition.Result>.Failure(new ValidationError(new Dictionary<string, string[]>
            {
                ["Label"] = ["Bitte eine Bezeichnung angeben."],
            })));
        var (provider, dialog) = await OpenAsync(null);

        Button(provider, "Speichern").Click();

        provider.WaitForAssertion(() => provider.Markup.Should().Contain("Bitte eine Bezeichnung angeben."));
        dialog.Result.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task Save_Conflict_ShowsMessage()
    {
        _update.Handle(Arg.Any<UpdatePropertyDefinition.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdatePropertyDefinition.Result>.Failure(CustomPropertyErrors.OptionInUse("Gold", 3)));
        var (provider, _) = await OpenAsync(Level);

        Button(provider, "Speichern").Click();

        provider.WaitForAssertion(() => provider.Markup.Should().Contain("bei 3 Datensätzen verwendet"));
    }

    private async Task<(IRenderedComponent<MudDialogProvider> Provider, IDialogReference Dialog)> OpenAsync(PropertyDefinitionItem? definition)
    {
        var provider = Render<MudDialogProvider>();
        _popovers = Render<MudPopoverProvider>();
        var parameters = new DialogParameters<PropertyDefinitionDialog>
        {
            { d => d.EntityType, PropertyEntityType.Contact },
            { d => d.Definition, definition },
        };
        var dialog = await provider.InvokeAsync(() =>
            Services.GetRequiredService<IDialogService>().ShowAsync<PropertyDefinitionDialog>("Feld", parameters));
        provider.WaitForElement("[data-testid=property-label]");
        return (provider, dialog);
    }

    private static AngleSharp.Dom.IElement Button<T>(IRenderedComponent<T> fragment, string text)
        where T : Microsoft.AspNetCore.Components.IComponent =>
        fragment.FindAll("button").Single(b => b.TextContent.Trim() == text);
}
