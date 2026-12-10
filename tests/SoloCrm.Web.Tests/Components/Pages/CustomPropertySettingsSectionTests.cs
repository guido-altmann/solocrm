using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Web.Components.Pages.Settings;

namespace SoloCrm.Web.Tests.Components.Pages;

/// <summary>Tab „Felder“ of the settings (SPEC 2.7, S6).</summary>
public sealed class CustomPropertySettingsSectionTests : BunitContext
{
    private static readonly PropertyDefinitionItem VatId =
        new(Guid.CreateVersion7(), PropertyEntityType.Organization, "VatId", "USt-IdNr.", PropertyType.Text, [], 0, true);

    private static readonly PropertyDefinitionItem Industry =
        new(Guid.CreateVersion7(), PropertyEntityType.Organization, "branche", "Branche", PropertyType.Text, [], 1, false);

    private readonly ICommandHandler<ReorderPropertyDefinitions.Command, ReorderPropertyDefinitions.Result> _reorder =
        Substitute.For<ICommandHandler<ReorderPropertyDefinitions.Command, ReorderPropertyDefinitions.Result>>();

    private readonly ICommandHandler<DeletePropertyDefinition.Command, DeletePropertyDefinition.Result> _delete =
        Substitute.For<ICommandHandler<DeletePropertyDefinition.Command, DeletePropertyDefinition.Result>>();

    public CustomPropertySettingsSectionTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        var get = Substitute.For<IQueryHandler<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result>>();
        get.Handle(Arg.Any<GetPropertyDefinitions.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetPropertyDefinitions.Result>.Success(new GetPropertyDefinitions.Result([VatId, Industry])));
        var usage = Substitute.For<IQueryHandler<GetPropertyDefinitionUsage.Query, GetPropertyDefinitionUsage.Result>>();
        usage.Handle(Arg.Any<GetPropertyDefinitionUsage.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetPropertyDefinitionUsage.Result>.Success(new GetPropertyDefinitionUsage.Result(Industry.Id, 4, [])));
        Services.AddSingleton(get);
        Services.AddSingleton(usage);
        Services.AddSingleton(_reorder);
        Services.AddSingleton(_delete);
        Services.AddSingleton(Substitute.For<ICommandHandler<CreatePropertyDefinition.Command, CreatePropertyDefinition.Result>>());
        Services.AddSingleton(Substitute.For<ICommandHandler<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>>());
        _reorder.Handle(Arg.Any<ReorderPropertyDefinitions.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<ReorderPropertyDefinitions.Result>.Success(new ReorderPropertyDefinitions.Result(2)));
        _delete.Handle(Arg.Any<DeletePropertyDefinition.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<DeletePropertyDefinition.Result>.Success(new DeletePropertyDefinition.Result(Industry.Id, 4)));
    }

    [Fact]
    public void Render_Definitions_ShowsKeyTypeAndSystemMarkerWithoutDelete()
    {
        var (_, section) = RenderSection();

        section.Markup.Should().Contain("Organisationen").And.Contain("USt-IdNr.").And.Contain("VatId").And.Contain("System");
        section.FindAll("button[aria-label='Löschen']").Should().ContainSingle();
    }

    [Fact]
    public async Task Click_MoveDown_SendsSwappedOrder()
    {
        var (_, section) = RenderSection();

        await section.FindAll("button[aria-label='Nach unten']")[0].ClickAsync(new());

        await _reorder.Received(1).Handle(
            Arg.Is<ReorderPropertyDefinitions.Command>(c => c.EntityType == PropertyEntityType.Organization
                && c.OrderedIds.SequenceEqual(new[] { Industry.Id, VatId.Id })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Delete_UsedProperty_NamesTheCountAndDeletesAfterConfirmation()
    {
        var (dialogs, section) = RenderSection();

        section.Find("button[aria-label='Löschen']").Click();
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("bei 4 Datensätzen ausgefüllt"));
        dialogs.FindAll("button").Single(b => b.TextContent.Trim() == "Löschen").Click();

        section.WaitForAssertion(() =>
            _delete.Received(1).Handle(new DeletePropertyDefinition.Command(Industry.Id), Arg.Any<CancellationToken>()));
    }

    private (IRenderedComponent<MudDialogProvider> Dialogs, IRenderedComponent<CustomPropertySettingsSection> Section) RenderSection()
    {
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        return (dialogs, Render<CustomPropertySettingsSection>(p => p.Add(s => s.EntityType, PropertyEntityType.Organization)));
    }
}
