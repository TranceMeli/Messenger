using FluentValidation;
using Messenger.Application.Catalog.Dtos;
using Messenger.Domain.Matching;

namespace Messenger.Application.Catalog.Validators;

public class SuggestInterestRequestValidator : AbstractValidator<SuggestInterestRequest>
{
    public SuggestInterestRequestValidator()
    {
        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage("Bitte wähle eine Kategorie.");
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Bitte gib einen Namen ein.");

        // Nur für nicht leere Namen, sonst erschiene zur Leermeldung noch „mindestens 2 Zeichen“.
        RuleFor(x => x.Name)
            .Custom((name, context) =>
            {
                // Dieselbe Normalisierung wie später beim Speichern, damit die Prüfung nicht anders urteilt als der Dienst.
                var message = InterestNaming.Validate(InterestNaming.Normalize(name));
                if (message is not null) context.AddFailure(message);
            })
            .When(x => !string.IsNullOrWhiteSpace(x.Name));
    }
}
