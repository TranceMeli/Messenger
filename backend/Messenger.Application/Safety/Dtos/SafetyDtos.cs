using FluentValidation;
using Messenger.Domain.Safety;

namespace Messenger.Application.Safety.Dtos;

public sealed record BlockedUserDto(Guid UserId, string DisplayName, DateTime BlockedAt);

/// <param name="Reason">Kategorie, z. B. „Harassment“. Der Text ist optional.</param>
public sealed record ReportMemberRequest(string Reason, string? Details);

public sealed class ReportMemberRequestValidator : AbstractValidator<ReportMemberRequest>
{
    public ReportMemberRequestValidator()
    {
        RuleFor(x => x.Reason)
            .Must(r => Enum.TryParse<ReportReason>(r, out _) && !int.TryParse(r, out _))
            .WithMessage("Bitte wähle einen Grund aus.");
        RuleFor(x => x.Details).MaximumLength(UserReport.DetailsMaxLength);
    }
}
