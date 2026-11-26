using Messenger.Application.Auth.Dtos;
using Messenger.Application.Auth.Validators;
using Messenger.Domain.Users;

namespace Messenger.Tests;

public class ValidatorTests
{
    private static RegisterRequest Valid() =>
        new("a@b.de", "Sup3rGeheim-Passwort", "Name", DevicePlatform.Web, "dev-1", "Browser");

    [Fact]
    public void Valid_registration_passes()
    {
        Assert.True(new RegisterRequestValidator().Validate(Valid()).IsValid);
    }

    [Theory]
    [InlineData("zukurz1A")]
    [InlineData("nurkleinbuchstaben1")]
    [InlineData("NURGROSSBUCHSTABEN1")]
    [InlineData("KeineZiffernHierX")]
    public void Weak_passwords_are_rejected(string password)
    {
        var result = new RegisterRequestValidator().Validate(Valid() with { Password = password });

        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("kein-at-zeichen")]
    public void Invalid_emails_are_rejected(string email)
    {
        Assert.False(new RegisterRequestValidator().Validate(Valid() with { Email = email }).IsValid);
    }

    [Fact]
    public void Display_name_length_is_limited()
    {
        var tooLong = new string('x', UserProfile.DisplayNameMaxLength + 1);

        Assert.False(new RegisterRequestValidator().Validate(Valid() with { DisplayName = tooLong }).IsValid);
    }

    [Fact]
    public void Unknown_platform_is_rejected()
    {
        Assert.False(new RegisterRequestValidator().Validate(Valid() with { Platform = (DevicePlatform)99 }).IsValid);
    }
}
