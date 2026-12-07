using System.Security.Cryptography;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Imagem do agente (feature 028, research R6): PNG, JPEG ou WebP de ate 2 MB, conferidos pelos bytes
/// iniciais (nao pela extensao). Sem customBranding no plano, vale a imagem padrao.
/// </summary>
public class AgentImageService
{
    public const string InvalidTypeMessage = "Envie uma imagem PNG, JPG ou WebP.";
    public const string TooLargeMessage = "A imagem deve ter até 2 MB.";
    /// <summary>Tamanho do prefixo do sha256 no ?v= do imageUrl (troca o cache quando a imagem muda).</summary>
    public const int VersionLength = 8;

    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentImageRepository<AgentImage> _images;
    private readonly IAgentPlanPolicy _policy;

    public AgentImageService(IAgentRepository<Agent> agents, IAgentImageRepository<AgentImage> images, IAgentPlanPolicy policy)
    {
        _agents = agents;
        _images = images;
        _policy = policy;
    }

    /// <summary>Tipo da imagem pelos bytes iniciais; nulo se nao for PNG, JPEG nem WebP.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> content)
    {
        if (content.Length >= 8 && content[0] == 0x89 && content[1] == 0x50 && content[2] == 0x4E && content[3] == 0x47
            && content[4] == 0x0D && content[5] == 0x0A && content[6] == 0x1A && content[7] == 0x0A)
            return "image/png";

        if (content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF)
            return "image/jpeg";

        // RIFF....WEBP
        if (content.Length >= 12 && content[0] == (byte)'R' && content[1] == (byte)'I' && content[2] == (byte)'F' && content[3] == (byte)'F'
            && content[8] == (byte)'W' && content[9] == (byte)'E' && content[10] == (byte)'B' && content[11] == (byte)'P')
            return "image/webp";

        return null;
    }

    public static string BuildImageUrl(string slug, string sha256) =>
        $"/agents/{Uri.EscapeDataString(slug)}/image?v={sha256[..Math.Min(VersionLength, sha256.Length)]}";

    /// <summary>Envia ou substitui a imagem. So o dono e so com customBranding no plano. Devolve o imageUrl.</summary>
    public async Task<string> UploadAsync(long agentId, long userId, byte[] content)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        _policy.Ensure(agent, PlanFeature.CustomBranding);

        if (content.Length > AgentImage.MaxSizeBytes)
            throw new ArgumentException(TooLargeMessage);

        var contentType = (content.Length == 0 ? null : DetectContentType(content))
            ?? throw new ArgumentException(InvalidTypeMessage);

        var sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
        await _images.UpsertAsync(new AgentImage
        {
            AgentId = agent.AgentId,
            Content = content,
            ContentType = contentType,
            SizeBytes = content.Length,
            Sha256 = sha256
        });

        return BuildImageUrl(agent.Slug, sha256);
    }

    /// <summary>Remove a imagem (volta a padrao). So o dono; sem imagem, nada acontece.</summary>
    public async Task DeleteAsync(long agentId, long userId)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        await _images.DeleteAsync(agent.AgentId);
    }

    /// <summary>Imagem publica do agente; nula se nao existe, se o agente esta suspenso ou sem customBranding.</summary>
    public async Task<AgentImage?> GetPublicAsync(string slug)
    {
        var agent = await _agents.GetBySlugAsync(slug);
        if (agent == null || agent.Status == 0 || !_policy.Has(agent, PlanFeature.CustomBranding))
            return null;
        return await _images.GetAsync(agent.AgentId);
    }

    /// <summary>imageUrl efetivo do agente (nulo = imagem padrao).</summary>
    public async Task<string?> GetImageUrlAsync(Agent agent)
    {
        if (!_policy.Has(agent, PlanFeature.CustomBranding))
            return null;
        var hash = await _images.GetHashAsync(agent.AgentId);
        return hash == null ? null : BuildImageUrl(agent.Slug, hash);
    }

    /// <summary>imageUrl efetivo de varios agentes numa consulta so.</summary>
    public async Task<Dictionary<long, string?>> GetImageUrlsAsync(IReadOnlyCollection<Agent> agents)
    {
        var branded = agents.Where(a => _policy.Has(a, PlanFeature.CustomBranding)).ToList();
        var hashes = await _images.GetHashesAsync(branded.Select(a => a.AgentId));
        return agents.ToDictionary(
            a => a.AgentId,
            a => hashes.TryGetValue(a.AgentId, out var hash) && branded.Contains(a) ? BuildImageUrl(a.Slug, hash) : null);
    }

    /// <summary>Preenche plano, nome exibido, recursos e imageUrl do AgentInfo.</summary>
    public async Task ApplyAsync(AgentInfo info, Agent agent)
    {
        _policy.Apply(info, agent);
        info.ImageUrl = await GetImageUrlAsync(agent);
    }

    private async Task<Agent> LoadOwnedAsync(long agentId, long userId)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        return agent;
    }
}
