namespace AvaBot.Application.Services;

/// <summary>Link de recuperacao invalido, usado, cancelado ou vencido: sempre a mesma mensagem.</summary>
public class InvalidPasswordResetTokenException : Exception
{
    public InvalidPasswordResetTokenException() : base(UserService.InvalidResetLinkMessage) { }
}
