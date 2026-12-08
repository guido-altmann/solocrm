using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.Activities;
using SoloCrm.Infrastructure.ActivitySummaries;

namespace SoloCrm.IntegrationTests.ActivitySummaries;

public sealed class FoundryActivitySummarizerTests
{
    private static readonly SummaryInput Input = new(
        Guid.CreateVersion7(),
        "Organisation",
        "Contoso GmbH",
        new DateOnly(2026, 12, 8),
        [
            new SummaryItem(new DateOnly(2026, 12, 1), ActivityType.Email, ActivityDirection.Inbound, "Angebot", "Bitte um Angebot bis Freitag.", "Kontakt Max Mustermann"),
            new SummaryItem(new DateOnly(2026, 11, 20), ActivityType.Note, null, null, "Erstgespräch: Migration nach Azure.", null),
        ]);

    private readonly FakeModel _model = new();
    private readonly ListLogger _logger = new();

    private FoundryActivitySummarizer CreateSummarizer() => new(_model, "gpt-5-mini", new FakeTimeProvider(), _logger);

    [Fact]
    public async Task SummarizeAsync_CompleteAnswer_ReturnsTheTrimmedTextAndTokens()
    {
        _model.Reply = new ModelReply("  **Stand:** Angebot angefragt.\n", 900, 120, true);

        var reply = await CreateSummarizer().SummarizeAsync(Input, TestContext.Current.CancellationToken);

        reply.Should().Be(new SummaryReply("**Stand:** Angebot angefragt.", 900, 120));
        _model.Calls.Should().ContainSingle().Which.Instructions.Should().Be(FoundryActivitySummarizer.Instructions);
    }

    [Fact]
    public async Task SummarizeAsync_Input_ContainsTheRecordAndEveryActivityAsData()
    {
        await CreateSummarizer().SummarizeAsync(Input, TestContext.Current.CancellationToken);

        var input = _model.Calls.Single().Input;
        input.Should().StartWith("Organisation: Contoso GmbH\nHeute: 2026-12-08\nAktivitäten (2, neueste zuerst):\n");
        input.Should().Contain(
            "<eintrag>\nDatum: 2026-12-01\nArt: E-Mail (eingegangen)\nÜber: Kontakt Max Mustermann\nBetreff: Angebot\nBitte um Angebot bis Freitag.\n</eintrag>");
        input.Should().Contain("<eintrag>\nDatum: 2026-11-20\nArt: Notiz\nErstgespräch: Migration nach Azure.\n</eintrag>");
    }

    [Fact]
    public async Task SummarizeAsync_Finished_LogsNoContent()
    {
        await CreateSummarizer().SummarizeAsync(Input, TestContext.Current.CancellationToken);

        var message = _logger.Messages.Should().ContainSingle().Subject;
        message.Should().Contain(Input.RecordId.ToString()).And.Contain("2 activities");
        message.Should().NotContain("Contoso").And.NotContain("Angebot").And.NotContain("Mustermann");
    }

    [Theory]
    [InlineData("Text", false)]
    [InlineData(" ", true)]
    [InlineData(null, true)]
    public async Task SummarizeAsync_IncompleteOrEmptyAnswer_Throws(string? text, bool isComplete)
    {
        _model.Reply = new ModelReply(text, 900, 4000, isComplete);

        var act = () => CreateSummarizer().SummarizeAsync(Input, TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<SummarizerException>()).Which.Message.Should().Contain("keine vollständige Antwort");
        _logger.Messages.Should().ContainSingle().Which.Should().NotContain("Contoso");
    }

    [Fact]
    public async Task SummarizeAsync_ModelFails_PassesTheReasonOn()
    {
        _model.Failure = new SummarizerException("Das Modell ist nicht erreichbar.");

        var act = () => CreateSummarizer().SummarizeAsync(Input, TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<SummarizerException>()).Which.Message.Should().Be("Das Modell ist nicht erreichbar.");
    }

    private sealed class FakeModel : IFoundryModel
    {
        public ModelReply Reply { get; set; } = new("Zusammenfassung", 900, 120, true);

        public Exception? Failure { get; set; }

        public List<(string Instructions, string Input)> Calls { get; } = [];

        public Task<ModelReply> AskAsync(string instructions, string input, CancellationToken cancellationToken)
        {
            Calls.Add((instructions, input));
            return Failure is null ? Task.FromResult(Reply) : Task.FromException<ModelReply>(Failure);
        }
    }

    private sealed class ListLogger : ILogger<FoundryActivitySummarizer>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
