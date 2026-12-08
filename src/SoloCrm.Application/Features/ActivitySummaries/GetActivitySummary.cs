using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Timeline;

namespace SoloCrm.Application.Features.ActivitySummaries;

/// <summary>
/// The stored AI summary of a record and whether it is stale (ADR-017). Calls no model: the detail view asks
/// <see cref="RefreshActivitySummary"/> for a new summary when <see cref="Result.IsStale"/> is set.
/// </summary>
public static class GetActivitySummary
{
    public sealed record Query(TimelineRecordType RecordType, Guid RecordId);

    /// <param name="GeneratedAt">When the summary was written.</param>
    /// <param name="ActivityCount">Number of activities it was made from.</param>
    public sealed record Summary(string Text, DateTimeOffset GeneratedAt, int ActivityCount);

    /// <param name="Summary"><c>null</c> if none was written yet.</param>
    /// <param name="IsStale">Activities were added, changed or deleted since the summary was written, or none are left in
    /// the window.</param>
    /// <param name="HasActivities">There are activities in the window of the summary (ADR-017, point 4).</param>
    public sealed record Result(Summary? Summary, bool IsStale, bool HasActivities);

    public sealed class Validator : AbstractValidator<Query>
    {
        public Validator()
        {
            RuleFor(q => q.RecordType).IsInEnum().WithMessage("Unbekannter Objekttyp.");
            RuleFor(q => q.RecordId).NotEmpty().WithMessage("Der Datensatz fehlt.");
        }
    }

    public sealed class Handler(ICrmDbContextFactory dbFactory, AppClock clock, IValidator<Query> validator) : IQueryHandler<Query, Result>
    {
        public async Task<Result<Result>> Handle(Query query, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(query, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var state = await SummarySource.LoadStateAsync(db, query.RecordType, query.RecordId, clock, cancellationToken);
            if (state is null)
            {
                return TimelineErrors.NotFound;
            }

            var stored = await SummarySource.SummaryOf(db.ActivitySummaries.AsNoTracking(), query.RecordType, query.RecordId)
                .Select(s => new { s.Text, s.UpdatedAt, s.ActivityCount, s.SourceFingerprint })
                .SingleOrDefaultAsync(cancellationToken);

            // Without anything left in the window the stored summary is stale too: the refresh deletes it.
            var hasActivities = state.HasActivitiesInWindow;
            var isStale = stored is null ? hasActivities : !hasActivities || stored.SourceFingerprint != state.Fingerprint;
            var summary = stored is null ? null : new Summary(stored.Text, stored.UpdatedAt, stored.ActivityCount);
            return new Result(summary, isStale, hasActivities);
        }
    }
}
