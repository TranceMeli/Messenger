using FluentValidation;
using Messenger.Application.Matching.Dtos;
using Messenger.Domain.Matching;

namespace Messenger.Application.Matching.Validators;

public class UpdatePreferencesRequestValidator : AbstractValidator<UpdatePreferencesRequest>
{
    public UpdatePreferencesRequestValidator()
    {
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.GroupSize).IsInEnum();
        RuleFor(x => x.Openness).IsInEnum();
        RuleFor(x => x.Intensity).IsInEnum();
        RuleFor(x => x.ActivityTimes).NotNull();
        RuleForEach(x => x.ActivityTimes)
            // Jede Zeit muss ein einzelner, bekannter Wert sein. „None“ und Kombinationen sind keine gültigen Einträge.
            .Must(t => t is ActivityTimes.Morning or ActivityTimes.Afternoon or ActivityTimes.Evening or ActivityTimes.Weekend)
            .WithMessage("Ungültige Aktivitätszeit.")
            .When(x => x.ActivityTimes is not null);
    }
}
