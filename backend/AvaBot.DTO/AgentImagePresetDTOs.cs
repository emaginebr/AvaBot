using System.Text.Json.Serialization;

namespace AvaBot.DTO;

// Feature 030: imagens prontas do agente (contracts/api.md).

/// <summary>Imagem pronta da galeria: chave, nome exibido e URL da previa.</summary>
public class AgentImagePresetInfo
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>/agent-image-presets/{key}/image?v={sha256[..8]}</summary>
    [JsonPropertyName("imageUrl")]
    public string ImageUrl { get; set; } = string.Empty;
}

/// <summary>Escolha de uma imagem pronta para o agente (PUT /agents/{id}/image/preset).</summary>
public class AgentImagePresetSelectInfo
{
    [JsonPropertyName("preset")]
    public string? Preset { get; set; }
}
