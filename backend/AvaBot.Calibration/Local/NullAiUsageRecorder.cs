using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Calibration.Local;

/// <summary>A calibracao roda sem banco: o consumo fica so no rastreamento do relatorio (feature 026, R5).</summary>
public class NullAiUsageRecorder : IAiUsageRecorder<AiUsageRecord>
{
    public void Record(AiUsageRecord record) { }
}
