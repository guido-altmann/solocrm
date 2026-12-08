using SoloCrm.Application.Abstractions;

namespace SoloCrm.Infrastructure.ActivitySummaries;

/// <summary>Stands in while <c>Ai:SummaryModel</c> is not set up; the handler checks the availability first.</summary>
internal sealed class NotConfiguredActivitySummarizer : IActivitySummarizer
{
    public string Model => "";

    public Task<SummaryReply> SummarizeAsync(SummaryInput input, CancellationToken cancellationToken) =>
        throw new SummarizerException("Die KI-Zusammenfassung ist nicht eingerichtet.");
}
