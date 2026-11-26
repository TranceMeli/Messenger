using FluentValidation;
using Messenger.Application.Matching.Dtos;

namespace Messenger.Application.Matching.Validators;

public class SetInterestsRequestValidator : AbstractValidator<SetInterestsRequest>
{
    public SetInterestsRequestValidator()
    {
        RuleFor(x => x.InterestIds).NotNull();
        RuleFor(x => x.InterestIds)
            .Must(ids => ids.Distinct().Count() >= MatchingPolicy.MinInterests)
            .WithMessage($"Bitte wähle mindestens {MatchingPolicy.MinInterests} Interessen.")
            .Must(ids => ids.Distinct().Count() <= MatchingPolicy.MaxInterests)
            .WithMessage($"Du kannst höchstens {MatchingPolicy.MaxInterests} Interessen wählen.")
            .Must(ids => ids.All(id => id > 0))
            .WithMessage("Ungültiges Interesse.")
            .When(x => x.InterestIds is not null);
    }
}
