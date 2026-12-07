namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>Recebe o consumo de cada consulta ao provedor de IA (feature 026).</summary>
public interface IAiUsageRecorder<T> where T : class
{
    /// <summary>Nunca lanca nem bloqueia: a conversa nao pode depender da gravacao do consumo.</summary>
    void Record(T record);
}
