using Xunit;
using AvaBot.API.Validators;
using AvaBot.DTO;

namespace AvaBot.Tests.API.Validators;

/// <summary>Feature 025: validadores da recuperacao de senha.</summary>
public class PasswordResetValidatorsTest
{
    private readonly ForgotPasswordInfoValidator _forgot = new();
    private readonly ResetPasswordInfoValidator _reset = new();

    [Theory]
    [InlineData("ana@exemplo.com", true)]
    [InlineData("", false)]
    [InlineData("nao-e-email", false)]
    public void Forgot_ShouldValidateEmail(string email, bool valid)
    {
        Assert.Equal(valid, _forgot.Validate(new ForgotPasswordInfo { Email = email }).IsValid);
    }

    [Fact]
    public void Forgot_ShouldRefuseEmailLongerThan260()
    {
        var email = new string('a', 255) + "@x.com";

        Assert.False(_forgot.Validate(new ForgotPasswordInfo { Email = email }).IsValid);
    }

    [Theory]
    [InlineData("avabot_pwd_x", "senha-nova-123", true)]
    [InlineData("", "senha-nova-123", false)]
    [InlineData("avabot_pwd_x", "curta", false)]
    [InlineData("avabot_pwd_x", "", false)]
    public void Reset_ShouldValidateTokenAndPassword(string token, string password, bool valid)
    {
        Assert.Equal(valid, _reset.Validate(new ResetPasswordInfo { Token = token, NewPassword = password }).IsValid);
    }

    [Fact]
    public void Reset_ShouldRefusePasswordLongerThan128()
    {
        var info = new ResetPasswordInfo { Token = "avabot_pwd_x", NewPassword = new string('a', 129) };

        Assert.False(_reset.Validate(info).IsValid);
    }
}
