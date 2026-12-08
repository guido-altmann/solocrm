using System.ClientModel;
using Azure;
using Azure.AI.Extensions.OpenAI;
using Azure.Identity;
using OpenAI.Responses;
using SoloCrm.Application.Abstractions;

namespace SoloCrm.Infrastructure.ActivitySummaries;

/// <summary>Seam for tests: one standalone call to a model deployment without tools.</summary>
internal interface IFoundryModel
{
    /// <exception cref="SummarizerException">The call failed.</exception>
    Task<ModelReply> AskAsync(string instructions, string input, CancellationToken cancellationToken);
}

/// <param name="Text">The text of the answer, <c>null</c> if there is none.</param>
/// <param name="IsComplete">The model finished (not cut off, e.g. by the token limit).</param>
internal sealed record ModelReply(string? Text, long? InputTokens, long? OutputTokens, bool IsComplete);

/// <summary>
/// Calls a model deployment of the Foundry project through the model-scoped Responses client (ADR-017, point 1). No
/// tools, and the call is not stored by the service (<c>store: false</c>, point 2).
/// </summary>
internal sealed class FoundryModel(ProjectResponsesClient client) : IFoundryModel
{
    /// <summary>Includes the reasoning tokens of reasoning models; the summary itself is much shorter.</summary>
    private const int MaxOutputTokens = 4_000;

    public async Task<ModelReply> AskAsync(string instructions, string input, CancellationToken cancellationToken)
    {
        var options = new CreateResponseOptions { StoredOutputEnabled = false, MaxOutputTokenCount = MaxOutputTokens };
        options.InputItems.Add(ResponseItem.CreateDeveloperMessageItem(instructions));
        options.InputItems.Add(ResponseItem.CreateUserMessageItem(input));

        ResponseResult result;
        try
        {
            result = (await client.CreateResponseAsync(options, cancellationToken)).Value;
        }
        catch (ClientResultException exception)
        {
            throw Failure(exception.Status, exception);
        }
        catch (CredentialUnavailableException exception)
        {
            throw new SummarizerException(
                "Für Azure ist keine Anmeldung eingerichtet (AZURE_TENANT_ID, AZURE_CLIENT_ID, AZURE_CLIENT_SECRET).", exception);
        }
        catch (AuthenticationFailedException exception)
        {
            throw new SummarizerException(
                "Die Anmeldung bei Azure ist fehlgeschlagen. Bitte AZURE_TENANT_ID, AZURE_CLIENT_ID und AZURE_CLIENT_SECRET prüfen.", exception);
        }
        catch (RequestFailedException exception)
        {
            throw Failure(exception.Status, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new SummarizerException("Das Modell ist nicht erreichbar.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SummarizerException("Das Modell hat nicht rechtzeitig geantwortet.", exception);
        }

        return new ModelReply(
            result.GetOutputText(),
            result.Usage?.InputTokenCount,
            result.Usage?.OutputTokenCount,
            result.Status == ResponseStatus.Completed);
    }

    private static SummarizerException Failure(int status, Exception inner) => status switch
    {
        401 or 403 => new SummarizerException(
            "Der Zugriff auf das Modell wurde abgelehnt. Bitte die Rolle „Foundry User“ auf dem Foundry-Projekt prüfen.", inner),
        404 => new SummarizerException("Das Modell wurde nicht gefunden. Bitte Ai__ProjectEndpoint und Ai__SummaryModel prüfen.", inner),
        408 or 429 or >= 500 => new SummarizerException("Das Modell ist gerade nicht verfügbar oder überlastet.", inner),
        _ => new SummarizerException($"Das Modell hat die Anfrage abgelehnt (HTTP {status}).", inner),
    };
}
