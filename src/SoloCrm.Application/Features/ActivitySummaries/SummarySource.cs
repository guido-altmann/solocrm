using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Timeline;
using SoloCrm.Domain.Activities;
using SoloCrm.Domain.Common;

namespace SoloCrm.Application.Features.ActivitySummaries;

/// <summary>
/// The activities a summary is made from (ADR-017, points 3 to 5): the scope of the timeline, the window for the
/// model and the fingerprint over all activities of the scope.
/// </summary>
/// <param name="Items">The activities for the model, newest first, shortened.</param>
internal sealed record SummarySource(
    LinkedRecords Record, string RecordKind, string RecordName, DateOnly Today, string Fingerprint, IReadOnlyList<SummaryItem> Items)
{
    public const int WindowMonths = 12;
    public const int MaxItems = 50;
    public const int MaxBodyLength = 2_000;
    public const int MaxInputLength = 40_000;

    /// <returns><c>null</c> if the record does not exist.</returns>
    public static async Task<SummarySource?> LoadAsync(
        ICrmDbContext db, TimelineRecordType recordType, Guid recordId, AppClock clock, CancellationToken cancellationToken)
    {
        var scope = await TimelineScope.LoadAsync(db, recordType, recordId, cancellationToken);
        var name = scope is null ? null : await NameAsync(db, recordType, recordId, cancellationToken);
        if (scope is null || name is null)
        {
            return null;
        }

        var versions = await scope.Activities(db)
            .Select(a => new { a.Id, a.UpdatedAt })
            .ToListAsync(cancellationToken);
        var fingerprint = FingerprintOf(versions.Select(v => (v.Id, v.UpdatedAt)));

        var since = clock.UtcNow.AddMonths(-WindowMonths);
        var rows = await scope.Activities(db)
            .Where(a => a.OccurredAt >= since)
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(MaxItems)
            .Select(a => new { a.OccurredAt, a.Type, a.Direction, a.Subject, a.Body, a.ContactId, a.OrganizationId, a.OpportunityId })
            .ToListAsync(cancellationToken);

        var items = new List<SummaryItem>();
        var length = 0;
        foreach (var row in rows)
        {
            var body = row.Body.Length > MaxBodyLength ? row.Body[..MaxBodyLength] + " …" : row.Body;
            length += body.Length + (row.Subject?.Length ?? 0);
            if (length > MaxInputLength && items.Count > 0)
            {
                break;
            }

            var via = scope.ViaFor(new LinkedRecords(row.ContactId, row.OrganizationId, row.OpportunityId));
            items.Add(new SummaryItem(
                DateOnly.FromDateTime(clock.ToLocal(row.OccurredAt).DateTime),
                row.Type,
                row.Direction,
                row.Subject,
                body,
                via is null ? null : $"{KindOf(via.Type)} {via.Name}"));
        }

        return new SummarySource(RecordOf(recordType, recordId), KindOf(recordType), name, clock.Today, fingerprint, items);
    }

    /// <summary>SHA-256 (hex) over id and last change of the activities, independent of their order.</summary>
    public static string FingerprintOf(IEnumerable<(Guid Id, DateTimeOffset UpdatedAt)> activities)
    {
        var text = new StringBuilder();
        foreach (var (id, updatedAt) in activities.OrderBy(a => a.Id))
        {
            text.Append(id.ToString("N")).Append(':').Append(updatedAt.UtcTicks.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    public static LinkedRecords RecordOf(TimelineRecordType recordType, Guid recordId) => recordType switch
    {
        TimelineRecordType.Contact => new LinkedRecords(ContactId: recordId),
        TimelineRecordType.Organization => new LinkedRecords(OrganizationId: recordId),
        _ => new LinkedRecords(OpportunityId: recordId),
    };

    /// <summary>The stored summary of the record, if any.</summary>
    public static IQueryable<ActivitySummary> SummaryOf(IQueryable<ActivitySummary> summaries, TimelineRecordType recordType, Guid recordId) =>
        recordType switch
        {
            TimelineRecordType.Contact => summaries.Where(s => s.ContactId == recordId),
            TimelineRecordType.Organization => summaries.Where(s => s.OrganizationId == recordId),
            _ => summaries.Where(s => s.OpportunityId == recordId),
        };

    private static string KindOf(TimelineRecordType type) => type switch
    {
        TimelineRecordType.Contact => "Kontakt",
        TimelineRecordType.Organization => "Organisation",
        _ => "Anfrage",
    };

    private static async Task<string?> NameAsync(ICrmDbContext db, TimelineRecordType recordType, Guid id, CancellationToken cancellationToken)
    {
        switch (recordType)
        {
            case TimelineRecordType.Contact:
                var contact = await db.Contacts.AsNoTracking()
                    .Where(c => c.Id == id)
                    .Select(c => new { c.FirstName, c.LastName })
                    .SingleOrDefaultAsync(cancellationToken);
                return contact is null ? null : Names.Person(contact.FirstName, contact.LastName);

            case TimelineRecordType.Organization:
                return await db.Organizations.AsNoTracking().Where(o => o.Id == id).Select(o => o.Name).SingleOrDefaultAsync(cancellationToken);

            default:
                return await db.Opportunities.AsNoTracking().Where(o => o.Id == id).Select(o => o.Title).SingleOrDefaultAsync(cancellationToken);
        }
    }
}
