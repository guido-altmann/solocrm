using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Contacts;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Domain.Auditing;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.IntegrationTests.Features.CustomProperties;

/// <summary>Managing custom property definitions (SPEC 2.7).</summary>
public sealed class PropertyDefinitionHandlerTests(PostgresFixture postgres) : HandlerTest(postgres)
{
    [Fact]
    public async Task Create_ValidCommand_DerivesKeyAndAppendsToOrder()
    {
        var result = await CreateAsync(PropertyEntityType.Organization, " Größe (MA) ", PropertyType.Number);

        result.Value.Key.Should().Be("groesseMa");
        var definition = (await GetAsync(PropertyEntityType.Organization)).Single(d => d.Id == result.Value.Id);
        definition.Label.Should().Be("Größe (MA)");
        definition.SortOrder.Should().Be(6, "the six system properties of organizations come first");
        definition.IsSystem.Should().BeFalse();
    }

    [Fact]
    public async Task Create_SelectWithOptions_StoresTrimmedOptions()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Status", PropertyType.Select, [" Aktiv ", "Ruhend"])).Value.Id;

        (await GetAsync(PropertyEntityType.Contact)).Single(d => d.Id == id).Options.Should().Equal("Aktiv", "Ruhend");
    }

    [Fact]
    public async Task Create_KeyTaken_AppendsSuffix()
    {
        await CreateAsync(PropertyEntityType.Contact, "Branche", PropertyType.Text);
        await RenameAsync(PropertyEntityType.Contact, "Branche", "Branche alt");

        var result = await CreateAsync(PropertyEntityType.Contact, "Branche", PropertyType.Text);

        result.Value.Key.Should().Be("branche2");
    }

    [Theory]
    [InlineData(null, PropertyType.Text, "Label")]
    [InlineData("Status", PropertyType.Select, "Options")]
    [InlineData("Text", (PropertyType)99, "Type")]
    public async Task Create_InvalidCommand_ReturnsValidationError(string? label, PropertyType type, string field)
    {
        var result = await CreateAsync(PropertyEntityType.Contact, label, type);

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task Create_OptionsForTextProperty_ReturnsValidationError()
    {
        var result = await CreateAsync(PropertyEntityType.Contact, "Text", PropertyType.Text, ["A"]);

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey("Options");
    }

    [Fact]
    public async Task Create_LabelOfSystemPropertyInOtherCase_ReturnsDuplicateLabel()
    {
        var result = await CreateAsync(PropertyEntityType.Organization, "rechtsform", PropertyType.Text);

        result.Error.Should().Be(CustomPropertyErrors.DuplicateLabel);
    }

    [Fact]
    public async Task Create_LimitReached_ReturnsLimitReached()
    {
        for (var i = 1; i < PropertyDefinition.MaxPerEntityType; i++)
        {
            (await CreateAsync(PropertyEntityType.Contact, $"Feld {i}", PropertyType.Text)).IsSuccess.Should().BeTrue();
        }

        var result = await CreateAsync(PropertyEntityType.Contact, "Eins zu viel", PropertyType.Text);

        result.Error.Should().Be(CustomPropertyErrors.LimitReached);
    }

    [Fact]
    public async Task Update_RenamedAndSwappedOptions_RewritesValuesWithAudit()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Stufe", PropertyType.Select, ["A", "B", "C"])).Value.Id;
        var first = await CreateContactWithAsync("stufe", "A");
        var second = await CreateContactWithAsync("stufe", "B");
        var third = await CreateContactWithAsync("stufe", "C");

        var result = await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(new(
            id, "Stufe", [new("A", "B"), new("B", "A"), new("C", "Gold"), new(null, "Neu")]));

        result.Value.Options.Should().Equal("B", "A", "Gold", "Neu");
        result.Value.RewrittenRecords.Should().Be(3);
        (await ValueAsync(first, "stufe")).Should().Be(PropertyValue.Of("B"));
        (await ValueAsync(second, "stufe")).Should().Be(PropertyValue.Of("A"));
        (await ValueAsync(third, "stufe")).Should().Be(PropertyValue.Of("Gold"));
        await using var db = OpenDb();
        (await db.AuditEntries.CountAsync(e => e.EntityId == first && e.Action == AuditAction.Updated, Ct)).Should().Be(2);
    }

    [Fact]
    public async Task Update_RemovedOptionInUse_ReturnsOptionInUseAndKeepsEverything()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Stufe", PropertyType.Select, ["A", "B"])).Value.Id;
        await CreateContactWithAsync("stufe", "B");

        var result = await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(new(
            id, "Stufe neu", [new("A", "A")]));

        result.Error.Should().Be(CustomPropertyErrors.OptionInUse("B", 1));
        var definition = (await GetAsync(PropertyEntityType.Contact)).Single(d => d.Id == id);
        definition.Options.Should().Equal("A", "B");
        definition.Label.Should().Be("Stufe");
    }

    [Fact]
    public async Task Update_RemovedUnusedOption_RemovesIt()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Stufe", PropertyType.Select, ["A", "B"])).Value.Id;

        var result = await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(new(
            id, "Stufe", [new("B", "B")]));

        result.Value.Options.Should().Equal("B");
    }

    [Fact]
    public async Task Update_UnknownOriginalOption_ReturnsValidationError()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Stufe", PropertyType.Select, ["A"])).Value.Id;

        var result = await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(new(
            id, "Stufe", [new("X", "Y")]));

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey("Options");
    }

    [Fact]
    public async Task Update_OptionsForTextProperty_ReturnsValidationError()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Text", PropertyType.Text)).Value.Id;

        var result = await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(new(id, "Text", [new(null, "A")]));

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey("Options");
    }

    [Fact]
    public async Task Update_SystemPropertyLabel_RenamesIt()
    {
        var legalForm = (await GetAsync(PropertyEntityType.Organization)).Single(d => d.Key == "LegalForm");

        var result = await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(new(legalForm.Id, "Gesellschaftsform"));

        result.Value.Label.Should().Be("Gesellschaftsform");
    }

    [Fact]
    public async Task Update_UnknownId_ReturnsNotFound()
    {
        var result = await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(new(Guid.CreateVersion7(), "X"));

        result.Error.Should().Be(CustomPropertyErrors.NotFound);
    }

    [Fact]
    public async Task Reorder_AllDefinitions_AppliesOrder()
    {
        var ids = (await GetAsync(PropertyEntityType.Organization)).Select(d => d.Id).Reverse().ToList();

        var result = await SendAsync<ReorderPropertyDefinitions.Command, ReorderPropertyDefinitions.Result>(
            new(PropertyEntityType.Organization, ids));

        result.Value.Count.Should().Be(6);
        (await GetAsync(PropertyEntityType.Organization)).Select(d => d.Id).Should().Equal(ids);
    }

    [Fact]
    public async Task Reorder_Incomplete_ReturnsError()
    {
        var ids = (await GetAsync(PropertyEntityType.Organization)).Select(d => d.Id).Skip(1).ToList();

        var result = await SendAsync<ReorderPropertyDefinitions.Command, ReorderPropertyDefinitions.Result>(
            new(PropertyEntityType.Organization, ids));

        result.Error.Should().Be(CustomPropertyErrors.IncompleteOrder);
    }

    [Fact]
    public async Task Delete_UsedDefinition_RemovesValuesWithAuditAndTheDefinition()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Branche", PropertyType.Text)).Value.Id;
        var contact = await CreateContactWithAsync("branche", "IT");
        await SendAsync<ArchiveContact.Command, ArchiveContact.Result>(new ArchiveContact.Command(contact));
        var usage = await QueryAsync<GetPropertyDefinitionUsage.Query, GetPropertyDefinitionUsage.Result>(new(id));
        usage.Value.RecordCount.Should().Be(1);

        var result = await SendAsync<DeletePropertyDefinition.Command, DeletePropertyDefinition.Result>(new(id));

        result.Value.RemovedValues.Should().Be(1);
        (await ValueAsync(contact, "branche")).Should().BeNull();
        (await GetAsync(PropertyEntityType.Contact)).Should().NotContain(d => d.Id == id);
        await using var db = OpenDb();
        (await db.AuditEntries.Where(e => e.EntityId == contact).ToListAsync(Ct))
            .Should().Contain(e => e.Changes.Any(c => c.Field == "CustomProperties" && c.New == "{}"));
    }

    [Fact]
    public async Task Delete_SystemProperty_ReturnsError()
    {
        var vatId = (await GetAsync(PropertyEntityType.Organization)).Single(d => d.Key == "VatId");

        var result = await SendAsync<DeletePropertyDefinition.Command, DeletePropertyDefinition.Result>(new(vatId.Id));

        result.Error.Should().Be(CustomPropertyErrors.SystemProperty);
    }

    [Fact]
    public async Task Usage_SelectProperty_CountsPerOption()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Stufe", PropertyType.Select, ["A", "B"])).Value.Id;
        await CreateContactWithAsync("stufe", "A");
        await CreateContactWithAsync("stufe", "A");

        var usage = await QueryAsync<GetPropertyDefinitionUsage.Query, GetPropertyDefinitionUsage.Result>(new(id));

        usage.Value.RecordCount.Should().Be(2);
        usage.Value.Options.Should().Equal(new GetPropertyDefinitionUsage.OptionUsage("A", 2), new GetPropertyDefinitionUsage.OptionUsage("B", 0));
    }

    [Fact]
    public async Task Get_AllTypes_ReturnsSystemPropertiesInOrder()
    {
        var result = await QueryAsync<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result>(new());

        result.Value.Items.Select(d => d.Key).Should().Equal(
            "HubSpotRecordId", "LegalForm", "RegisterCourt", "RegisterNumber", "ManagingDirectors", "VatId", "HubSpotRecordId");
    }

    [Fact]
    public async Task Create_KeyOfStoredValueWithoutDefinition_AppendsSuffix()
    {
        var contact = await CreateContactWithAsync("HubSpotRecordId", "1");
        await using (var db = OpenDb())
        {
            await db.Database.ExecuteSqlAsync(
                $$"""UPDATE contacts SET custom_properties = custom_properties || '{"industry": "IT"}'::jsonb WHERE id = {{contact}}""", Ct);
        }

        var result = await CreateAsync(PropertyEntityType.Contact, "Industry", PropertyType.Number);

        result.Value.Key.Should().Be("industry2", "the undefined value must not resurface under the new number property");
    }

    [Fact]
    public async Task Create_SelectProperty_AuditsOptionsAsJson()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Größe", PropertyType.Select, ["Groß", "Klein"])).Value.Id;

        await using var db = OpenDb();
        var entry = await db.AuditEntries.SingleAsync(e => e.EntityId == id, Ct);
        entry.Changes.Should().ContainSingle(c => c.Field == "Options").Which.New.Should().Be("""["Groß","Klein"]""");
    }

    [Fact]
    public async Task Update_RenamedOption_AuditsOldAndNewOptions()
    {
        var id = (await CreateAsync(PropertyEntityType.Contact, "Stufe", PropertyType.Select, ["A", "B"])).Value.Id;

        await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(
            new(id, "Stufe", [new("A", "C"), new("B", "B")]));

        await using var db = OpenDb();
        var entry = await db.AuditEntries.SingleAsync(e => e.EntityId == id && e.Action == AuditAction.Updated, Ct);
        entry.Changes.Should().ContainSingle(c => c.Field == "Options")
            .Which.Should().Match<AuditChange>(c => c.Old == """["A","B"]""" && c.New == """["C","B"]""");
    }

    [Fact]
    public async Task Get_UndefinedEntityType_ReturnsValidationError()
    {
        var result = await QueryAsync<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result>(new((PropertyEntityType)99));

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey("EntityType");
    }

    [Fact]
    public async Task Usage_EmptyId_ReturnsValidationError()
    {
        var result = await QueryAsync<GetPropertyDefinitionUsage.Query, GetPropertyDefinitionUsage.Result>(new(Guid.Empty));

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey("Id");
    }

    [Fact]
    public async Task Usage_UnknownId_ReturnsNotFound()
    {
        var result = await QueryAsync<GetPropertyDefinitionUsage.Query, GetPropertyDefinitionUsage.Result>(new(Guid.CreateVersion7()));

        result.Error.Should().Be(CustomPropertyErrors.NotFound);
    }

    [Fact]
    public async Task Reorder_InvalidCommand_ReturnsValidationError()
    {
        var result = await SendAsync<ReorderPropertyDefinitions.Command, ReorderPropertyDefinitions.Result>(
            new((PropertyEntityType)99, null!));

        var errors = result.Error.Should().BeOfType<ValidationError>().Which.Errors;
        errors.Should().ContainKey("EntityType");
        errors.Should().ContainKey("OrderedIds");
    }

    [Fact]
    public async Task Delete_EmptyId_ReturnsValidationError()
    {
        var result = await SendAsync<DeletePropertyDefinition.Command, DeletePropertyDefinition.Result>(new(Guid.Empty));

        result.Error.Should().BeOfType<ValidationError>().Which.Errors.Should().ContainKey("Id");
    }

    private Task<Result<CreatePropertyDefinition.Result>> CreateAsync(
        PropertyEntityType entityType, string? label, PropertyType type, IReadOnlyList<string>? options = null) =>
        SendAsync<CreatePropertyDefinition.Command, CreatePropertyDefinition.Result>(new(entityType, label, type, options));

    private async Task RenameAsync(PropertyEntityType entityType, string label, string newLabel)
    {
        var definition = (await GetAsync(entityType)).Single(d => d.Label == label);
        await SendAsync<UpdatePropertyDefinition.Command, UpdatePropertyDefinition.Result>(new(definition.Id, newLabel));
    }

    private async Task<IReadOnlyList<PropertyDefinitionItem>> GetAsync(PropertyEntityType entityType) =>
        (await QueryAsync<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result>(new(entityType))).Value.Items;

    private async Task<Guid> CreateContactWithAsync(string key, string value)
    {
        var id = (await SendAsync<CreateContact.Command, CreateContact.Result>(new CreateContact.Command("Ada", $"Lovelace {Guid.NewGuid():N}"))).Value.Id;
        var set = await SendAsync<SetCustomProperties.Command, SetCustomProperties.Result>(new(
            PropertyEntityType.Contact, id, new Dictionary<string, PropertyValue?> { [key] = PropertyValue.Of(value) }));
        set.IsSuccess.Should().BeTrue();
        return id;
    }

    private async Task<PropertyValue?> ValueAsync(Guid contactId, string key)
    {
        await using var db = OpenDb();
        var values = await db.Contacts.Where(c => c.Id == contactId).Select(c => c.CustomProperties).SingleAsync(Ct);
        return values.TryGetValue(key, out var value) ? value : null;
    }
}
