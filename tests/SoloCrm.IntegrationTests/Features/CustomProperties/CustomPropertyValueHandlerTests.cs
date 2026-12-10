using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Contacts;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Application.Features.Opportunities;
using SoloCrm.Application.Features.Organizations;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.IntegrationTests.Features.CustomProperties;

/// <summary>Reading, setting and filtering custom property values (SPEC 2.7), and their place in the GDPR export.</summary>
public sealed class CustomPropertyValueHandlerTests(PostgresFixture postgres) : HandlerTest(postgres)
{
    [Fact]
    public async Task Set_ValidValues_NormalizesAndStoresThem()
    {
        await DefineAsync(PropertyEntityType.Opportunity, "Budget", PropertyType.Number);
        await DefineAsync(PropertyEntityType.Opportunity, "Start", PropertyType.Date);
        await DefineAsync(PropertyEntityType.Opportunity, "Remote möglich", PropertyType.Boolean);
        var id = (await SendAsync<CreateOpportunity.Command, CreateOpportunity.Result>(new CreateOpportunity.Command("Migration"))).Value.Id;

        var result = await SetAsync(PropertyEntityType.Opportunity, id, new()
        {
            ["budget"] = PropertyValue.Of(48_500.00m),
            ["start"] = PropertyValue.Of(" 2027-01-04 "),
            ["remoteMoeglich"] = PropertyValue.True,
        });

        result.Value.Values.Should().BeEquivalentTo(new Dictionary<string, PropertyValue>
        {
            ["budget"] = PropertyValue.Of(48_500m),
            ["start"] = PropertyValue.Of(new DateOnly(2027, 1, 4)),
            ["remoteMoeglich"] = PropertyValue.True,
        });
    }

    [Fact]
    public async Task Set_NullOrBlank_ClearsTheValue()
    {
        var id = await CreateOrganizationAsync("Contoso");
        await SetAsync(PropertyEntityType.Organization, id, new() { ["VatId"] = PropertyValue.Of("DE1"), ["LegalForm"] = PropertyValue.Of("GmbH") });

        var result = await SetAsync(PropertyEntityType.Organization, id, new() { ["VatId"] = null, ["LegalForm"] = PropertyValue.Of(" ") });

        result.Value.Values.Should().BeEmpty();
    }

    [Fact]
    public async Task Set_InvalidAndUnknownValues_ReportsErrorsPerKeyAndChangesNothing()
    {
        await DefineAsync(PropertyEntityType.Contact, "Website", PropertyType.Url);
        var id = await CreateContactAsync();

        var result = await SetAsync(PropertyEntityType.Contact, id, new()
        {
            ["website"] = PropertyValue.Of("example.com"),
            ["unbekannt"] = PropertyValue.Of("x"),
            ["HubSpotRecordId"] = PropertyValue.Of("4711"),
        });

        var errors = result.Error.Should().BeOfType<ValidationError>().Which.Errors;
        errors.Keys.Should().BeEquivalentTo("website", "unbekannt");
        errors["website"].Should().Equal("Bitte eine vollständige Adresse mit http:// oder https:// angeben.");
        (await GetAsync(PropertyEntityType.Contact, id)).Should().OnlyContain(i => i.Value == null);
    }

    [Fact]
    public async Task Set_PropertyOfOtherEntityType_ReportsUnknownField()
    {
        var id = await CreateContactAsync();

        var result = await SetAsync(PropertyEntityType.Contact, id, new() { ["VatId"] = PropertyValue.Of("DE1") });

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey("VatId");
    }

    [Fact]
    public async Task Set_UnknownRecord_ReturnsRecordNotFound()
    {
        var result = await SetAsync(PropertyEntityType.Contact, Guid.CreateVersion7(), new() { ["HubSpotRecordId"] = PropertyValue.Of("1") });

        result.Error.Should().Be(CustomPropertyErrors.RecordNotFound);
    }

