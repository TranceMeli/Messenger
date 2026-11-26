using FluentValidation;
using Messenger.Application.Auth.Dtos;
using Messenger.Domain.Users;

namespace Messenger.Application.Auth.Validators;

public class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(254).EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MinimumLength(AuthPolicy.PasswordMinLength)
            .Matches("[a-z]").WithMessage("Das Passwort braucht mindestens einen Kleinbuchstaben.")
            .Matches("[A-Z]").WithMessage("Das Passwort braucht mindestens einen Großbuchstaben.")
            .Matches("[0-9]").WithMessage("Das Passwort braucht mindestens eine Ziffer.");
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(UserProfile.DisplayNameMaxLength);
        RuleFor(x => x.Platform).IsInEnum();
        RuleFor(x => x.DeviceIdentifier).NotEmpty().MaximumLength(AuthPolicy.DeviceIdentifierMaxLength);
        RuleFor(x => x.DeviceName).MaximumLength(AuthPolicy.DeviceNameMaxLength);
    }
}
