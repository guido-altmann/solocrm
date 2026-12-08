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

            return new Result(await SaveAsync(command, source, reply, cancellationToken));
        }

        /// <summary>
        /// Stores the answer, unless an activity sent to the model was changed or deleted meanwhile (e.g. its contact was
        /// erased, US-20): then the answer is dropped and the stored state returned. A failed save (a second tab inserted
        /// first, the record or the summary was deleted) is checked and tried once more; the later answer wins
        /// (ADR-017, point 6).
        /// </summary>
        private async Task<GetActivitySummary.Summary?> SaveAsync(
            Command command, SummarySource source, SummaryReply reply, CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
                var summary = await StoredAsync(db, command, cancellationToken);
                if (!await source.IsStillCurrentAsync(db, cancellationToken))
                {
                    return summary is null ? null : ToSummary(summary);
                }

                if (summary is null)
                {
                    summary = ActivitySummary.Create(
                        source.Record, reply.Text, source.Fingerprint, source.Items.Count, summarizer.Model, reply.InputTokens, reply.OutputTokens);
                    db.ActivitySummaries.Add(summary);
                }
                else
                {
                    summary.Replace(reply.Text, source.Fingerprint, source.Items.Count, summarizer.Model, reply.InputTokens, reply.OutputTokens);
                }

                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    return ToSummary(summary);
                }
                catch (DbUpdateException) when (attempt == 1)
                {
                    // Checked again with a fresh context in the next round.
                }
            }
        }

        private static Task<ActivitySummary?> StoredAsync(ICrmDbContext db, Command command, CancellationToken cancellationToken) =>
            SummarySource.SummaryOf(db.ActivitySummaries, command.RecordType, command.RecordId).SingleOrDefaultAsync(cancellationToken);

        private static GetActivitySummary.Summary ToSummary(ActivitySummary summary) =>
            new(summary.Text, summary.UpdatedAt, summary.ActivityCount);
    }
}
