using FluentValidation;
using SoloCrm.Application.Abstractions;

namespace SoloCrm.Application.Features.Settings;

/// <summary>Saves the „Heute“ settings: threshold for „eingeschlafene“ requests (US-12 AK2) and preview days for upcoming tasks (SOL-65).</summary>
public static class UpdateTodaySettings
{
    public const int MaxStaleOpportunityDays = 365;

    public const int MaxUpcomingTaskDays = 30;

    public sealed record Command(int StaleOpportunityDays, int UpcomingTaskDays);

    public sealed record Result;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.StaleOpportunityDays)
                .InclusiveBetween(1, MaxStaleOpportunityDays)
                .WithMessage($"Der Schwellwert muss zwischen 1 und {MaxStaleOpportunityDays} Tagen liegen.");
            RuleFor(c => c.UpcomingTaskDays)
                .InclusiveBetween(0, MaxUpcomingTaskDays)
                .WithMessage($"Die Vorschau muss zwischen 0 und {MaxUpcomingTaskDays} Tagen liegen.");
        }
    }

    public sealed class Handler(IAppSettings settings, IValidator<Command> validator) : ICommandHandler<Command, Result>
    {
        public async Task<Result<Result>> Handle(Command command, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return validation.ToValidationError();
            }

            await settings.SetAsync(AppSettingKeys.StaleOpportunityDays, command.StaleOpportunityDays, cancellationToken);
            await settings.SetAsync(AppSettingKeys.UpcomingTaskDays, command.UpcomingTaskDays, cancellationToken);
            return new Result();
        }
    }
}
