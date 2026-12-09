using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Stages;
using SoloCrm.Domain.Opportunities;
using SoloCrm.Web.Components.Pages.Settings;

namespace SoloCrm.Web.Tests.Components.Pages;

public sealed class StageSettingsSectionTests : BunitContext
{
    private static readonly GetStages.Item New = new(Guid.CreateVersion7(), "Neu", StageStatus.Open, 0, 0);
    private static readonly GetStages.Item Offer = new(Guid.CreateVersion7(), "Angebot", StageStatus.Open, 1, 2);
    private static readonly GetStages.Item Won = new(Guid.CreateVersion7(), "Gewonnen", StageStatus.Won, 2, 0);

    private readonly ICommandHandler<CreateStage.Command, CreateStage.Result> _create =
        Substitute.For<ICommandHandler<CreateStage.Command, CreateStage.Result>>();

    private readonly ICommandHandler<RenameStage.Command, RenameStage.Result> _rename =
        Substitute.For<ICommandHandler<RenameStage.Command, RenameStage.Result>>();

    private readonly ICommandHandler<ReorderStages.Command, ReorderStages.Result> _reorder =
        Substitute.For<ICommandHandler<ReorderStages.Command, ReorderStages.Result>>();

    private readonly ICommandHandler<DeleteStage.Command, DeleteStage.Result> _delete =
        Substitute.For<ICommandHandler<DeleteStage.Command, DeleteStage.Result>>();

    public StageSettingsSectionTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        var get = Substitute.For<IQueryHandler<GetStages.Query, GetStages.Result>>();
        get.Handle(Arg.Any<GetStages.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetStages.Result>.Success(new GetStages.Result([New, Offer, Won])));
        Services.AddSingleton(get);
        Services.AddSingleton(_create);
        Services.AddSingleton(_rename);
        Services.AddSingleton(_reorder);
        Services.AddSingleton(_delete);
        _reorder.Handle(Arg.Any<ReorderStages.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<ReorderStages.Result>.Success(new ReorderStages.Result(3)));
        _rename.Handle(Arg.Any<RenameStage.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<RenameStage.Result>.Success(new RenameStage.Result(Offer.Id)));
        _delete.Handle(Arg.Any<DeleteStage.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<DeleteStage.Result>.Success(new DeleteStage.Result(0)));
    }

    [Fact]
    public async Task Click_MoveDown_SendsSwappedOrder()
    {
        var (_, section) = RenderSection();

        await section.FindAll("button[aria-label='Nach unten']")[0].ClickAsync(new());

        await _reorder.Received(1).Handle(
            Arg.Is<ReorderStages.Command>(c => c.OrderedIds.SequenceEqual(new[] { Offer.Id, New.Id, Won.Id })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_FirstAndLastStage_DisablesMovingOutOfRange()
    {
        var (_, section) = RenderSection();

        section.FindAll("button[aria-label='Nach oben']")[0].HasAttribute("disabled").Should().BeTrue();
        section.FindAll("button[aria-label='Nach unten']")[^1].HasAttribute("disabled").Should().BeTrue();
    }

    [Fact]
    public async Task KeyUp_EnterAfterNewName_RenamesStage()
    {
        var (_, section) = RenderSection();
        var input = section.FindAll("input[aria-label='Name der Phase']")[1];

        await input.InputAsync(new() { Value = "Angebot gesendet" });
        await input.KeyUpAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        await _rename.Received(1).Handle(new RenameStage.Command(Offer.Id, "Angebot gesendet"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Blur_UnchangedName_DoesNotRename()
    {
        var (_, section) = RenderSection();

        await section.FindAll("input[aria-label='Name der Phase']")[1].BlurAsync(new());

        await _rename.DidNotReceive().Handle(Arg.Any<RenameStage.Command>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Submit_NewStage_CreatesItWithStatus()
    {
        _create.Handle(Arg.Any<CreateStage.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreateStage.Result>.Success(new CreateStage.Result(Guid.CreateVersion7())));
        var (_, section) = RenderSection();

        await section.Find("form input").InputAsync(new() { Value = "Verhandlung" });
        await section.Find("form").SubmitAsync();

        await _create.Received(1).Handle(new CreateStage.Command("Verhandlung", StageStatus.Open), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Submit_ValidationError_ShowsMessageAtField()
    {
        _create.Handle(Arg.Any<CreateStage.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreateStage.Result>.Failure(new ValidationError(new Dictionary<string, string[]>
            {
                ["Name"] = ["Bitte einen Namen angeben."],
            })));
        var (_, section) = RenderSection();

        await section.Find("form").SubmitAsync();

        section.WaitForAssertion(() => section.Markup.Should().Contain("Bitte einen Namen angeben."));
    }

    [Fact]
    public void Delete_StageWithoutRequests_DeletesAfterConfirmation()
    {
        var (dialogs, section) = RenderSection();

        section.FindAll("button[aria-label='Löschen']")[0].Click();
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("„Neu“ wirklich löschen"));
        Button(dialogs, "Löschen").Click();

        section.WaitForAssertion(() =>
            _delete.Received(1).Handle(new DeleteStage.Command(New.Id, null), Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task Delete_StageWithRequests_AsksForTargetAndKeepsStageOnCancel()
    {
        var (dialogs, section) = RenderSection();

        section.FindAll("button[aria-label='Löschen']")[1].Click();
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("sind 2 Anfragen"));
        Button(dialogs, "Verschieben und löschen").Click();
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Bitte eine Ziel-Phase wählen."));
        Button(dialogs, "Abbrechen").Click();

        await _delete.DidNotReceive().Handle(Arg.Any<DeleteStage.Command>(), Arg.Any<CancellationToken>());
    }

    private (IRenderedComponent<MudDialogProvider> Dialogs, IRenderedComponent<StageSettingsSection> Section) RenderSection()
    {
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        return (dialogs, Render<StageSettingsSection>());
    }

    private static AngleSharp.Dom.IElement Button<T>(IRenderedComponent<T> fragment, string text)
        where T : Microsoft.AspNetCore.Components.IComponent =>
        fragment.FindAll("button").Single(b => b.TextContent.Trim() == text);
}
