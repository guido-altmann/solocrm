using SoloCrm.Application.Features.Common;
using AngleSharp.Dom;
using Bunit;
using Bunit.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Contacts;
using SoloCrm.Application.Features.Organizations;
using SoloCrm.Domain.Organizations;
using SoloCrm.Web.Components.Shared;

namespace SoloCrm.Web.Tests.Components.Shared;

public sealed class ContactDialogTests : BunitContext
{
    private readonly ICommandHandler<CreateContact.Command, CreateContact.Result> _create =
        Substitute.For<ICommandHandler<CreateContact.Command, CreateContact.Result>>();

    private readonly ICommandHandler<UpdateContact.Command, UpdateContact.Result> _update =
        Substitute.For<ICommandHandler<UpdateContact.Command, UpdateContact.Result>>();

    private readonly IQueryHandler<GetContact.Query, GetContact.Result> _get =
        Substitute.For<IQueryHandler<GetContact.Query, GetContact.Result>>();

    private readonly IQueryHandler<SearchOrganizations.Query, SearchOrganizations.Result> _searchOrganizations =
        Substitute.For<IQueryHandler<SearchOrganizations.Query, SearchOrganizations.Result>>();

    private readonly IQueryHandler<SuggestOrganizationFromEmail.Query, SuggestOrganizationFromEmail.Result> _suggestOrganization =
        Substitute.For<IQueryHandler<SuggestOrganizationFromEmail.Query, SuggestOrganizationFromEmail.Result>>();

    private readonly IEnrichmentAvailability _enrichment = Substitute.For<IEnrichmentAvailability>();

