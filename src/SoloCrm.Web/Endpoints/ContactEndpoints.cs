using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Common;
using SoloCrm.Application.Features.Contacts;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Application.Features.Organizations;
using SoloCrm.Application.Features.Tags;
using SoloCrm.Application.Features.Timeline;
using SoloCrm.Domain.Common;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Web.Endpoints;

/// <summary><c>/api/v1/contacts</c> (SPEC 5); typical n8n lead intake via <c>POST</c>.</summary>
internal static class ContactEndpoints
{
    private static readonly string[] PatchFields =
        ["firstName", "lastName", "email", "phone", "jobTitle", "linkedInUrl", "organizationId", "source", ApiCustomProperties.Field, .. ApiAddress.Fields];

    public static void MapContactEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/contacts").WithTags("Kontakte");

        group.MapGet("/", ListAsync)
            .WithSummary("Kontakte auflisten (Suche wie in der Oberfläche, Tags ODER-verknüpft)")
            .Produces<PageResponse<ContactListItem>>()
            .ProducesValidationProblem();

        group.MapGet("/{id:guid}", GetAsync)
            .WithSummary("Kontakt lesen")
            .Produces<ContactDetail>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}/export", ExportAsync)
            .WithSummary("DSGVO-Auskunft: alle Daten des Kontakts als JSON (US-19, formatVersion 2)")
            .Produces<ExportContactData.Result>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", CreateAsync)
            .WithSummary("Kontakt anlegen")
            .Produces<ContactDetail>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPatch("/{id:guid}", PatchAsync)
            .WithSummary("Kontakt ändern (JSON Merge Patch: fehlendes Feld bleibt, null leert)")
            .Accepts<JsonObject>(MergePatch.ContentType, "application/json")
            .Produces<ContactDetail>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<IResult> ListAsync(
        string? search,
        string[]? tag,
        int? page,
        int? pageSize,
        string[]? customProperty,
        IQueryHandler<GetContacts.Query, GetContacts.Result> getContacts,
        IQueryHandler<GetTags.Query, GetTags.Result> getTags,
        IQueryHandler<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result> getDefinitions,
        CancellationToken cancellationToken)
    {
        if (ApiQuery.ValidatePaging(page, pageSize, out var pageIndex, out var size) is { } invalid)
        {
            return invalid;
        }

        var definitions = await ApiCustomProperties.DefinitionsAsync(getDefinitions, PropertyEntityType.Contact, cancellationToken);
        if (ApiCustomProperties.ParseFilters(customProperty, definitions, out var filters) is { } invalidFilter)
        {
            return invalidFilter;
        }

        var (tagIds, matchesNothing) = await ApiQuery.ResolveTagsAsync(tag, getTags, cancellationToken);
        if (matchesNothing)
        {
            return TypedResults.Ok(ApiQuery.EmptyPage<ContactListItem>(pageIndex, size));
        }

        var result = await getContacts.Handle(
            new GetContacts.Query(Search: search, PageIndex: pageIndex, PageSize: size, TagIds: tagIds, CustomPropertyFilters: filters), cancellationToken);
        return result.Match<IResult>(
            r => TypedResults.Ok(new PageResponse<ContactListItem>(
                [.. r.Items.Select(c => new ContactListItem(
                    c.Id, c.FirstName, c.LastName, c.Email, c.Phone, c.JobTitle, c.OrganizationId, c.OrganizationName,
                    c.Source, c.IsArchived, c.CreatedAt, TagResponse.From(c.Tags),
                    ApiCustomProperties.ToResponse(definitions, c.CustomProperties)))],
                pageIndex + 1,
                size,
                r.TotalCount)),
            ApiResults.Problem);
    }

    private static Task<IResult> GetAsync(
        Guid id,
        IQueryHandler<GetContact.Query, GetContact.Result> getContact,
        IQueryHandler<GetRecordTags.Query, GetRecordTags.Result> getRecordTags,
        IQueryHandler<GetCustomProperties.Query, GetCustomProperties.Result> getValues,
        CancellationToken cancellationToken) =>
        LoadAsync(id, getContact, getRecordTags, getValues, created: false, cancellationToken);

    /// <summary>The same document as the download in the UI (iteration 6 decision 5); erasure is UI only.</summary>
    private static async Task<IResult> ExportAsync(
        Guid id,
        IQueryHandler<ExportContactData.Query, ExportContactData.Result> exportContactData,
        CancellationToken cancellationToken)
    {
        var result = await exportContactData.Handle(new ExportContactData.Query(id), cancellationToken);
        return result.Match(
            export => TypedResults.Text(ExportContactData.ToJson(export), "application/json"),
            ApiResults.Problem);
    }

    private static async Task<IResult> CreateAsync(
        CreateContactRequest request,
        ICommandHandler<CreateContact.Command, CreateContact.Result> createContact,
        IQueryHandler<FindOrganizationByName.Query, FindOrganizationByName.Result> findOrganization,
        IQueryHandler<GetContact.Query, GetContact.Result> getContact,
        IQueryHandler<GetRecordTags.Query, GetRecordTags.Result> getRecordTags,
        IQueryHandler<GetCustomProperties.Query, GetCustomProperties.Result> getValues,
        CancellationToken cancellationToken)
    {
        var customErrors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var customProperties = ApiCustomProperties.Parse(request.CustomProperties, customErrors);
        if (customErrors.Count > 0)
        {
            return ApiResults.ValidationProblem(customErrors);
        }

        var organizationId = request.OrganizationId;
        string? newOrganizationName = null;
        if (organizationId is null && !string.IsNullOrWhiteSpace(request.OrganizationName))
        {
            var existing = await findOrganization.Handle(new FindOrganizationByName.Query(request.OrganizationName), cancellationToken);
            if (existing.IsFailure)
            {
                return ApiResults.Problem(existing.Error);
            }

            organizationId = existing.Value.Id;
            newOrganizationName = organizationId is null ? request.OrganizationName : null;
        }

        var result = await createContact.Handle(
            new CreateContact.Command(
                request.FirstName,
                request.LastName,
                request.Email,
                request.Phone,
                request.JobTitle,
                request.LinkedInUrl,
                organizationId,
                newOrganizationName,
                request.Source,
                new AddressData(request.Street, request.Street2, request.PostalCode, request.City, request.Region, request.CountryCode),
                request.OrganizationFromEmailDomain,
                CustomProperties: customProperties),
            cancellationToken);

        return result.IsSuccess
            ? await LoadAsync(result.Value.Id, getContact, getRecordTags, getValues, created: true, cancellationToken, ToResponse(result.Value.DomainOrganization))
            : ApiResults.Problem(result.Error);
    }

    private static async Task<IResult> PatchAsync(
        Guid id,
        JsonObject? body,
        IOptions<JsonOptions> json,
        IQueryHandler<GetContact.Query, GetContact.Result> getContact,
        ICommandHandler<UpdateContact.Command, UpdateContact.Result> updateContact,
        IQueryHandler<GetRecordTags.Query, GetRecordTags.Result> getRecordTags,
        IQueryHandler<GetCustomProperties.Query, GetCustomProperties.Result> getValues,
        CancellationToken cancellationToken)
    {
        var current = await getContact.Handle(new GetContact.Query(id), cancellationToken);
        if (current.IsFailure)
        {
            return ApiResults.Problem(current.Error);
        }

        var c = current.Value;
        var patch = MergePatch.Parse(body, PatchFields, json.Value.SerializerOptions);
        var command = new UpdateContact.Command(
            id,
            patch.Value("firstName", c.FirstName),
            patch.Value("lastName", c.LastName),
            patch.Value("email", c.Email),
            patch.Value("phone", c.Phone),
            patch.Value("jobTitle", c.JobTitle),
            patch.Value("linkedInUrl", c.LinkedInUrl),
            patch.Value("organizationId", c.OrganizationId),
            null,
            patch.Value<LeadSource?>("source", c.Source),
            ApiAddress.Patch(patch, c.Address))
        {
            CustomProperties = await ApiCustomProperties.PatchAsync(
                body, patch, getValues, PropertyEntityType.Contact, id, cancellationToken),
        };
        if (!patch.IsValid)
        {
            return patch.ValidationProblem();
        }

        var result = await updateContact.Handle(command, cancellationToken);
        return result.IsSuccess
            ? await LoadAsync(id, getContact, getRecordTags, getValues, created: false, cancellationToken)
            : ApiResults.Problem(result.Error);
    }

    private static async Task<IResult> LoadAsync(
        Guid id,
        IQueryHandler<GetContact.Query, GetContact.Result> getContact,
        IQueryHandler<GetRecordTags.Query, GetRecordTags.Result> getRecordTags,
        IQueryHandler<GetCustomProperties.Query, GetCustomProperties.Result> getValues,
        bool created,
        CancellationToken cancellationToken,
        DomainOrganizationResponse? domainOrganization = null)
    {
        var contact = await getContact.Handle(new GetContact.Query(id), cancellationToken);
        if (contact.IsFailure)
        {
            return ApiResults.Problem(contact.Error);
        }

        var tags = await getRecordTags.Handle(new GetRecordTags.Query(TimelineRecordType.Contact, id), cancellationToken);
        var c = contact.Value;
        var detail = new ContactDetail(
            c.Id, c.FirstName, c.LastName, c.Email, c.Phone, c.JobTitle, c.LinkedInUrl, c.OrganizationId, c.OrganizationName,
            c.Source, c.IsArchived, c.Address.Street, c.Address.Street2, c.Address.PostalCode, c.Address.City, c.Address.Region,
            c.Address.CountryCode, tags.IsSuccess ? TagResponse.From(tags.Value.Items) : [],
            ApiCustomProperties.ToResponse(await ApiCustomProperties.ValuesAsync(getValues, PropertyEntityType.Contact, id, cancellationToken)),
            domainOrganization);

        return created ? TypedResults.Created($"{ApiEndpoints.BasePath}/contacts/{id}", detail) : TypedResults.Ok(detail);
    }

    private static DomainOrganizationResponse? ToResponse(CreateContact.DomainOrganization? organization) =>
        organization is null
            ? null
            : new DomainOrganizationResponse(
                organization.Id,
                organization.Name,
                organization.Created,
                organization.IsArchived,
                organization.Enrichment switch
                {
                    CreateContact.DomainEnrichment.Requested => DomainOrganizationEnrichment.Requested,
                    CreateContact.DomainEnrichment.NotConfigured => DomainOrganizationEnrichment.NotConfigured,
                    CreateContact.DomainEnrichment.DailyLimitReached => DomainOrganizationEnrichment.DailyLimitReached,
                    _ => DomainOrganizationEnrichment.NotRequested,
                });
}
