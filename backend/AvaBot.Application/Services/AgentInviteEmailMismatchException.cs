namespace AvaBot.Application.Services;

/// <summary>O convite foi feito para outro email que nao o da conta logada (feature 023). O painel responde 403.</summary>
public class AgentInviteEmailMismatchException : InvalidOperationException
{
    public const string DefaultMessage = "Este convite foi enviado para outro email";

    public AgentInviteEmailMismatchException() : base(DefaultMessage)
    {
    }
}
