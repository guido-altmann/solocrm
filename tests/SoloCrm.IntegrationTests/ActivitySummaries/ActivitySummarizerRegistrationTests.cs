using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SoloCrm.Application.Abstractions;
using SoloCrm.Infrastructure.ActivitySummaries;
using SoloCrm.Infrastructure.Enrichment;

namespace SoloCrm.IntegrationTests.ActivitySummaries;

/// <summary>
/// Registration of the summary model (ADR-017, point 1). Needs no database: the connection string is never used and
/// creating the client makes no network call.
/// </summary>
public sealed class ActivitySummarizerRegistrationTests
{
    private static readonly Dictionary<string, string?> Complete = new()
    {
        ["Ai:ProjectEndpoint"] = "https://foundry.example.test/api/projects/crm",
        ["Ai:SummaryModel"] = " gpt-5-mini ",
    };

    private static ServiceProvider Build(Dictionary<string, string?> settings) =>
        CrmServices.Create("Host=localhost;Database=unused", new FakeTimeProvider(), settings);

    [Fact]
    public void Services_NothingConfigured_IsUnavailable()
    {
        using var services = Build([]);

        services.GetRequiredService<IActivitySummaryAvailability>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IActivitySummarizer>().Should().BeOfType<NotConfiguredActivitySummarizer>();
    }

    [Fact]
    public void Services_Configured_UsesTheFoundryModel()
    {
        using var services = Build(Complete);

        services.GetRequiredService<IActivitySummaryAvailability>().IsAvailable.Should().BeTrue();
        services.GetRequiredService<IActivitySummarizer>().Should().BeOfType<FoundryActivitySummarizer>()
            .Which.Model.Should().Be("gpt-5-mini");
    }

    [Fact]
    public void Services_OnlySummaryModel_LeavesTheEnrichmentUnavailable()
    {
        using var services = Build(Complete);

        services.GetRequiredService<IEnrichmentAvailability>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IEnrichmentProvider>().Should().BeOfType<NotConfiguredEnrichmentProvider>();
    }

    [Theory]
    [InlineData("Ai:ProjectEndpoint", " ")]
    [InlineData("Ai:ProjectEndpoint", "http://foundry.example.test/api/projects/crm")]
    [InlineData("Ai:SummaryModel", " ")]
    public void Services_ValueMissingOrInvalid_IsUnavailable(string key, string value)
    {
        var settings = new Dictionary<string, string?>(Complete) { [key] = value };

        using var services = Build(settings);

        services.GetRequiredService<IActivitySummaryAvailability>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IActivitySummarizer>().Should().BeOfType<NotConfiguredActivitySummarizer>();
    }
}
