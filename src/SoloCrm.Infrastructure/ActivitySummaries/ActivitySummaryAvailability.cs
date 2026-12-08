using SoloCrm.Application.Abstractions;

namespace SoloCrm.Infrastructure.ActivitySummaries;

internal sealed class ActivitySummaryAvailability(bool isAvailable) : IActivitySummaryAvailability
{
    public bool IsAvailable { get; } = isAvailable;
}
