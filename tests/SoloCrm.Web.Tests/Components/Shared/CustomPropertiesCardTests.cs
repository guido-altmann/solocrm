using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using NSubstitute;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Web.Components.Shared;

namespace SoloCrm.Web.Tests.Components.Shared;

/// <summary>„Weitere Felder“ in the detail views (SPEC 2.7).</summary>
public sealed class CustomPropertiesCardTests : BunitContext
{
    private static readonly Guid RecordId = Guid.CreateVersion7();

    private readonly IQueryHandler<GetCustomProperties.Query, GetCustomProperties.Result> _get =
        Substitute.For<IQueryHandler<GetCustomProperties.Query, GetCustomProperties.Result>>();

    private readonly ICommandHandler<SetCustomProperties.Command, SetCustomProperties.Result> _set =
        Substitute.For<ICommandHandler<SetCustomProperties.Command, SetCustomProperties.Result>>();

    public CustomPropertiesCardTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_get);
        Services.AddSingleton(_set);
        _set.Handle(Arg.Any<SetCustomProperties.Command>(), Arg.Any<CancellationToken>())
            .Returns(call => Result<SetCustomProperties.Result>.Success(new SetCustomProperties.Result(
                RecordId,
                call.Arg<SetCustomProperties.Command>().Values
                    .Where(v => v.Value is not null)
                    .ToDictionary(v => v.Key, v => v.Value!))));
    }

    [Fact]
    public void Render_ValuesOfEachType_ShowsThemFormatted()
    {
        Arrange(
            Item("budget", "Budget", PropertyType.Number, PropertyValue.Of(48_500.5m)),
            Item("start", "Start", PropertyType.Date, PropertyValue.Of(new DateOnly(2027, 1, 4))),
            Item("profil", "Profil", PropertyType.Url, PropertyValue.Of("https://example.test/p")),
            Item("branche", "Branche", PropertyType.Text, null));

        var card = Render<CustomPropertiesCard>(p => p.Add(c => c.EntityType, PropertyEntityType.Contact).Add(c => c.RecordId, RecordId));

        card.Markup.Should().Contain("Weitere Felder").And.Contain("48.500,5").And.Contain("04.01.2027");
        card.Find("a[href='https://example.test/p']").GetAttribute("target").Should().Be("_blank");
        card.Find("[data-field=branche] .inline-field-value").TextContent.Trim().Should().Be("–");
    }

    [Fact]
    public void Render_NoDefinitions_RendersNothing()
    {
        Arrange();

        var card = Render<CustomPropertiesCard>(p => p.Add(c => c.EntityType, PropertyEntityType.Contact).Add(c => c.RecordId, RecordId));

        card.Markup.Trim().Should().BeEmpty();
    }

    [Fact]
    public async Task Enter_ChangedText_SavesOnlyThisKey()
    {
        Arrange(Item("branche", "Branche", PropertyType.Text, PropertyValue.Of("IT")));
        var card = Render<CustomPropertiesCard>(p => p.Add(c => c.EntityType, PropertyEntityType.Contact).Add(c => c.RecordId, RecordId));

        await card.Find("[data-field=branche] .inline-field-display").ClickAsync(new MouseEventArgs());
        await card.Find("[data-field=branche] input").InputAsync(new() { Value = "Handel" });
        await card.Find("[data-field=branche] .inline-field-editor").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        await _set.Received(1).Handle(
            Arg.Is<SetCustomProperties.Command>(c => c.EntityType == PropertyEntityType.Contact && c.RecordId == RecordId
                && c.Values.Count == 1 && c.Values["branche"] == PropertyValue.Of("Handel")),
            Arg.Any<CancellationToken>());
        card.WaitForAssertion(() => card.Find("[data-field=branche] .inline-field-value").TextContent.Trim().Should().Be("Handel"));
    }

    [Fact]
    public async Task Change_Checkbox_SavesTrueOrClears()
    {
        Arrange(Item("vip", "VIP", PropertyType.Boolean, null));
        var card = Render<CustomPropertiesCard>(p => p.Add(c => c.EntityType, PropertyEntityType.Contact).Add(c => c.RecordId, RecordId));

        await card.Find("[data-field=vip] input[type=checkbox]").ChangeAsync(new() { Value = true });

        await _set.Received(1).Handle(
            Arg.Is<SetCustomProperties.Command>(c => c.Values["vip"] == PropertyValue.True), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Enter_InvalidValue_ShowsErrorOfTheKeyAndStaysInEditMode()
    {
        Arrange(Item("profil", "Profil", PropertyType.Url, null));
        _set.Handle(Arg.Any<SetCustomProperties.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<SetCustomProperties.Result>.Failure(new ValidationError(new Dictionary<string, string[]>
            {
                ["profil"] = ["Bitte eine vollständige Adresse mit http:// oder https:// angeben."],
            })));
        var card = Render<CustomPropertiesCard>(p => p.Add(c => c.EntityType, PropertyEntityType.Contact).Add(c => c.RecordId, RecordId));

        await card.Find("[data-field=profil] .inline-field-display").ClickAsync(new MouseEventArgs());
        await card.Find("[data-field=profil] input").InputAsync(new() { Value = "example.test" });
        await card.Find("[data-field=profil] .inline-field-editor").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        card.WaitForAssertion(() => card.Find("[data-field=profil] [role=alert]").TextContent
            .Should().Contain("http:// oder https://"));
        card.FindAll("[data-field=profil] input").Should().NotBeEmpty();
    }

    private void Arrange(params GetCustomProperties.Item[] items) =>
        _get.Handle(Arg.Any<GetCustomProperties.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<GetCustomProperties.Result>.Success(new GetCustomProperties.Result(items)));

    private static GetCustomProperties.Item Item(string key, string label, PropertyType type, PropertyValue? value) =>
        new(new PropertyDefinitionItem(Guid.CreateVersion7(), PropertyEntityType.Contact, key, label, type, [], 0, false), value);
}
