using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using NSubstitute;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Settings;
using SoloCrm.Domain.Opportunities;
using SoloCrm.Web.Components.Pages.Settings;

namespace SoloCrm.Web.Tests.Components.Pages;

public sealed class TodaySettingsSectionTests : BunitContext
{
    private readonly ICommandHandler<UpdateTodaySettings.Command, UpdateTodaySettings.Result> _update =
        Substitute.For<ICommandHandler<UpdateTodaySettings.Command, UpdateTodaySettings.Result>>();

    public TodaySettingsSectionTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        var get = Substitute.For<IQueryHandler<GetSettings.Query, GetSettings.Result>>();
        get.Handle(Arg.Any<GetSettings.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetSettings.Result>.Success(new GetSettings.Result(PricingModel.Hourly, "EUR", 8m, 12, 14, 5)));
        Services.AddSingleton(get);
        Services.AddSingleton(_update);
    }

    [Fact]
    public async Task Submit_LoadedValues_SendsThresholdAndPreviewDays()
    {
        _update.Handle(Arg.Any<UpdateTodaySettings.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateTodaySettings.Result>.Success(new UpdateTodaySettings.Result()));
        var section = Render<TodaySettingsSection>();

        await section.Find("form").SubmitAsync();

        await _update.Received(1).Handle(new UpdateTodaySettings.Command(14, 5), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Submit_ValidationError_ShowsMessageAtPreviewField()
    {
        _update.Handle(Arg.Any<UpdateTodaySettings.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateTodaySettings.Result>.Failure(new ValidationError(new Dictionary<string, string[]>
            {
                ["UpcomingTaskDays"] = ["Die Vorschau muss zwischen 0 und 30 Tagen liegen."],
            })));
        var section = Render<TodaySettingsSection>();

        await section.Find("form").SubmitAsync();

        section.WaitForAssertion(() =>
            section.FindAll("label.mud-input-error").Select(l => l.TextContent.Trim()).Should().Equal("Vorschau demnächst fällig (Tage)"));
    }
}
