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
        return existing ?? image;
    }

    public async Task<bool> DeleteAsync(long agentId)
    {
        var deleted = await _context.AgentImages.Where(i => i.AgentId == agentId).ExecuteDeleteAsync();
        return deleted > 0;
    }
}
