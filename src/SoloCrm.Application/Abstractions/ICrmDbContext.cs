using Microsoft.EntityFrameworkCore;
using SoloCrm.Domain.Activities;
using SoloCrm.Domain.ApiKeys;
using SoloCrm.Domain.CalendarFeeds;
using SoloCrm.Domain.Auditing;
using SoloCrm.Domain.Contacts;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Domain.Enrichment;
using SoloCrm.Domain.Mail;
using SoloCrm.Domain.Nextcloud;
using SoloCrm.Domain.Opportunities;
using SoloCrm.Domain.Organizations;
using SoloCrm.Domain.Tags;
using SoloCrm.Domain.Tasks;
using SoloCrm.Domain.Webhooks;

namespace SoloCrm.Application.Abstractions;

/// <summary>
/// Unit of work used by handlers. Entity sets are added per feature.
/// </summary>
public interface ICrmDbContext : IAsyncDisposable, IDisposable
{
    DbSet<Contact> Contacts { get; }

    DbSet<Organization> Organizations { get; }

    DbSet<Opportunity> Opportunities { get; }

    DbSet<Stage> Stages { get; }

    DbSet<Activity> Activities { get; }

    /// <summary>AI summaries of the activities (ADR-017); derived data, not audited.</summary>
    DbSet<ActivitySummary> ActivitySummaries { get; }

    DbSet<TaskItem> Tasks { get; }

    DbSet<Tag> Tags { get; }

    /// <summary>Definitions of the custom properties (SPEC 2.7).</summary>
    DbSet<PropertyDefinition> PropertyDefinitions { get; }

    DbSet<ContactTag> ContactTags { get; }

    DbSet<OrganizationTag> OrganizationTags { get; }

    DbSet<OpportunityTag> OpportunityTags { get; }

    /// <summary>Read by the timeline; entries are written exclusively by the audit interceptor.</summary>
    DbSet<AuditEntry> AuditEntries { get; }

    DbSet<WebhookSubscription> WebhookSubscriptions { get; }

    /// <summary>Read by the delivery log; entries are written by the outbox processor and the ping.</summary>
    DbSet<WebhookDelivery> WebhookDeliveries { get; }

    DbSet<ApiKey> ApiKeys { get; }

    DbSet<CalendarFeed> CalendarFeeds { get; }

    DbSet<EnrichmentRequest> EnrichmentRequests { get; }

    DbSet<EnrichmentSuggestion> EnrichmentSuggestions { get; }

    DbSet<MailMessage> MailMessages { get; }

    DbSet<MailSyncState> MailSyncStates { get; }

    DbSet<MailConnection> MailConnections { get; }

    DbSet<NextcloudConnection> NextcloudConnections { get; }

    DbSet<NextcloudSyncItem> NextcloudSyncItems { get; }

    /// <summary>
    /// Ids of the audited records of <paramref name="entityType"/> (e.g. <c>Activity</c>) whose foreign key
    /// <paramref name="foreignKey"/> points or pointed to <paramref name="principalId"/>, including records deleted
    /// since (GDPR export and erasure, US-19/US-20).
    /// </summary>
    IQueryable<Guid> AuditedRecordIds(string entityType, string foreignKey, Guid principalId);

    /// <summary>
    /// Ids of the records of <paramref name="entityType"/> (archived included) whose custom properties meet
    /// <paramref name="condition"/> (SPEC 2.7); composable into further queries, e.g. <c>ids.Contains(c.Id)</c>.
    /// </summary>
    IQueryable<Guid> RecordIdsWithCustomProperty(PropertyEntityType entityType, CustomPropertyCondition condition);

    /// <summary>
    /// The distinct keys stored in the custom properties of <paramref name="entityType"/>'s records (archived included),
    /// defined or not (SPEC 2.7).
    /// </summary>
    IQueryable<string> StoredCustomPropertyKeys(PropertyEntityType entityType);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Creates a short-lived <see cref="ICrmDbContext"/> per handler call. Blazor Server
/// scopes live as long as the circuit, so handlers must not hold a scoped context.
/// </summary>
public interface ICrmDbContextFactory
{
    Task<ICrmDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default);
}
