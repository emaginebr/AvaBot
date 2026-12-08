using System.Security.Cryptography;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Plans;

/// <summary>Imagem servida na rota publica do agente: a pronta (feature 030) ou a propria (feature 028).</summary>
public sealed record AgentImageContent(byte[] Content, string ContentType, string Sha256);

/// <summary>
/// Imagem do agente (feature 028, research R6): PNG, JPEG ou WebP de ate 2 MB, conferidos pelos bytes
/// iniciais (nao pela extensao). Feature 030: ou uma imagem pronta do catalogo, que vence a propria.
/// Sem customBranding no plano, vale a imagem padrao (a escolha fica guardada).
/// </summary>
public class AgentImageService
{
    public const string InvalidTypeMessage = "Envie uma imagem PNG, JPG ou WebP.";
    public const string TooLargeMessage = "A imagem deve ter até 2 MB.";
    public const string PresetNotFoundMessage = "Imagem não encontrada.";
    /// <summary>Tamanho do prefixo do sha256 no ?v= do imageUrl (troca o cache quando a imagem muda).</summary>
    public const int VersionLength = 8;

    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentImageRepository<AgentImage> _images;
    private readonly IAgentPlanPolicy _policy;
    private readonly AgentImagePresetCatalog _presets;

    public AgentImageService(
        IAgentRepository<Agent> agents,
        IAgentImageRepository<AgentImage> images,
        IAgentPlanPolicy policy,
        AgentImagePresetCatalog presets)
    {
        _agents = agents;
        _images = images;
        _policy = policy;
        _presets = presets;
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
        // O repositorio limpou a imagem pronta na mesma transacao (feature 030).
        agent.ImagePreset = null;

        return BuildImageUrl(agent.Slug, sha256);
    }

    /// <summary>
    /// Feature 030: escolhe uma imagem pronta ativa do catalogo e descarta a imagem propria. So o dono e
    /// so com customBranding no plano. Escolher a mesma de antes nao muda nada.
    /// </summary>
    public async Task<AgentImageUploadResultInfo> SelectPresetAsync(long agentId, long userId, string? preset)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        _policy.Ensure(agent, PlanFeature.CustomBranding);

        var chosen = _presets.Find(preset);
        if (chosen == null || !chosen.Active)
            throw new ArgumentException(PresetNotFoundMessage);

        if (!string.Equals(agent.ImagePreset, chosen.Key, StringComparison.Ordinal))
        {
            await _images.SelectPresetAsync(agent.AgentId, chosen.Key);
            agent.ImagePreset = chosen.Key;
        }

        return new AgentImageUploadResultInfo
        {
            ImageUrl = BuildImageUrl(agent.Slug, chosen.Sha256),
            ImagePreset = chosen.Key
        };
    }

    /// <summary>
    /// Remove a imagem propria e a escolha de imagem pronta (volta a padrao). So o dono; sem imagem, nada
    /// acontece.
    /// </summary>
    public async Task DeleteAsync(long agentId, long userId)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        await _images.DeleteAsync(agent.AgentId);
        agent.ImagePreset = null;
    }

    /// <summary>
    /// Imagem publica do agente: a pronta, se escolhida e no catalogo; senao, a propria. Nula se nao existe,
    /// se o agente esta suspenso ou sem customBranding.
    /// </summary>
    public async Task<AgentImageContent?> GetPublicAsync(string slug)
    {
        var agent = await _agents.GetBySlugAsync(slug);
        if (agent == null || agent.Status == 0 || !_policy.Has(agent, PlanFeature.CustomBranding))
            return null;

        var preset = _presets.Find(agent.ImagePreset);
        if (preset != null)
            return new AgentImageContent(preset.Content, preset.ContentType, preset.Sha256);

        var image = await _images.GetAsync(agent.AgentId);
        return image == null ? null : new AgentImageContent(image.Content, image.ContentType, image.Sha256);
    }

    /// <summary>imageUrl efetivo do agente (nulo = imagem padrao). A imagem pronta vence a propria.</summary>
    public async Task<string?> GetImageUrlAsync(Agent agent)
    {
        if (!_policy.Has(agent, PlanFeature.CustomBranding))
            return null;

        var preset = _presets.Find(agent.ImagePreset);
        if (preset != null)
            return BuildImageUrl(agent.Slug, preset.Sha256);

        var hash = await _images.GetHashAsync(agent.AgentId);
        return hash == null ? null : BuildImageUrl(agent.Slug, hash);
    }

    /// <summary>imageUrl efetivo de varios agentes numa consulta so (nenhuma para quem usa imagem pronta).</summary>
    public async Task<Dictionary<long, string?>> GetImageUrlsAsync(IReadOnlyCollection<Agent> agents)
    {
        var branded = agents.Where(a => _policy.Has(a, PlanFeature.CustomBranding)).ToList();
        var presets = branded
            .Select(a => (a.AgentId, Preset: _presets.Find(a.ImagePreset)))
            .Where(p => p.Preset != null)
            .ToDictionary(p => p.AgentId, p => p.Preset!);
        var hashes = await _images.GetHashesAsync(branded.Where(a => !presets.ContainsKey(a.AgentId)).Select(a => a.AgentId));

        return agents.ToDictionary(
            a => a.AgentId,
            a =>
            {
                if (!branded.Contains(a))
                    return null;
                if (presets.TryGetValue(a.AgentId, out var preset))
                    return BuildImageUrl(a.Slug, preset.Sha256);
                return hashes.TryGetValue(a.AgentId, out var hash) ? BuildImageUrl(a.Slug, hash) : null;
            });
    }

    /// <summary>Preenche plano, nome exibido, recursos, imageUrl e a imagem pronta escolhida do AgentInfo.</summary>
    public async Task ApplyAsync(AgentInfo info, Agent agent)
    {
        _policy.Apply(info, agent);
        info.ImageUrl = await GetImageUrlAsync(agent);
        info.ImagePreset = agent.ImagePreset;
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
