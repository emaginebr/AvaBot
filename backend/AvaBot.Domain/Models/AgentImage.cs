namespace AvaBot.Domain.Models;

/// <summary>Imagem do agente (feature 028, research R6): uma por agente, ate 2 MB, no PostgreSQL.</summary>
public class AgentImage
{
    public const int MaxSizeBytes = 2 * 1024 * 1024;

    public long AgentId { get; set; }
    public byte[] Content { get; set; } = Array.Empty<byte>();
    /// <summary>image/png, image/jpeg ou image/webp.</summary>
    public string ContentType { get; set; } = string.Empty;
    public int SizeBytes { get; set; }
    /// <summary>SHA-256 em hexadecimal minusculo; e o ETag.</summary>
    public string Sha256 { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }

    public Agent? Agent { get; set; }
}
