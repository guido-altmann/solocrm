using FluentValidation;
using SoloCrm.Application.Abstractions;
using SoloCrm.Application.Features.Common;
using SoloCrm.Application.Features.CustomProperties;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Domain.Organizations;

namespace SoloCrm.Application.Features.Organizations;

/// <summary>
/// Creates an organization; only the name is required (US-03).
/// </summary>
public static class CreateOrganization
{
    public sealed record Command(
        string? Name,
        OrganizationType Type = OrganizationType.Other,
        string? Website = null,
        AddressData? Address = null,
        string? Notes = null,
        string? Phone = null,
        string? Email = null,
        IReadOnlyDictionary<string, PropertyValue?>? CustomProperties = null) : IOrganizationFields;

    public sealed record Result(Guid Id);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            Include(new OrganizationFieldsValidator<Command>());
        }
    }

    public sealed class Handler(ICrmDbContextFactory dbFactory, IValidator<Command> validator)
        : ICommandHandler<Command, Result>
    {
        public async Task<Result<Result>> Handle(Command command, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var customProperties = await CustomPropertyRules.NormalizeAsync(
                db, PropertyEntityType.Organization, command.CustomProperties, CustomPropertyRules.ErrorPrefix, cancellationToken);
            if (customProperties.IsFailure)
            {
                return customProperties.Error;
            }

            var organization = Organization.Create(
                command.Name!, command.Type, command.Website, command.Address?.ToAddress(), command.Notes, command.Phone, command.Email);
            db.Organizations.Add(organization);
            CustomPropertyRules.Apply(organization, customProperties.Value);
            await db.SaveChangesAsync(cancellationToken);

            return new Result(organization.Id);
        }
    }
}
