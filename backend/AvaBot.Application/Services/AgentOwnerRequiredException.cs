namespace AvaBot.Application.Services;

/// <summary>
/// Acao reservada ao dono do agente (feature 023): suspender/reativar e remover membros.
/// Herda de InvalidOperationException para o MCP devolver a mensagem como erro de ferramenta;
/// o painel responde 403.
/// </summary>
public class AgentOwnerRequiredException : InvalidOperationException
{
    public const string SuspendMessage = "Só o dono do agente pode suspendê-lo";
    public const string RemoveMemberMessage = "Só o dono do agente pode remover membros";
    /// <summary>Feature 028: troca de plano, pacotes de tokens e imagem (contracts/api.md).</summary>
    public const string OwnerOnlyMessage = "Só o dono do agente pode fazer isso.";

    public AgentOwnerRequiredException(string message = SuspendMessage) : base(message)
    {
    }
}