    public ContactDialogTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_create);
        Services.AddSingleton(_update);
        Services.AddSingleton(_get);
        Services.AddSingleton(_searchOrganizations);
        Services.AddSingleton(_suggestOrganization);
        Services.AddSingleton(_enrichment);
        _enrichment.IsAvailable.Returns(true);
        _suggestOrganization.Handle(Arg.Any<SuggestOrganizationFromEmail.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<SuggestOrganizationFromEmail.Result>.Success(new SuggestOrganizationFromEmail.Result(null)));
        _searchOrganizations.Handle(Arg.Any<SearchOrganizations.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result<SearchOrganizations.Result>.Success(new SearchOrganizations.Result([])));
    }

    [Fact]
    public async Task Submit_MissingName_ShowsValidationErrorAtLastName()
    {
        _create.Handle(Arg.Any<CreateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Fail<CreateContact.Result>(new ValidationError(new Dictionary<string, string[]>
            {
                [nameof(CreateContact.Command.LastName)] = ["Bitte Vor- oder Nachnamen angeben."],
            })));
        var (provider, _) = await OpenDialogAsync(null);

        await provider.Find("form").SubmitAsync();

        provider.WaitForAssertion(() =>
            provider.Markup.Should().Contain("Bitte Vor- oder Nachnamen angeben."));
        ErrorLabels(provider).Should().Equal("Nachname");
    }

    [Fact]
    public async Task Submit_DuplicateEmail_ShowsErrorAtEmail()
    {
        _create.Handle(Arg.Any<CreateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Fail<CreateContact.Result>(ContactErrors.DuplicateEmail));
        var (provider, _) = await OpenDialogAsync(null);
        provider.Find("input[type=email]").Input("ada@example.test");

        await provider.Find("form").SubmitAsync();

        provider.WaitForAssertion(() =>
            provider.Markup.Should().Contain(ContactErrors.DuplicateEmail.Message));
        ErrorLabels(provider).Should().Equal("E-Mail");
        await _create.Received(1).Handle(
            Arg.Is<CreateContact.Command>(c => c.Email == "ada@example.test"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Submit_OrganizationNotFound_ShowsErrorAtOrganization()
    {
        _create.Handle(Arg.Any<CreateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Fail<CreateContact.Result>(ContactErrors.OrganizationNotFound));
        var (provider, _) = await OpenDialogAsync(null);

        await provider.Find("form").SubmitAsync();

        provider.WaitForAssertion(() => ErrorLabels(provider).Should().Equal("Organisation"));
    }

    [Fact]
    public async Task Submit_Success_ClosesDialogWithContactId()
    {
        var id = Guid.CreateVersion7();
        _create.Handle(Arg.Any<CreateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreateContact.Result>.Success(new CreateContact.Result(id)));
        var (provider, dialog) = await OpenDialogAsync(null);
        provider.Find("input").Input("Ada");

        await provider.Find("form").SubmitAsync();

        var result = await dialog.Result;
        result!.Canceled.Should().BeFalse();
        result.Data.Should().Be(id);
    }

    [Fact]
    public async Task Submit_EditModeWithOrganization_SendsUpdateWithOrganizationId()
    {
        var id = Guid.CreateVersion7();
        var organizationId = Guid.CreateVersion7();
        _get.Handle(new GetContact.Query(id), Arg.Any<CancellationToken>())
            .Returns(Result<GetContact.Result>.Success(new GetContact.Result(
                id, "Ada", "Lovelace", null, null, "CTO", null, organizationId, "Contoso", OrganizationType.Client, null, false, AddressData.Empty)));
        _update.Handle(Arg.Any<UpdateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateContact.Result>.Success(new UpdateContact.Result(id, organizationId)));
        var (provider, dialog) = await OpenDialogAsync(id);
        provider.WaitForAssertion(() => provider.Markup.Should().Contain("Contoso"));

        await provider.Find("form").SubmitAsync();

        (await dialog.Result)!.Data.Should().Be(id);
        await _update.Received(1).Handle(
            new UpdateContact.Command(id, "Ada", "Lovelace", null, null, "CTO", null, organizationId, null, null, AddressData.Empty),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmailInput_CompanyDomain_OffersNewOrganizationAndSendsFlag()
    {
        Suggest("ada@acme.de", new SuggestOrganizationFromEmail.Suggestion("acme.de", "Acme", null, false));
        _create.Handle(Arg.Any<CreateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreateContact.Result>.Success(new CreateContact.Result(Guid.CreateVersion7())));
        var (provider, _) = await OpenDialogAsync(null);
        provider.Find("input").Input("Ada");

        provider.Find("input[type=email]").Input("ada@acme.de");

        provider.WaitForAssertion(() =>
            provider.Markup.Should().Contain("Organisation „Acme“ aus acme.de anlegen und anreichern"));
        await DispatchAsync(provider, "form", form => form.SubmitAsync());
        await _create.Received(1).Handle(
            Arg.Is<CreateContact.Command>(c => c.OrganizationFromEmailDomain && c.OrganizationId == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmailInput_EnrichmentNotConfigured_OffersOrganizationWithoutEnrichment()
    {
        _enrichment.IsAvailable.Returns(false);
        Suggest("ada@acme.de", new SuggestOrganizationFromEmail.Suggestion("acme.de", "Acme", null, false));
        var (provider, _) = await OpenDialogAsync(null);

        provider.Find("input[type=email]").Input("ada@acme.de");

        provider.WaitForAssertion(() =>
            provider.Markup.Should().Contain("Organisation „Acme“ aus acme.de anlegen<"));
    }

    [Fact]
    public async Task EmailInput_KnownDomain_OffersExistingOrganization()
    {
        Suggest("ada@acme.de", new SuggestOrganizationFromEmail.Suggestion("acme.de", "ACME GmbH", Guid.CreateVersion7(), false));
        var (provider, _) = await OpenDialogAsync(null);

        provider.Find("input[type=email]").Input("ada@acme.de");

        provider.WaitForAssertion(() =>
            provider.Markup.Should().Contain("Organisation „ACME GmbH“ zuordnen (acme.de)"));
    }

    [Fact]
    public async Task Submit_SuggestionUnticked_DoesNotSendFlag()
    {
        Suggest("ada@acme.de", new SuggestOrganizationFromEmail.Suggestion("acme.de", "Acme", null, false));
        _create.Handle(Arg.Any<CreateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreateContact.Result>.Success(new CreateContact.Result(Guid.CreateVersion7())));
        var (provider, _) = await OpenDialogAsync(null);
        provider.Find("input[type=email]").Input("ada@acme.de");
        provider.WaitForAssertion(() => provider.Find("[data-testid=domain-organization] input").Should().NotBeNull());

        await DispatchAsync(provider, "[data-testid=domain-organization] input", input => input.ChangeAsync(new ChangeEventArgs { Value = false }));
        await DispatchAsync(provider, "form", form => form.SubmitAsync());

        await _create.Received(1).Handle(
            Arg.Is<CreateContact.Command>(c => !c.OrganizationFromEmailDomain),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Submit_EmailChangedDuringTypingPause_DoesNotSendFlag()
    {
        Suggest("ada@acme.de", new SuggestOrganizationFromEmail.Suggestion("acme.de", "Acme", null, false));
        _create.Handle(Arg.Any<CreateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreateContact.Result>.Success(new CreateContact.Result(Guid.CreateVersion7())));
        var (provider, _) = await OpenDialogAsync(null);
        provider.Find("input[type=email]").Input("ada@acme.de");
        provider.WaitForAssertion(() => provider.Find("[data-testid=domain-organization]").Should().NotBeNull());

        await DispatchAsync(provider, "input[type=email]", input => input.InputAsync(new ChangeEventArgs { Value = "ada@acme-consulting.de" }));
        await DispatchAsync(provider, "form", form => form.SubmitAsync());

        await _create.Received(1).Handle(
            Arg.Is<CreateContact.Command>(c => c.Email == "ada@acme-consulting.de" && !c.OrganizationFromEmailDomain),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmailInput_FreeMail_OffersNothing()
    {
        var (provider, _) = await OpenDialogAsync(null);

        provider.Find("input[type=email]").Input("ada@gmail.com");

        provider.WaitForAssertion(() =>
            _suggestOrganization.Received().Handle(new SuggestOrganizationFromEmail.Query("ada@gmail.com"), Arg.Any<CancellationToken>()));
        provider.FindAll("[data-testid=domain-organization]").Should().BeEmpty();
    }

    [Fact]
    public async Task Submit_OrganizationCreatedFromDomain_ShowsSnackbar()
    {
        var snackbar = Substitute.For<ISnackbar>();
        Services.AddSingleton(snackbar);
        _create.Handle(Arg.Any<CreateContact.Command>(), Arg.Any<CancellationToken>())
            .Returns(Result<CreateContact.Result>.Success(new CreateContact.Result(
                Guid.CreateVersion7(),
                new CreateContact.DomainOrganization(Guid.CreateVersion7(), "Acme", Created: true, CreateContact.DomainEnrichment.Requested))));
        var (provider, dialog) = await OpenDialogAsync(null);

        await provider.Find("form").SubmitAsync();

        await dialog.Result;
        snackbar.Received(1).Add("Organisation „Acme“ angelegt, die Anreicherung läuft.", Severity.Info);
    }

    /// <summary>
    /// Dispatches an event after the domain lookup, which re-renders the dialog in the background: the element is found
    /// anew on every attempt, and an attempt that hit the event handler of an older render is repeated.
    /// </summary>
    private static async Task DispatchAsync(
        IRenderedComponent<MudDialogProvider> provider,
        string selector,
        Func<IElement, Task> dispatch)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await dispatch(provider.Find(selector));
                return;
            }
            catch (UnknownEventHandlerIdException) when (attempt < 5)
            {
                // A render between Find and the dispatch replaced the handler; try again with the current markup.
            }
        }
    }

    private void Suggest(string email, SuggestOrganizationFromEmail.Suggestion suggestion) =>
        _suggestOrganization.Handle(new SuggestOrganizationFromEmail.Query(email), Arg.Any<CancellationToken>())
            .Returns(Result<SuggestOrganizationFromEmail.Result>.Success(new SuggestOrganizationFromEmail.Result(suggestion)));

    private async Task<(IRenderedComponent<MudDialogProvider> Provider, IDialogReference Dialog)> OpenDialogAsync(Guid? contactId)
    {
        var provider = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        var parameters = new DialogParameters<ContactDialog> { { d => d.ContactId, contactId } };
        var dialog = await provider.InvokeAsync(() =>
            Services.GetRequiredService<IDialogService>().ShowAsync<ContactDialog>("Kontakt", parameters));
        return (provider, dialog);
    }

    private static IEnumerable<string> ErrorLabels(IRenderedComponent<MudDialogProvider> provider) =>
        provider.FindAll("label.mud-input-error").Select(l => l.TextContent.Trim());

    private static Task<Result<T>> Fail<T>(Error error) => Task.FromResult(Result<T>.Failure(error));
}
