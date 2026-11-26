using FluentValidation;
using Messenger.Application.Profiles.Dtos;
using Messenger.Domain.Users;

namespace Messenger.Application.Profiles.Validators;

public class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(UserProfile.DisplayNameMaxLength);
        RuleFor(x => x.Bio).MaximumLength(UserProfile.BioMaxLength);
        RuleFor(x => x.Language).NotEmpty().Matches("^[a-z]{2}(-[A-Z]{2})?$")
            .WithMessage("Die Sprache muss ein Code wie „de“ oder „en-GB“ sein.");
        RuleFor(x => x.TimeZone).NotEmpty().MaximumLength(64).Must(BeKnownTimeZone)
            .WithMessage("Die Zeitzone ist unbekannt.");
    }

    private static bool BeKnownTimeZone(string id)
    {
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }
}
