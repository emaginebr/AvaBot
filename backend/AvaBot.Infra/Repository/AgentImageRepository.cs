using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentImageRepository : IAgentImageRepository<AgentImage>
{
    private readonly AvaBotContext _context;

    public AgentImageRepository(AvaBotContext context)
    {
        _context = context;
    }

    public Task<AgentImage?> GetAsync(long agentId) =>
        _context.AgentImages.AsNoTracking().FirstOrDefaultAsync(i => i.AgentId == agentId);

    public Task<string?> GetHashAsync(long agentId) =>
        _context.AgentImages.AsNoTracking()
            .Where(i => i.AgentId == agentId)
            .Select(i => i.Sha256)
            .FirstOrDefaultAsync();

    public async Task<Dictionary<long, string>> GetHashesAsync(IEnumerable<long> agentIds)
    {
        var ids = agentIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<long, string>();

        return await _context.AgentImages.AsNoTracking()
            .Where(i => ids.Contains(i.AgentId))
            .Select(i => new { i.AgentId, i.Sha256 })
            .ToDictionaryAsync(i => i.AgentId, i => i.Sha256);
    }

    public async Task<AgentImage> UpsertAsync(AgentImage image)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        image.UpdatedAt = DateTime.UtcNow;
        var existing = await _context.AgentImages.FirstOrDefaultAsync(i => i.AgentId == image.AgentId);
        if (existing == null)
        {
            _context.AgentImages.Add(image);
        }
        else
        {
            existing.Content = image.Content;
            existing.ContentType = image.ContentType;
            existing.SizeBytes = image.SizeBytes;
            existing.Sha256 = image.Sha256;
            existing.UpdatedAt = image.UpdatedAt;
        }

        await _context.SaveChangesAsync();
        // Feature 030: enviar arquivo descarta a imagem pronta.
        await SetPresetAsync(image.AgentId, null);
        await transaction.CommitAsync();
        return existing ?? image;
    }

    public async Task<bool> DeleteAsync(long agentId)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        var deleted = await _context.AgentImages.Where(i => i.AgentId == agentId).ExecuteDeleteAsync();
        // Feature 030: remover volta para a imagem padrao, inclusive com imagem pronta escolhida.
        var cleared = await SetPresetAsync(agentId, null);
        await transaction.CommitAsync();
        return deleted > 0 || cleared > 0;
    }

    public async Task SelectPresetAsync(long agentId, string preset)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        await _context.AgentImages.Where(i => i.AgentId == agentId).ExecuteDeleteAsync();
        await SetPresetAsync(agentId, preset);
        await transaction.CommitAsync();
    }

    /// <summary>Grava a imagem pronta sem regravar o agente inteiro; devolve as linhas alteradas.</summary>
    private Task<int> SetPresetAsync(long agentId, string? preset) =>
        _context.Agents
            .Where(a => a.AgentId == agentId && a.ImagePreset != preset)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ImagePreset, preset));
}
