using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Web.Endpoints;

/// <summary><c>/api/v1/property-definitions</c> (SPEC 5, 2.7): read only, the definitions are maintained in the UI.</summary>
internal static class PropertyDefinitionEndpoints
{
    public static void MapPropertyDefinitionEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/property-definitions", GetAsync)
            .WithTags("Eigene Felder")
            .WithSummary("Definitionen der eigenen Felder in ihrer Reihenfolge (optional je entityType: Contact, Organization, Opportunity)")
            .Produces<IReadOnlyList<PropertyDefinitionResponse>>()
            .ProducesValidationProblem();
    }

    private static async Task<IResult> GetAsync(
        string? entityType,
        IQueryHandler<GetPropertyDefinitions.Query, GetPropertyDefinitions.Result> getDefinitions,
        CancellationToken cancellationToken)
    {
        PropertyEntityType? type = null;
        if (!string.IsNullOrWhiteSpace(entityType))
        {
            // Names only: Enum.TryParse would also accept numbers such as "1".
            var name = Enum.GetNames<PropertyEntityType>()
                .FirstOrDefault(n => string.Equals(n, entityType.Trim(), StringComparison.OrdinalIgnoreCase));
            if (name is null)
            {
                return ApiResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["entityType"] = ["Erwartet Contact, Organization oder Opportunity."],
                });
            }

            type = Enum.Parse<PropertyEntityType>(name);
        }

        var result = await getDefinitions.Handle(new GetPropertyDefinitions.Query(type), cancellationToken);
        return result.Match<IResult>(
            r => TypedResults.Ok(r.Items.Select(PropertyDefinitionResponse.From).ToList()),
            ApiResults.Problem);
    }
}
