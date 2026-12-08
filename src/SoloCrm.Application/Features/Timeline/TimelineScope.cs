using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.Common;
using static SoloCrm.Application.Features.Timeline.GetTimeline;

namespace SoloCrm.Application.Features.Timeline;

/// <summary>
/// The records whose entries make up the timeline of one record (SPEC 2.5). Shared by the timeline and the activity
/// summary (ADR-017, point 3), so both cover the same activities.
/// </summary>
internal sealed class TimelineScope
{
    private readonly TimelineRecordType _recordType;
    private readonly Guid _recordId;
    private readonly Dictionary<Guid, Via> _related;

    private TimelineScope(
        TimelineRecordType recordType,
        Guid recordId,
        List<Guid> contactIds,
        List<Guid> organizationIds,
        List<Guid> opportunityIds,
        List<Via> related,
        HashSet<Guid> withoutCreated)
    {
        _recordType = recordType;
        _recordId = recordId;
        _related = related.ToDictionary(v => v.Id);
        ContactIds = [.. contactIds.Select(id => (Guid?)id)];
        OrganizationIds = [.. organizationIds.Select(id => (Guid?)id)];
        OpportunityIds = [.. opportunityIds.Select(id => (Guid?)id)];
        WithoutCreated = withoutCreated;
    }

    // Nullable element types so that EF translates Contains on the nullable foreign keys to "= ANY (…)".
    public List<Guid?> ContactIds { get; }

    public List<Guid?> OrganizationIds { get; }

    public List<Guid?> OpportunityIds { get; }

    /// <summary>Records whose „Angelegt“ entry is hidden (contacts in the organization timeline).</summary>
    public HashSet<Guid> WithoutCreated { get; }

    /// <summary>
    /// <list type="bullet">
    /// <item>Opportunity: only the opportunity itself.</item>
    /// <item>Contact: the contact and the opportunities with it as primary contact.</item>
    /// <item>Organization: the organization, its contacts and the opportunities with it as client or agency.</item>
    /// </list>
    /// </summary>
    /// <returns><c>null</c> if the record does not exist.</returns>
    public static async Task<TimelineScope?> LoadAsync(
        ICrmDbContext db, TimelineRecordType recordType, Guid id, CancellationToken cancellationToken)
    {
        switch (recordType)
        {
            case TimelineRecordType.Contact:
                if (!await db.Contacts.AnyAsync(c => c.Id == id, cancellationToken))
                {
                    return null;
                }

                var ofContact = await db.Opportunities.AsNoTracking()
                    .Where(o => o.PrimaryContactId == id)
                    .Select(o => new Via(TimelineRecordType.Opportunity, o.Id, o.Title))
                    .ToListAsync(cancellationToken);
                return new TimelineScope(recordType, id, [id], [], [.. ofContact.Select(v => v.Id)], ofContact, []);

            case TimelineRecordType.Organization:
                if (!await db.Organizations.AnyAsync(o => o.Id == id, cancellationToken))
                {
                    return null;
                }

                var contacts = (await db.Contacts.AsNoTracking()
                        .Where(c => c.OrganizationId == id)
                        .Select(c => new { c.Id, c.FirstName, c.LastName })
                        .ToListAsync(cancellationToken))
                    .Select(c => new Via(TimelineRecordType.Contact, c.Id, Names.Person(c.FirstName, c.LastName)))
                    .ToList();
                var ofOrganization = await db.Opportunities.AsNoTracking()
                    .Where(o => o.ClientOrganizationId == id || o.AgencyOrganizationId == id)
                    .Select(o => new Via(TimelineRecordType.Opportunity, o.Id, o.Title))
                    .ToListAsync(cancellationToken);
                var contactIds = contacts.Select(c => c.Id).ToList();
                return new TimelineScope(
                    recordType,
                    id,
                    contactIds,
                    [id],
                    [.. ofOrganization.Select(v => v.Id)],
                    [.. contacts, .. ofOrganization],
                    [.. contactIds]);

            default:
                return await db.Opportunities.AnyAsync(o => o.Id == id, cancellationToken)
                    ? new TimelineScope(recordType, id, [], [], [id], [], [])
                    : null;
        }
    }

    /// <summary>The activities of the scope: those referring to one of its records.</summary>
    public IQueryable<Domain.Activities.Activity> Activities(ICrmDbContext db) =>
        db.Activities.AsNoTracking().Where(a =>
            ContactIds.Contains(a.ContactId)
            || OrganizationIds.Contains(a.OrganizationId)
            || OpportunityIds.Contains(a.OpportunityId));

    /// <summary><c>null</c> for a direct reference, otherwise the related record.</summary>
    public Via? ViaFor(LinkedRecords linkedTo)
    {
        var direct = _recordType switch
        {
            TimelineRecordType.Contact => linkedTo.ContactId,
            TimelineRecordType.Organization => linkedTo.OrganizationId,
            _ => linkedTo.OpportunityId,
        };

        if (direct == _recordId)
        {
            return null;
        }

        return new[] { linkedTo.ContactId, linkedTo.OpportunityId, linkedTo.OrganizationId }
            .Select(id => id is { } value ? _related.GetValueOrDefault(value) : null)
            .FirstOrDefault(v => v is not null);
    }

    public Via? ViaFor(Guid entityId) => entityId == _recordId ? null : _related.GetValueOrDefault(entityId);
}
