using FluentValidation;
using Messenger.Domain.Groups;

namespace Messenger.Application.Groups.Dtos;

public sealed record UpdateGroupInfoRequest(string Name, string? Description);

/// <param name="Role">„Member“ oder „Moderator“. Admin wird nicht vergeben, er wechselt nur durch die Nachfolge beim Austritt.</param>
public sealed record SetMemberRoleRequest(string Role);

public sealed class UpdateGroupInfoRequestValidator : AbstractValidator<UpdateGroupInfoRequest>
{
    public UpdateGroupInfoRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Group.NameMaxLength);
        RuleFor(x => x.Description).MaximumLength(Group.DescriptionMaxLength);
    }
}

public sealed class SetMemberRoleRequestValidator : AbstractValidator<SetMemberRoleRequest>
{
    public SetMemberRoleRequestValidator()
    {
        RuleFor(x => x.Role)
            .Must(r => r is nameof(GroupRole.Member) or nameof(GroupRole.Moderator))
            .WithMessage("Die Rolle muss „Member“ oder „Moderator“ sein.");
    }
}
