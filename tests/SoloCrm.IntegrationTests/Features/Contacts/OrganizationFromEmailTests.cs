using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Contacts;
using SoloCrm.Domain.Enrichment;
using SoloCrm.Domain.Organizations;
using static SoloCrm.Application.Features.Contacts.CreateContact;

namespace SoloCrm.IntegrationTests.Features.Contacts;

/// <summary>SOL-47: the organization of the e-mail domain, with the enrichment agent configured.</summary>
public sealed class OrganizationFromEmailTests(PostgresFixture postgres) : HandlerTest(postgres)
{
    protected override IReadOnlyDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>
    {
        ["Ai:ProjectEndpoint"] = "https://foundry.example.test/api/projects/crm",
        ["Ai:AgentName"] = "company-enrichment",
        ["Enrichment:MaxRequestsPerDay"] = "1",
    };

    private async Task<Organization> AddOrganizationAsync(string name, string? website, bool archived = false)
    {
        var organization = Organization.Create(name, OrganizationType.Client, website);
        if (archived)
        {
            organization.Archive();
        }

        await using var db = OpenDb();
        db.Organizations.Add(organization);
        await db.SaveChangesAsync(Ct);
        return organization;
    }

    private Task<Result<Result>> CreateAsync(string? email, Guid? organizationId = null, string? newOrganizationName = null) =>
        SendAsync<Command, Result>(new Command(
            "Anna",
            "Schmidt",
            email,
            OrganizationId: organizationId,
            NewOrganizationName: newOrganizationName,
            OrganizationFromEmailDomain: true));

    [Fact]
    public async Task Handle_UnknownCompanyDomain_CreatesOrganizationAndQueuesEnrichment()
    {
        var result = await CreateAsync("anna@acme-consulting.de");

        result.IsSuccess.Should().BeTrue();
        var domainOrganization = result.Value.DomainOrganization!;
        domainOrganization.Created.Should().BeTrue();
        domainOrganization.Name.Should().Be("Acme Consulting");
        domainOrganization.Enrichment.Should().Be(DomainEnrichment.Requested);

        await using var db = OpenDb();
        var contact = await db.Contacts.SingleAsync(c => c.Id == result.Value.Id, Ct);
        contact.OrganizationId.Should().Be(domainOrganization.Id);
        var organization = await db.Organizations.SingleAsync(o => o.Id == domainOrganization.Id, Ct);
        organization.Website.Should().Be("https://acme-consulting.de");
        organization.Type.Should().Be(OrganizationType.Other);
        var request = await db.EnrichmentRequests.SingleAsync(Ct);
        request.TargetType.Should().Be(EnrichmentTargetType.Organization);
        request.TargetId.Should().Be(organization.Id);
        request.Status.Should().Be(EnrichmentRequestStatus.Pending);
    }

    [Theory]
    [InlineData("https://www.acme.de/impressum", "anna@acme.de")]
    [InlineData("https://acme.de", "anna@mail.acme.de")]
    public async Task Handle_KnownDomain_AssignsExistingOrganizationWithoutEnrichment(string website, string email)
    {
        var existing = await AddOrganizationAsync("ACME GmbH", website);

        var result = await CreateAsync(email);

        result.Value.DomainOrganization.Should().Be(
            new DomainOrganization(existing.Id, "ACME GmbH", Created: false, DomainEnrichment.NotRequested));
        await using var db = OpenDb();
        (await db.Organizations.CountAsync(Ct)).Should().Be(1);
        (await db.EnrichmentRequests.AnyAsync(Ct)).Should().BeFalse();
        (await db.Contacts.SingleAsync(Ct)).OrganizationId.Should().Be(existing.Id);
    }

    [Fact]
    public async Task Handle_SubdomainAddress_CreatesOrganizationForTheRegistrableDomain()
    {
        var first = await CreateAsync("anna@de.acme.com");
        var second = await SendAsync<Command, Result>(new Command(
            "Ben", "Meyer", "ben@acme.com", OrganizationFromEmailDomain: true));

        first.Value.DomainOrganization!.Created.Should().BeTrue();
        second.Value.DomainOrganization.Should().Be(
            new DomainOrganization(first.Value.DomainOrganization.Id, "Acme", Created: false, DomainEnrichment.NotRequested));
        await using var db = OpenDb();
        (await db.Organizations.SingleAsync(Ct)).Website.Should().Be("https://acme.com");
    }

    [Fact]
    public async Task Handle_OnlyArchivedMatch_AssignsItAndReportsIt()
    {
        var archived = await AddOrganizationAsync("Acme alt", "https://acme.de", archived: true);

        var result = await CreateAsync("anna@acme.de");

        result.Value.DomainOrganization.Should().Be(
            new DomainOrganization(archived.Id, "Acme alt", Created: false, DomainEnrichment.NotRequested, IsArchived: true));
    }

    [Fact]
    public async Task Handle_ActiveAndArchivedMatch_PrefersActiveOrganization()
    {
        await AddOrganizationAsync("Acme alt", "https://acme.de", archived: true);
        var active = await AddOrganizationAsync("Acme", "https://acme.de");

        var result = await CreateAsync("anna@acme.de");

        result.Value.DomainOrganization!.Id.Should().Be(active.Id);
    }

