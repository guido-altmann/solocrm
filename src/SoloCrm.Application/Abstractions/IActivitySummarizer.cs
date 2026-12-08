using SoloCrm.Domain.Activities;

namespace SoloCrm.Application.Abstractions;

/// <summary>
/// Summarizes the activities of a record with a language model (ADR-017). Implemented in Infrastructure by a model
/// deployment in Foundry; it neither reads nor changes CRM data.
/// </summary>
public interface IActivitySummarizer
{
    /// <summary>Name of the model deployment, stored with the summary.</summary>
    string Model { get; }

    /// <exception cref="SummarizerException">The model could not deliver a usable answer.</exception>
    Task<SummaryReply> SummarizeAsync(SummaryInput input, CancellationToken cancellationToken);
}

/// <summary>Whether a model for the summary is configured (ADR-017, point 1). Without it the card stays hidden.</summary>
public interface IActivitySummaryAvailability
{
    bool IsAvailable { get; }
}

/// <summary>
/// What the model gets (data minimization, ADR-017 point 4): kind and name of the record and its activities, newest
/// first, already shortened. No master data such as email addresses, phone numbers or addresses.
/// </summary>
/// <param name="RecordId">Only for correlating log entries.</param>
/// <param name="RecordKind">German label, e.g. „Kontakt“.</param>
/// <param name="Today">In the configured time zone, so the model can tell past from upcoming dates.</param>
public sealed record SummaryInput(Guid RecordId, string RecordKind, string RecordName, DateOnly Today, IReadOnlyList<SummaryItem> Items);

/// <param name="Date">The day of the activity in the configured time zone.</param>
/// <param name="Via">For an aggregated entry the related record, e.g. „Kontakt Max Mustermann“; otherwise <c>null</c>.</param>
public sealed record SummaryItem(
    DateOnly Date, ActivityType Type, ActivityDirection? Direction, string? Subject, string Body, string? Via);

/// <param name="Text">Markdown.</param>
public sealed record SummaryReply(string Text, long? InputTokens, long? OutputTokens);

/// <summary>
/// The model could not deliver a usable answer. <see cref="Exception.Message"/> is shown to the user and therefore
/// German; it never contains content of the activities or the answer.
/// </summary>
public sealed class SummarizerException(string message, Exception? innerException = null) : Exception(message, innerException);