    [Fact]
    public async Task Get_Record_ReturnsAllDefinitionsInOrderWithValues()
    {
        var id = await CreateOrganizationAsync("Contoso");
        await SetAsync(PropertyEntityType.Organization, id, new() { ["VatId"] = PropertyValue.Of("DE1") });

        var items = await GetAsync(PropertyEntityType.Organization, id);

        items.Select(i => i.Definition.Key).Should().Equal(
            "LegalForm", "RegisterCourt", "RegisterNumber", "ManagingDirectors", "VatId", "HubSpotRecordId");
        items.Single(i => i.Definition.Key == "VatId").Value.Should().Be(PropertyValue.Of("DE1"));
        items.Where(i => i.Definition.Key != "VatId").Should().OnlyContain(i => i.Value == null);
    }

    [Fact]
    public async Task Set_InvalidCommand_ReturnsValidationError()
    {
        var result = await SendAsync<SetCustomProperties.Command, SetCustomProperties.Result>(
            new((PropertyEntityType)99, Guid.Empty, null!));

        var errors = result.Error.Should().BeOfType<ValidationError>().Which.Errors;
        errors.Should().ContainKeys("EntityType", "RecordId", "Values");
    }

    [Fact]
    public async Task Get_InvalidQuery_ReturnsValidationError()
    {
        var result = await QueryAsync<GetCustomProperties.Query, GetCustomProperties.Result>(new((PropertyEntityType)99, Guid.Empty));

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKeys("EntityType", "RecordId");
    }

    [Fact]
    public async Task Get_UnknownRecord_ReturnsRecordNotFound()
    {
        var result = await QueryAsync<GetCustomProperties.Query, GetCustomProperties.Result>(
            new(PropertyEntityType.Organization, Guid.CreateVersion7()));

        result.Error.Should().Be(CustomPropertyErrors.RecordNotFound);
    }

    [Fact]
    public async Task GetContacts_Filters_CombineWithAnd()
    {
        await DefineAsync(PropertyEntityType.Contact, "Stufe", PropertyType.Select, ["Gold", "Silber"]);
        await DefineAsync(PropertyEntityType.Contact, "Newsletter", PropertyType.Boolean);
        var gold = await CreateContactAsync(new() { ["stufe"] = PropertyValue.Of("Gold"), ["newsletter"] = PropertyValue.True });
        var goldWithout = await CreateContactAsync(new() { ["stufe"] = PropertyValue.Of("Gold") });
        var silver = await CreateContactAsync(new() { ["stufe"] = PropertyValue.Of("Silber"), ["newsletter"] = PropertyValue.True });
        var none = await CreateContactAsync();

        (await ContactIdsAsync(new CustomPropertyFilter("stufe", CustomPropertyFilterKind.Equals, PropertyValue.Of("gold"))))
            .Should().BeEquivalentTo([gold, goldWithout]);
        (await ContactIdsAsync(
                new CustomPropertyFilter("stufe", CustomPropertyFilterKind.Equals, PropertyValue.Of("Gold")),
                new CustomPropertyFilter("newsletter", CustomPropertyFilterKind.Filled)))
            .Should().Equal(gold);
        (await ContactIdsAsync(new CustomPropertyFilter("newsletter", CustomPropertyFilterKind.Empty)))
            .Should().BeEquivalentTo([goldWithout, none]);
        (await ContactIdsAsync(new CustomPropertyFilter("stufe", CustomPropertyFilterKind.Filled)))
            .Should().BeEquivalentTo([gold, goldWithout, silver]);
    }

    [Fact]
    public async Task GetOrganizations_TextFilter_IgnoresCase()
    {
        var contoso = await CreateOrganizationAsync("Contoso");
        await CreateOrganizationAsync("Fabrikam");
        await SetAsync(PropertyEntityType.Organization, contoso, new() { ["LegalForm"] = PropertyValue.Of("GmbH") });

        var result = await QueryAsync<GetOrganizations.Query, GetOrganizations.Result>(new GetOrganizations.Query(
            CustomPropertyFilters: [new CustomPropertyFilter("LegalForm", CustomPropertyFilterKind.Equals, PropertyValue.Of("gmbh"))]));

        result.Value.Items.Select(o => o.Id).Should().Equal(contoso);
        result.Value.TotalCount.Should().Be(1);
    }