    [Fact]
    public async Task Handle_FreeMailAddress_LeavesContactWithoutOrganization()
    {
        var result = await CreateAsync("anna@gmail.com");

        result.Value.DomainOrganization.Should().BeNull();
        await using var db = OpenDb();
        (await db.Contacts.SingleAsync(Ct)).OrganizationId.Should().BeNull();
        (await db.Organizations.AnyAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Handle_OrganizationChosenExplicitly_IgnoresEmailDomain()
    {
        var chosen = await AddOrganizationAsync("Vermittler AG", null);

        var result = await CreateAsync("anna@acme.de", organizationId: chosen.Id);

        result.Value.DomainOrganization.Should().BeNull();
        await using var db = OpenDb();
        (await db.Contacts.SingleAsync(Ct)).OrganizationId.Should().Be(chosen.Id);
        (await db.Organizations.CountAsync(Ct)).Should().Be(1);
    }

    [Fact]
    public async Task Handle_FlagNotSet_LeavesContactWithoutOrganization()
    {
        var result = await SendAsync<Command, Result>(new Command("Anna", "Schmidt", "anna@acme.de"));

        result.Value.DomainOrganization.Should().BeNull();
        await using var db = OpenDb();
        (await db.Organizations.AnyAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Handle_DailyLimitReached_CreatesOrganizationWithoutEnrichment()
    {
        (await CreateAsync("anna@acme.de")).Value.DomainOrganization!.Enrichment.Should().Be(DomainEnrichment.Requested);

        var result = await SendAsync<Command, Result>(new Command(
            "Ben", "Meyer", "ben@beispiel.de", OrganizationFromEmailDomain: true));

        result.Value.DomainOrganization!.Created.Should().BeTrue();
        result.Value.DomainOrganization.Enrichment.Should().Be(DomainEnrichment.DailyLimitReached);
        await using var db = OpenDb();
        (await db.Organizations.CountAsync(Ct)).Should().Be(2);
        (await db.EnrichmentRequests.CountAsync(Ct)).Should().Be(1);
    }

    [Fact]
    public async Task Handle_InvalidEmail_ReturnsValidationErrorAndCreatesNothing()
    {
        var result = await CreateAsync("anna@");

        result.Error.Should().BeOfType<ValidationError>();
        await using var db = OpenDb();
        (await db.Organizations.AnyAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Suggest_UnknownDomain_ProposesNewOrganization()
    {
        var result = await QueryAsync<SuggestOrganizationFromEmail.Query, SuggestOrganizationFromEmail.Result>(
            new SuggestOrganizationFromEmail.Query("anna@acme-consulting.de"));

        result.Value.Suggestion.Should().Be(new SuggestOrganizationFromEmail.Suggestion("acme-consulting.de", "Acme Consulting", null, false));
    }

    [Fact]
    public async Task Suggest_UnknownSubdomain_ProposesTheRegistrableDomain()
    {
        var result = await QueryAsync<SuggestOrganizationFromEmail.Query, SuggestOrganizationFromEmail.Result>(
            new SuggestOrganizationFromEmail.Query("anna@mail.acme.de"));

        result.Value.Suggestion.Should().Be(new SuggestOrganizationFromEmail.Suggestion("acme.de", "Acme", null, false));
    }

    [Fact]
    public async Task Suggest_KnownDomain_ProposesExistingOrganization()
    {
        var existing = await AddOrganizationAsync("ACME GmbH", "https://acme.de", archived: true);

        var result = await QueryAsync<SuggestOrganizationFromEmail.Query, SuggestOrganizationFromEmail.Result>(
            new SuggestOrganizationFromEmail.Query("anna@acme.de"));

        result.Value.Suggestion.Should().Be(new SuggestOrganizationFromEmail.Suggestion("acme.de", "ACME GmbH", existing.Id, true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("anna@web.de")]
    [InlineData("anna@")]
    public async Task Suggest_NoCompanyDomain_ReturnsNoSuggestion(string? email)
    {
        var result = await QueryAsync<SuggestOrganizationFromEmail.Query, SuggestOrganizationFromEmail.Result>(
            new SuggestOrganizationFromEmail.Query(email));

        result.Value.Suggestion.Should().BeNull();
    }
}

/// <summary>SOL-47 without the agent: the organization is created anyway.</summary>
public sealed class OrganizationFromEmailWithoutAgentTests(PostgresFixture postgres) : HandlerTest(postgres)
{
    [Fact]
    public async Task Handle_EnrichmentNotConfigured_CreatesOrganizationWithoutEnrichment()
    {
        var result = await SendAsync<Command, Result>(new Command(
            "Anna", "Schmidt", "anna@acme.de", OrganizationFromEmailDomain: true));

        result.Value.DomainOrganization!.Created.Should().BeTrue();
        result.Value.DomainOrganization.Enrichment.Should().Be(DomainEnrichment.NotConfigured);
        await using var db = OpenDb();
        (await db.Organizations.CountAsync(Ct)).Should().Be(1);
        (await db.EnrichmentRequests.AnyAsync(Ct)).Should().BeFalse();
    }
}
