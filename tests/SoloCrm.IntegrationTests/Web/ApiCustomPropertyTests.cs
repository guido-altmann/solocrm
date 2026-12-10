using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.ApiKeys;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Domain.Auditing;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Web.Endpoints;
using static SoloCrm.IntegrationTests.Web.CrmWebApplicationFactory;

namespace SoloCrm.IntegrationTests.Web;

/// <summary>Custom properties in the REST API (SPEC 5, 2.7).</summary>
[Trait("Category", "Integration")]
[Collection(WebHostTests.Name)]
public sealed class ApiCustomPropertyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private CrmWebApplicationFactory _factory = null!;
    private string _key = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var connectionString = await CreateDatabaseAsync(postgres, Ct);
        _factory = new CrmWebApplicationFactory(connectionString, AdminEmail, AdminPassword);
        _key = (await SendAsync<CreateApiKey.Command, CreateApiKey.Result>(new CreateApiKey.Command("n8n"))).Value.Key;
        await DefineAsync(PropertyEntityType.Contact, "Stufe", PropertyType.Select, ["Gold", "Silber"]);
        await DefineAsync(PropertyEntityType.Contact, "Budget", PropertyType.Number);
        await DefineAsync(PropertyEntityType.Contact, "Newsletter", PropertyType.Boolean);
        await DefineAsync(PropertyEntityType.Opportunity, "Start", PropertyType.Date);
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task PostContact_CustomProperties_StoresAndReturnsThemInDefinitionOrder()
    {
        var response = await CreateClient().PostAsync("/api/v1/contacts", Json("""
            { "lastName": "Lovelace", "customProperties": { "newsletter": true, "budget": 1200.50, "stufe": "gold", "HubSpotRecordId": "4711" } }
            """), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var properties = (await ReadAsync(response)).GetProperty("customProperties");
        properties.EnumerateObject().Select(p => p.Name).Should().Equal("HubSpotRecordId", "stufe", "budget", "newsletter");
        properties.GetProperty("stufe").GetString().Should().Be("Gold");
        properties.GetProperty("budget").GetDecimal().Should().Be(1200.5m);
        properties.GetProperty("newsletter").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task PostContact_InvalidCustomProperties_CreatesNothingAndReportsEachKey()
    {
        var client = CreateClient();

        var response = await client.PostAsync("/api/v1/contacts", Json("""
            { "lastName": "Lovelace", "customProperties": { "stufe": "Bronze", "unbekannt": "x", "budget": [1] } }
            """), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(response)).GetProperty("errors").EnumerateObject().Select(p => p.Name)
            .Should().BeEquivalentTo(["customProperties.budget"], "the shape is checked before the handler runs");
        var second = await client.PostAsync("/api/v1/contacts", Json("""
            { "lastName": "Lovelace", "customProperties": { "stufe": "Bronze", "unbekannt": "x" } }
            """), Ct);
        (await ReadAsync(second)).GetProperty("errors").EnumerateObject().Select(p => p.Name)
            .Should().BeEquivalentTo(["customProperties.stufe", "customProperties.unbekannt"]);
        await using var db = CreateDbContext(_factory.ConnectionString);
        (await db.Contacts.CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task PatchContact_CustomProperties_MergesPerKeyInOneAuditEntry()
    {
        var client = CreateClient();
        var id = await CreateContactAsync(client, """{ "stufe": "Gold", "budget": 10 }""");

        var response = await PatchAsync(client, $"/api/v1/contacts/{id}", """
            { "jobTitle": "CTO", "customProperties": { "budget": null, "newsletter": true } }
            """);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var patched = await ReadAsync(response);
        patched.GetProperty("jobTitle").GetString().Should().Be("CTO");
        patched.GetProperty("customProperties").EnumerateObject().Select(p => p.Name).Should().Equal("stufe", "newsletter");
        await using var db = CreateDbContext(_factory.ConnectionString);
        var updates = await db.AuditEntries.Where(e => e.EntityId == id && e.Action == AuditAction.Updated).ToListAsync(Ct);
        updates.Should().ContainSingle().Which.Changes.Select(c => c.Field).Should().BeEquivalentTo("JobTitle", "CustomProperties");
    }

    [Fact]
    public async Task PatchContact_CustomPropertiesNull_ClearsAllValues()
    {
        var client = CreateClient();
        var id = await CreateContactAsync(client, """{ "stufe": "Gold", "newsletter": true }""");

        var patched = await ReadAsync(await PatchAsync(client, $"/api/v1/contacts/{id}", """{ "customProperties": null }"""));

        patched.GetProperty("customProperties").EnumerateObject().Should().BeEmpty();
    }

    [Fact]
    public async Task PatchContact_InvalidValue_ChangesNothing()
    {
        var client = CreateClient();
        var id = await CreateContactAsync(client, """{ "stufe": "Gold" }""");

        var response = await PatchAsync(client, $"/api/v1/contacts/{id}", """
            { "jobTitle": "CTO", "customProperties": { "budget": "viel" } }
            """);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(response)).GetProperty("errors").GetProperty("customProperties.budget")[0].GetString()
            .Should().Be("Der Wert passt nicht zum Typ des Feldes.");
        var current = await ReadAsync(await client.GetAsync($"/api/v1/contacts/{id}", Ct));
        current.GetProperty("jobTitle").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task ListContacts_CustomPropertyFilters_CombineWithAnd()
    {
        var client = CreateClient();
        var gold = await CreateContactAsync(client, """{ "stufe": "Gold", "budget": 1.5, "newsletter": true }""");
        await CreateContactAsync(client, """{ "stufe": "Gold" }""");
        await CreateContactAsync(client, """{ "stufe": "Silber", "budget": 1.5 }""");

        var list = await ReadAsync(await client.GetAsync(
            "/api/v1/contacts?customProperty=stufe:gold&customProperty=budget:1.50&customProperty=newsletter:true", Ct));
        var filled = await ReadAsync(await client.GetAsync("/api/v1/contacts?customProperty=budget:*", Ct));

        list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(gold);
        list.GetProperty("items")[0].GetProperty("customProperties").GetProperty("budget").GetDecimal().Should().Be(1.5m);
        filled.GetProperty("totalCount").GetInt32().Should().Be(2);
    }

    [Theory]
    [InlineData("stufe")]
    [InlineData("unbekannt:x")]
    [InlineData("budget:1,5")]
    [InlineData("newsletter:ja")]
    public async Task ListContacts_InvalidFilter_ReturnsValidationProblem(string filter)
    {
        var response = await CreateClient().GetAsync($"/api/v1/contacts?customProperty={Uri.EscapeDataString(filter)}", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(response)).GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Equal("customProperty");
    }

    [Fact]
    public async Task Opportunity_DateProperty_PostPatchAndFilter()
    {
        var client = CreateClient();
        var created = await ReadAsync(await client.PostAsync("/api/v1/opportunities",
            Json("""{ "title": "Migration", "customProperties": { "start": "2027-01-04" } }"""), Ct));
        var id = created.GetProperty("id").GetGuid();

        var patched = await ReadAsync(await PatchAsync(client, $"/api/v1/opportunities/{id}", """{ "customProperties": { "start": "2027-02-01" } }"""));
        var list = await ReadAsync(await client.GetAsync("/api/v1/opportunities?customProperty=start:2027-02-01", Ct));

        created.GetProperty("customProperties").GetProperty("start").GetString().Should().Be("2027-01-04");
        patched.GetProperty("customProperties").GetProperty("start").GetString().Should().Be("2027-02-01");
        patched.GetProperty("title").GetString().Should().Be("Migration");
        list.GetProperty("totalCount").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Organization_SystemProperty_PostAndGet()
    {
        var client = CreateClient();
        var created = await ReadAsync(await client.PostAsync("/api/v1/organizations",
            Json("""{ "name": "Contoso", "customProperties": { "VatId": "DE123456789" } }"""), Ct));

        var detail = await ReadAsync(await client.GetAsync($"/api/v1/organizations/{created.GetProperty("id").GetGuid()}", Ct));

        detail.GetProperty("customProperties").GetProperty("VatId").GetString().Should().Be("DE123456789");
    }

    [Fact]
    public async Task GetPropertyDefinitions_EntityType_ReturnsDefinitionsInOrder()
    {
        var client = CreateClient();

        var contacts = await ReadAsync(await client.GetAsync("/api/v1/property-definitions?entityType=contact", Ct));
        var all = await ReadAsync(await client.GetAsync("/api/v1/property-definitions", Ct));
        var invalid = await client.GetAsync("/api/v1/property-definitions?entityType=Task", Ct);
        var numeric = await client.GetAsync("/api/v1/property-definitions?entityType=1", Ct);

        contacts.EnumerateArray().Select(d => d.GetProperty("key").GetString()).Should().Equal("HubSpotRecordId", "stufe", "budget", "newsletter");
        contacts[1].GetProperty("type").GetString().Should().Be("Select");
        contacts[1].GetProperty("options").EnumerateArray().Select(o => o.GetString()).Should().Equal("Gold", "Silber");
        contacts[0].GetProperty("isSystem").GetBoolean().Should().BeTrue();
        all.GetArrayLength().Should().Be(11);
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        numeric.StatusCode.Should().Be(HttpStatusCode.BadRequest, "only the names are documented");
    }

    [Fact]
    public async Task OpenApi_Document_DescribesCustomProperties()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await WebLogin.PostAsync(client, AdminEmail, AdminPassword, Ct);

        var document = await client.GetStringAsync("/openapi/v1.json", Ct);

        document.Should().Contain("/api/v1/property-definitions").And.Contain("customProperties").And.Contain("customProperty");
    }

    private static async Task<Guid> CreateContactAsync(HttpClient client, string customProperties)
    {
        var response = await client.PostAsync("/api/v1/contacts",
            Json($$"""{ "lastName": "Lovelace {{Guid.NewGuid():N}}", "customProperties": {{customProperties}} }"""), Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await ReadAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task DefineAsync(PropertyEntityType entityType, string label, PropertyType type, IReadOnlyList<string>? options = null) =>
        (await SendAsync<CreatePropertyDefinition.Command, CreatePropertyDefinition.Result>(new(entityType, label, type, options)))
            .IsSuccess.Should().BeTrue();

    private HttpClient CreateClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(ApiKeyAuthentication.HeaderName, _key);
        return client;
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static Task<HttpResponseMessage> PatchAsync(HttpClient client, string path, string json)
    {
        var content = new StringContent(json, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/merge-patch+json");
        return client.PatchAsync(path, content, Ct);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private async Task<Result<TResult>> SendAsync<TCommand, TResult>(TCommand command)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICommandHandler<TCommand, TResult>>().Handle(command, Ct);
    }
}
