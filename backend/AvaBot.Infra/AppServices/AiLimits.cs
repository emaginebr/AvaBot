namespace AvaBot.Infra.AppServices;

/// <summary>Feature 040 (FR-015): limites comuns a todos os provedores de IA.</summary>
public static class AiLimits
{
    /// <summary>Teto de tokens de saida por rodada de resposta (a reescrita da busca usa um teto proprio, menor).</summary>
    public const int MaxOutputTokens = 4096;
}