    [Fact]
    public async Task GetOpportunities_NumberFilter_MatchesEqualNumbers()
    {
        await DefineAsync(PropertyEntityType.Opportunity, "Budget", PropertyType.Number);
        var id = (await SendAsync<CreateOpportunity.Command, CreateOpportunity.Result>(new CreateOpportunity.Command("Migration"))).Value.Id;
        await SendAsync<CreateOpportunity.Command, CreateOpportunity.Result>(new CreateOpportunity.Command("Andere"));
        await SetAsync(PropertyEntityType.Opportunity, id, new() { ["budget"] = PropertyValue.Of(1.5m) });

        var result = await QueryAsync<GetOpportunities.Query, GetOpportunities.Result>(new GetOpportunities.Query(
            CustomPropertyFilters: [new CustomPropertyFilter("budget", CustomPropertyFilterKind.Equals, PropertyValue.Of(1.50m))]));

        result.Value.Items.Select(o => o.Id).Should().Equal(id);
    }

    [Theory]
    [InlineData("unbekannt", "x")]
    [InlineData("HubSpotRecordId", "")]
    public async Task GetContacts_InvalidFilter_ReturnsValidationError(string key, string value)
    {
        var result = await QueryAsync<GetContacts.Query, GetContacts.Result>(new GetContacts.Query(
            CustomPropertyFilters: [new CustomPropertyFilter(key, CustomPropertyFilterKind.Equals, PropertyValue.Of(value))]));

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey("CustomPropertyFilters");
    }

    [Fact]
    public async Task Export_ContactWithCustomProperties_ListsThemInDefinitionOrder()
    {
        await DefineAsync(PropertyEntityType.Contact, "Budget", PropertyType.Number);
        var id = await CreateContactAsync(new() { ["budget"] = PropertyValue.Of(10m), ["HubSpotRecordId"] = PropertyValue.Of("4711") });
        await using (var db = OpenDb())
        {
            await db.Database.ExecuteSqlAsync(
                $$"""UPDATE contacts SET custom_properties = custom_properties || '{"altKey": "alt"}'::jsonb WHERE id = {{id}}""", Ct);
        }

        var export = await QueryAsync<ExportContactData.Query, ExportContactData.Result>(new ExportContactData.Query(id));

        export.Value.Contact.CustomProperties.Should().Equal(
            new ExportContactData.CustomPropertyData("HubSpotRecordId", "HubSpot-ID", "4711"),
            new ExportContactData.CustomPropertyData("budget", "Budget", 10m),
            new ExportContactData.CustomPropertyData("altKey", "altKey", "alt"));
    }

    private async Task DefineAsync(PropertyEntityType entityType, string label, PropertyType type, IReadOnlyList<string>? options = null) =>
        (await SendAsync<CreatePropertyDefinition.Command, CreatePropertyDefinition.Result>(new(entityType, label, type, options)))
            .IsSuccess.Should().BeTrue();

    private Task<Result<SetCustomProperties.Result>> SetAsync(
        PropertyEntityType entityType, Guid id, Dictionary<string, PropertyValue?> values) =>
        SendAsync<SetCustomProperties.Command, SetCustomProperties.Result>(new(entityType, id, values));

    private async Task<IReadOnlyList<GetCustomProperties.Item>> GetAsync(PropertyEntityType entityType, Guid id) =>
        (await QueryAsync<GetCustomProperties.Query, GetCustomProperties.Result>(new(entityType, id))).Value.Items;

    private async Task<Guid> CreateContactAsync(Dictionary<string, PropertyValue?>? values = null)
    {
        var id = (await SendAsync<CreateContact.Command, CreateContact.Result>(
            new CreateContact.Command("Ada", $"Lovelace {Guid.NewGuid():N}"))).Value.Id;
        if (values is not null)
        {
            (await SetAsync(PropertyEntityType.Contact, id, values)).IsSuccess.Should().BeTrue();
        }

        return id;
    }

    private async Task<Guid> CreateOrganizationAsync(string name) =>
        (await SendAsync<CreateOrganization.Command, CreateOrganization.Result>(new CreateOrganization.Command(name))).Value.Id;

    private async Task<IReadOnlyList<Guid>> ContactIdsAsync(params CustomPropertyFilter[] filters) =>
        (await QueryAsync<GetContacts.Query, GetContacts.Result>(new GetContacts.Query(CustomPropertyFilters: filters)))
            .Value.Items.Select(c => c.Id).ToList();
}
