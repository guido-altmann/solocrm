using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Activities;
using SoloCrm.Application.Features.ActivitySummaries;
using SoloCrm.Application.Features.Contacts;
using SoloCrm.Application.Features.Opportunities;
using SoloCrm.Application.Features.Organizations;
using SoloCrm.Application.Features.Timeline;
using SoloCrm.Domain.Activities;

namespace SoloCrm.IntegrationTests.Features.ActivitySummaries;

public sealed class ActivitySummaryHandlerTests(PostgresFixture postgres) : HandlerTest(postgres)
{
    private readonly FakeSummarizer _summarizer = new();

    protected override IReadOnlyDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>
    {
        ["Ai:ProjectEndpoint"] = "https://foundry.example.test/api/projects/crm",
        ["Ai:SummaryModel"] = "gpt-5-mini",
    };

    protected override void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<IActivitySummarizer>(_summarizer);

    [Fact]
    public async Task Refresh_ContactWithActivities_StoresTheSummaryOfTheModel()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Sucht Unterstützung bei der Migration.", "Erstgespräch", ContactId: contact));
        Tick();
        await LogAsync(new LogActivity.Command(ActivityType.Call, "Budget ist freigegeben.", ContactId: contact));

        var result = await RefreshAsync(TimelineRecordType.Contact, contact);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Message : null);
        result.Value.Summary!.Text.Should().Be("Zusammenfassung 1");
        result.Value.Summary.ActivityCount.Should().Be(2);
        result.Value.Summary.GeneratedAt.Should().Be(Start.AddMinutes(1));

        var input = _summarizer.Inputs.Should().ContainSingle().Subject;
        input.RecordKind.Should().Be("Kontakt");
        input.RecordName.Should().Be("Max Mustermann");
        input.Today.Should().Be(new DateOnly(2026, 9, 29));
        input.Items.Select(i => i.Body).Should().Equal("Budget ist freigegeben.", "Sucht Unterstützung bei der Migration.");
        input.Items[1].Should().BeEquivalentTo(new SummaryItem(
            new DateOnly(2026, 9, 29), ActivityType.Note, null, "Erstgespräch", "Sucht Unterstützung bei der Migration.", null));

        await using var db = OpenDb();
        var stored = await db.ActivitySummaries.SingleAsync(s => s.ContactId == contact, Ct);
        stored.Model.Should().Be("gpt-5-mini");
        stored.InputTokens.Should().Be(1000);
        stored.OutputTokens.Should().Be(150);
    }

    [Fact]
    public async Task Get_AfterRefresh_IsUpToDate()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);

        var state = await GetAsync(TimelineRecordType.Contact, contact);

        state.Summary!.Text.Should().Be("Zusammenfassung 1");
        state.IsStale.Should().BeFalse();
        state.HasActivities.Should().BeTrue();
    }

    [Fact]
    public async Task Get_NewActivity_MakesTheSummaryStale()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);

        await LogAsync(new LogActivity.Command(ActivityType.Note, "Noch eine", ContactId: contact));

        (await GetAsync(TimelineRecordType.Contact, contact)).IsStale.Should().BeTrue();
    }

    [Fact]
    public async Task Get_EditedActivity_MakesTheSummaryStale()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        var activity = await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);
        Tick();

        (await SendAsync<UpdateActivity.Command, UpdateActivity.Result>(
            new UpdateActivity.Command(activity, ActivityType.Note, Start, null, "Geändert"))).IsSuccess.Should().BeTrue();

        (await GetAsync(TimelineRecordType.Contact, contact)).IsStale.Should().BeTrue();
    }

    [Fact]
    public async Task Get_DeletedActivity_MakesTheSummaryStale()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Bleibt", ContactId: contact));
        var activity = await LogAsync(new LogActivity.Command(ActivityType.Note, "Wird gelöscht", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);

        (await SendAsync<DeleteActivity.Command, DeleteActivity.Result>(new DeleteActivity.Command(activity))).IsSuccess.Should().BeTrue();

        (await GetAsync(TimelineRecordType.Contact, contact)).IsStale.Should().BeTrue();
    }

    [Fact]
    public async Task Get_NeverSummarizedWithActivities_IsStale()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));

        var state = await GetAsync(TimelineRecordType.Contact, contact);

        state.Summary.Should().BeNull();
        state.IsStale.Should().BeTrue();
    }

    [Fact]
    public async Task Get_NoActivities_IsNotStaleAndCallsNoModel()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");

        var state = await GetAsync(TimelineRecordType.Contact, contact);

        state.Should().Be(new GetActivitySummary.Result(null, false, false));
        _summarizer.Inputs.Should().BeEmpty();
    }

    [Fact]
    public async Task Refresh_UpToDate_DoesNotCallTheModelAgain()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);

        var result = await RefreshAsync(TimelineRecordType.Contact, contact);

        result.Value.Summary!.Text.Should().Be("Zusammenfassung 1");
        _summarizer.Inputs.Should().ContainSingle();
    }

    [Fact]
    public async Task Refresh_Forced_CallsTheModelAndReplacesTheSummary()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);

        var result = await RefreshAsync(TimelineRecordType.Contact, contact, force: true);

        result.Value.Summary!.Text.Should().Be("Zusammenfassung 2");
        await using var db = OpenDb();
        (await db.ActivitySummaries.CountAsync(Ct)).Should().Be(1);
    }

    [Fact]
    public async Task Refresh_Organization_IncludesActivitiesOfItsContactsAndOpportunities()
    {
        var organization = await CreateOrganizationAsync("Contoso");
        var contact = await CreateContactAsync("Max", "Mustermann", organization);
        var opportunity = await CreateOpportunityAsync(new CreateOpportunity.Command("Migration", ClientOrganizationId: organization));
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Direkt", OrganizationId: organization));
        Tick();
        await LogAsync(new LogActivity.Command(ActivityType.Call, "Beim Kontakt", ContactId: contact));
        Tick();
        await LogAsync(new LogActivity.Command(ActivityType.Meeting, "Bei der Anfrage", OpportunityId: opportunity));
        var unrelated = await CreateContactAsync("Erika", "Musterfrau");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Fremd", ContactId: unrelated));

        await RefreshAsync(TimelineRecordType.Organization, organization);

        var input = _summarizer.Inputs.Should().ContainSingle().Subject;
        input.RecordKind.Should().Be("Organisation");
        input.Items.Select(i => (i.Body, i.Via)).Should().Equal(
            ("Bei der Anfrage", "Anfrage Migration"),
            ("Beim Kontakt", "Kontakt Max Mustermann"),
            ("Direkt", null));
    }

    [Fact]
    public async Task Refresh_OldAndLongActivities_SendsOnlyTheWindowShortened()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Zu alt", OccurredAt: Start.AddMonths(-13), ContactId: contact));
        await LogAsync(new LogActivity.Command(ActivityType.Email, new string('x', 3_000), ContactId: contact));

        await RefreshAsync(TimelineRecordType.Contact, contact);

        var item = _summarizer.Inputs.Should().ContainSingle().Subject.Items.Should().ContainSingle().Subject;
        item.Body.Should().HaveLength(2_000 + 2).And.EndWith(" …");
    }

    [Fact]
    public async Task Refresh_OnlyActivitiesOutsideTheWindow_DeletesTheSummaryWithoutCallingTheModel()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);
        Time.Advance(TimeSpan.FromDays(400));

        var get = await GetAsync(TimelineRecordType.Contact, contact);
        var result = await RefreshAsync(TimelineRecordType.Contact, contact, force: true);

        // Stale, so the automatic refresh on opening removes it.
        get.Should().Match<GetActivitySummary.Result>(r => r.IsStale && !r.HasActivities && r.Summary != null);
        result.Value.Summary.Should().BeNull();
        _summarizer.Inputs.Should().ContainSingle();
        await using var db = OpenDb();
        (await db.ActivitySummaries.AnyAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_SurrogatePairAtTheCut_IsNotSplit()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, new string('x', 1_999) + "😀" + new string('y', 100), ContactId: contact));

        await RefreshAsync(TimelineRecordType.Contact, contact);

        var body = _summarizer.Inputs.Single().Items.Single().Body;
        body.Should().Be(new string('x', 1_999) + " …");
    }

    [Fact]
    public async Task Refresh_ActivityDeletedDuringTheCall_DropsTheAnswer()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Bleibt", ContactId: contact));
        var deleted = await LogAsync(new LogActivity.Command(ActivityType.Note, "Wird gelöscht", ContactId: contact));
        _summarizer.DuringCall = () => SendAsync<DeleteActivity.Command, DeleteActivity.Result>(new DeleteActivity.Command(deleted));

        var result = await RefreshAsync(TimelineRecordType.Contact, contact);

        result.IsSuccess.Should().BeTrue();
        result.Value.Summary.Should().BeNull();
        await using var db = OpenDb();
        (await db.ActivitySummaries.AnyAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_ContactErasedDuringTheCall_StoresNoSummaryWithItsContent()
    {
        var organization = await CreateOrganizationAsync("Contoso");
        var contact = await CreateContactAsync("Max", "Mustermann", organization);
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Direkt", OrganizationId: organization));
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Vertraulich", ContactId: contact));
        _summarizer.DuringCall = () => SendAsync<DeleteContactPermanently.Command, DeleteContactPermanently.Result>(
            new DeleteContactPermanently.Command(contact, "Max Mustermann"));

        var result = await RefreshAsync(TimelineRecordType.Organization, organization);

        result.IsSuccess.Should().BeTrue();
        result.Value.Summary.Should().BeNull();
        await using var db = OpenDb();
        (await db.ActivitySummaries.AnyAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_RecordDeletedDuringTheCall_ReturnsWithoutError()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        _summarizer.DuringCall = () => SendAsync<DeleteContactPermanently.Command, DeleteContactPermanently.Result>(
            new DeleteContactPermanently.Command(contact, "Max Mustermann"));

        var result = await RefreshAsync(TimelineRecordType.Contact, contact);

        result.IsSuccess.Should().BeTrue();
        result.Value.Summary.Should().BeNull();
    }

    [Fact]
    public async Task Refresh_SummaryDeletedDuringTheCall_StoresTheNewOne()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);
        _summarizer.DuringCall = async () =>
        {
            await using var other = OpenDb();
            await other.ActivitySummaries.ExecuteDeleteAsync(Ct);
        };

        var result = await RefreshAsync(TimelineRecordType.Contact, contact, force: true);

        result.Value.Summary!.Text.Should().Be("Zusammenfassung 2");
        await using var db = OpenDb();
        (await db.ActivitySummaries.SingleAsync(Ct)).Text.Should().Be("Zusammenfassung 2");
    }

    [Fact]
    public async Task Refresh_ActivityAddedDuringTheCall_StoresTheAnswerAsStale()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        _summarizer.DuringCall = () => SendAsync<LogActivity.Command, LogActivity.Result>(
            new LogActivity.Command(ActivityType.Note, "Neu", ContactId: contact));

        var result = await RefreshAsync(TimelineRecordType.Contact, contact);

        result.Value.Summary!.Text.Should().Be("Zusammenfassung 1");
        (await GetAsync(TimelineRecordType.Contact, contact)).IsStale.Should().BeTrue();
    }

    [Fact]
    public async Task Refresh_ModelFails_ReturnsTheReasonAndKeepsNoSummary()
    {
        var contact = await CreateContactAsync("Max", "Mustermann");
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Notiz", ContactId: contact));
        _summarizer.Failure = new SummarizerException("Das Modell ist gerade nicht verfügbar oder überlastet.");

        var result = await RefreshAsync(TimelineRecordType.Contact, contact);

        result.Error.Code.Should().Be("ActivitySummary.Failed");
        result.Error.Message.Should().EndWith("Das Modell ist gerade nicht verfügbar oder überlastet.");
        await using var db = OpenDb();
        (await db.ActivitySummaries.AnyAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_EmptyId_ReturnsValidationError()
    {
        (await RefreshAsync(TimelineRecordType.Contact, Guid.Empty)).Error.Should().BeOfType<ValidationError>();
    }

    [Fact]
    public async Task Get_EmptyId_ReturnsValidationError()
    {
        var result = await QueryAsync<GetActivitySummary.Query, GetActivitySummary.Result>(
            new GetActivitySummary.Query(TimelineRecordType.Contact, Guid.Empty));

        result.Error.Should().BeOfType<ValidationError>();
    }

    [Fact]
    public async Task Refresh_UnknownRecord_ReturnsNotFound()
    {
        (await RefreshAsync(TimelineRecordType.Opportunity, Guid.CreateVersion7())).Error.Should().Be(TimelineErrors.NotFound);
    }

    [Fact]
    public async Task DeleteContactPermanently_DeletesAllSummaries()
    {
        var organization = await CreateOrganizationAsync("Contoso");
        var contact = await CreateContactAsync("Max", "Mustermann", organization);
        await LogAsync(new LogActivity.Command(ActivityType.Note, "Vertraulich", ContactId: contact));
        await RefreshAsync(TimelineRecordType.Contact, contact);
        await RefreshAsync(TimelineRecordType.Organization, organization);

        var erased = await SendAsync<DeleteContactPermanently.Command, DeleteContactPermanently.Result>(
            new DeleteContactPermanently.Command(contact, "Max Mustermann"));

        erased.IsSuccess.Should().BeTrue(erased.IsFailure ? erased.Error.Message : null);
        await using var db = OpenDb();
        (await db.ActivitySummaries.AnyAsync(Ct)).Should().BeFalse();
    }

    private void Tick() => Time.Advance(TimeSpan.FromMinutes(1));

    private Task<Result<RefreshActivitySummary.Result>> RefreshAsync(TimelineRecordType type, Guid id, bool force = false) =>
        SendAsync<RefreshActivitySummary.Command, RefreshActivitySummary.Result>(new RefreshActivitySummary.Command(type, id, force));

    private async Task<GetActivitySummary.Result> GetAsync(TimelineRecordType type, Guid id)
    {
        var result = await QueryAsync<GetActivitySummary.Query, GetActivitySummary.Result>(new GetActivitySummary.Query(type, id));
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Message : null);
        return result.Value;
    }

    private async Task<Guid> LogAsync(LogActivity.Command command)
    {
        var result = await SendAsync<LogActivity.Command, LogActivity.Result>(command);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Message : null);
        return result.Value.Id;
    }

    private async Task<Guid> CreateContactAsync(string firstName, string lastName, Guid? organization = null) =>
        (await SendAsync<CreateContact.Command, CreateContact.Result>(
            new CreateContact.Command(firstName, lastName, OrganizationId: organization))).Value.Id;

    private async Task<Guid> CreateOrganizationAsync(string name) =>
        (await SendAsync<CreateOrganization.Command, CreateOrganization.Result>(new CreateOrganization.Command(name))).Value.Id;

    private async Task<Guid> CreateOpportunityAsync(CreateOpportunity.Command command)
    {
        var result = await SendAsync<CreateOpportunity.Command, CreateOpportunity.Result>(command);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Message : null);
        return result.Value.Id;
    }

    private sealed class FakeSummarizer : IActivitySummarizer
    {
        public List<SummaryInput> Inputs { get; } = [];

        public SummarizerException? Failure { get; set; }

        /// <summary>Runs while the model "thinks", to change data between loading and saving.</summary>
        public Func<Task>? DuringCall { get; set; }

        public string Model => "gpt-5-mini";

        public async Task<SummaryReply> SummarizeAsync(SummaryInput input, CancellationToken cancellationToken)
        {
            Inputs.Add(input);
            if (DuringCall is not null)
            {
                await DuringCall();
            }

            return Failure is null ? new SummaryReply($"Zusammenfassung {Inputs.Count}", 1000, 150) : throw Failure;
        }
    }
}

public sealed class ActivitySummaryNotConfiguredTests(PostgresFixture postgres) : HandlerTest(postgres)
{
    [Fact]
    public async Task Refresh_WithoutSummaryModel_ReturnsNotConfigured()
    {
        var result = await SendAsync<RefreshActivitySummary.Command, RefreshActivitySummary.Result>(
            new RefreshActivitySummary.Command(TimelineRecordType.Contact, Guid.CreateVersion7()));

        result.Error.Should().Be(RefreshActivitySummary.NotConfigured);
        Get<IActivitySummaryAvailability>().IsAvailable.Should().BeFalse();
    }
}
