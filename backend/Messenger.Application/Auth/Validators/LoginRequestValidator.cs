using FluentValidation;
using Messenger.Application.Auth.Dtos;

namespace Messenger.Application.Auth.Validators;

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Platform).IsInEnum();
        RuleFor(x => x.DeviceIdentifier).NotEmpty().MaximumLength(AuthPolicy.DeviceIdentifierMaxLength);
        RuleFor(x => x.DeviceName).MaximumLength(AuthPolicy.DeviceNameMaxLength);
    }
}
