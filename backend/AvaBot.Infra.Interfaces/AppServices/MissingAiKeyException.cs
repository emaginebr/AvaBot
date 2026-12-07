namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>
/// O agente usa modelos proprios e nao tem chave de API salva (feature 027; antes, so chave OpenAI).
/// Deriva de InvalidOperationException para manter o tratamento atual.
/// </summary>
public class MissingAiKeyException : InvalidOperationException
{
    public const string DefaultMessage = "Este agente usa modelos proprios e ainda nao possui uma chave de API configurada.";

    public MissingAiKeyException() : base(DefaultMessage) { }
}
