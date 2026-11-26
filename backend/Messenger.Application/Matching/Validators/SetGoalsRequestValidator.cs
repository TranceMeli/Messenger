using FluentValidation;
using Messenger.Application.Matching.Dtos;

namespace Messenger.Application.Matching.Validators;

public class SetGoalsRequestValidator : AbstractValidator<SetGoalsRequest>
{
    // Ziele sind optional, eine leere Liste ist erlaubt. Die Obergrenze verhindert missbräuchlich große Anfragen.
    private const int MaxGoals = 20;

    public SetGoalsRequestValidator()
    {
        RuleFor(x => x.GoalIds).NotNull();
        RuleFor(x => x.GoalIds)
            .Must(ids => ids.Distinct().Count() <= MaxGoals)
            .WithMessage("Zu viele Ziele gewählt.")
            .Must(ids => ids.All(id => id > 0))
            .WithMessage("Ungültiges Ziel.")
            .When(x => x.GoalIds is not null);
    }
}
