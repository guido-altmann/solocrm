using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;

namespace SoloCrm.Application.Features.Enrichment;

/// <summary>The daily cost cap (ADR-016, point 9), shared by manual and automatic requests.</summary>
public static class EnrichmentQuota
{
    /// <summary>Whether today's requests (in the configured time zone, failed ones included) reach the cap.</summary>
    public static async Task<bool> IsDailyLimitReachedAsync(
        ICrmDbContext db,
        EnrichmentOptions options,
        AppClock clock,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);

        var since = clock.StartOfDayUtc(clock.Today);
        return await db.EnrichmentRequests.CountAsync(r => r.CreatedAt >= since, cancellationToken) >= options.MaxRequestsPerDay;
    }
}
