using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SoloCrm.Application.Abstractions;
using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Application.Features.CustomProperties;

/// <summary>Applies a new order to the custom properties of one entity type; the list must contain each exactly once (SPEC 2.7).</summary>
public static class ReorderPropertyDefinitions
{
    public sealed record Command(PropertyEntityType EntityType, IReadOnlyList<Guid> OrderedIds);

    public sealed record Result(int Count);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.EntityType).IsInEnum().WithMessage("Unbekannter Datensatztyp.");
            RuleFor(c => c.OrderedIds).NotNull();
        }
    }

    public sealed class Handler(ICrmDbContextFactory dbFactory, IValidator<Command> validator) : ICommandHandler<Command, Result>
    {
        public async Task<Result<Result>> Handle(Command command, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var definitions = await db.PropertyDefinitions
                .Where(d => d.EntityType == command.EntityType)
                .ToDictionaryAsync(d => d.Id, cancellationToken);

            if (command.OrderedIds.Count != definitions.Count
                || command.OrderedIds.Distinct().Count() != definitions.Count
                || !command.OrderedIds.All(definitions.ContainsKey))
            {
                return CustomPropertyErrors.IncompleteOrder;
            }

            for (var i = 0; i < command.OrderedIds.Count; i++)
            {
                definitions[command.OrderedIds[i]].MoveTo(i);
            }

            await db.SaveChangesAsync(cancellationToken);

            return new Result(definitions.Count);
        }
    }
}
