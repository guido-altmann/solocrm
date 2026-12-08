using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Timeline;
using SoloCrm.Domain.Activities;

namespace SoloCrm.Application.Features.ActivitySummaries;

/// <summary>
/// Writes the AI summary of a record anew (ADR-017). Without <see cref="Command.Force"/> the model is only asked if the
/// stored summary is stale. The model is called without an open database connection; the fingerprint is the one from
/// before the call, so a change during the call leaves the summary stale.
/// </summary>
public static class RefreshActivitySummary
{
    public static readonly Error NotConfigured =
        Error.Failure("ActivitySummary.NotConfigured", "Die KI-Zusammenfassung ist nicht eingerichtet.");

    public static Error Failed(string reason) =>
        Error.Failure("ActivitySummary.Failed", $"Die Zusammenfassung konnte nicht erstellt werden. {reason}");

    /// <param name="Force">Also ask the model if the summary is up to date (button „Aktualisieren“).</param>
    public sealed record Command(TimelineRecordType RecordType, Guid RecordId, bool Force = false);

    /// <param name="Summary"><c>null</c> if the record has no activities in the window.</param>
    public sealed record Result(GetActivitySummary.Summary? Summary);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RecordType).IsInEnum().WithMessage("Unbekannter Objekttyp.");
            RuleFor(c => c.RecordId).NotEmpty().WithMessage("Der Datensatz fehlt.");
        }
    }

    public sealed class Handler(
        ICrmDbContextFactory dbFactory,
        AppClock clock,
        IValidator<Command> validator,
        IActivitySummaryAvailability availability,
        IActivitySummarizer summarizer) : ICommandHandler<Command, Result>
    {
        public async Task<Result<Result>> Handle(Command command, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            if (!availability.IsAvailable)
            {
                return NotConfigured;
            }

            SummarySource? source;
            await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
            {
                source = await SummarySource.LoadAsync(db, command.RecordType, command.RecordId, clock, cancellationToken);
                if (source is null)
                {
                    return TimelineErrors.NotFound;
                }

                var stored = await StoredAsync(db, command, cancellationToken);
                if (source.Items.Count == 0)
                {
                    // Nothing left to summarize: an old summary would only repeat deleted or outdated content.
                    if (stored is not null)
                    {
                        db.ActivitySummaries.Remove(stored);
                        await db.SaveChangesAsync(cancellationToken);
                    }

                    return new Result(null);
                }

                if (!command.Force && stored?.SourceFingerprint == source.Fingerprint)
                {
                    return new Result(ToSummary(stored));
                }
            }

            SummaryReply reply;
            try
            {
                reply = await summarizer.SummarizeAsync(
                    new SummaryInput(command.RecordId, source.RecordKind, source.RecordName, source.Today, source.Items), cancellationToken);
            }
            catch (SummarizerException exception)
            {
                return Failed(exception.Message);
            }

            return new Result(ToSummary(await SaveAsync(command, source, reply, cancellationToken)));
        }

        private async Task<ActivitySummary> SaveAsync(Command command, SummarySource source, SummaryReply reply, CancellationToken cancellationToken)
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var summary = await StoredAsync(db, command, cancellationToken);
            if (summary is not null)
            {
                Replace(summary);
                await db.SaveChangesAsync(cancellationToken);
                return summary;
            }

            summary = ActivitySummary.Create(
                source.Record, reply.Text, source.Fingerprint, source.Items.Count, summarizer.Model, reply.InputTokens, reply.OutputTokens);
            db.ActivitySummaries.Add(summary);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return summary;
            }
            catch (DbUpdateException)
            {
                // A second tab was faster (one summary per record): the later answer wins (ADR-017, point 6).
                await using var retry = await dbFactory.CreateDbContextAsync(cancellationToken);
                var existing = await StoredAsync(retry, command, cancellationToken);
                if (existing is null)
                {
                    throw;
                }

                Replace(existing);
                await retry.SaveChangesAsync(cancellationToken);
                return existing;
            }

            void Replace(ActivitySummary target) => target.Replace(
                reply.Text, source.Fingerprint, source.Items.Count, summarizer.Model, reply.InputTokens, reply.OutputTokens);
        }

        private static Task<ActivitySummary?> StoredAsync(ICrmDbContext db, Command command, CancellationToken cancellationToken) =>
            SummarySource.SummaryOf(db.ActivitySummaries, command.RecordType, command.RecordId).SingleOrDefaultAsync(cancellationToken);

        private static GetActivitySummary.Summary ToSummary(ActivitySummary summary) =>
            new(summary.Text, summary.UpdatedAt, summary.ActivityCount);
    }
}
