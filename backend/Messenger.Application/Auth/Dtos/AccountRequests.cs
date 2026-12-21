using FluentValidation;

namespace Messenger.Application.Auth.Dtos;

/// <summary>Antwort auf die Registrierung, wenn die E-Mail-Adresse erst bestätigt werden muss (es gibt noch keine Sitzung).</summary>
public sealed record RegistrationPendingResponse(bool ConfirmationRequired, string Email);

public sealed record ConfirmEmailRequest(Guid UserId, string Token);

public sealed record ResendConfirmationRequest(string Email);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(Guid UserId, string Token, string NewPassword);

public class ConfirmEmailRequestValidator : AbstractValidator<ConfirmEmailRequest>
{
    public ConfirmEmailRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2000);
    }
}

public class ResendConfirmationRequestValidator : AbstractValidator<ResendConfirmationRequest>
{
    public ResendConfirmationRequestValidator() => RuleFor(x => x.Email).NotEmpty().MaximumLength(254).EmailAddress();
}

public class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator() => RuleFor(x => x.Email).NotEmpty().MaximumLength(254).EmailAddress();
}

public class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(AuthPolicy.PasswordMinLength)
            .Matches("[a-z]").WithMessage("Das Passwort braucht mindestens einen Kleinbuchstaben.")
            .Matches("[A-Z]").WithMessage("Das Passwort braucht mindestens einen Großbuchstaben.")
            .Matches("[0-9]").WithMessage("Das Passwort braucht mindestens eine Ziffer.");
    }
}
