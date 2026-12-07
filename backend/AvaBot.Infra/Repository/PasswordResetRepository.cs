using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class PasswordResetRepository : IPasswordResetRepository<PasswordReset>
{
    private readonly AvaBotContext _context;

    public PasswordResetRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<PasswordReset> AddAsync(PasswordReset reset)
    {
        reset.CreatedAt = DateTime.UtcNow;
        reset.UpdatedAt = reset.CreatedAt;
        _context.PasswordResets.Add(reset);
        await _context.SaveChangesAsync();
        return reset;
    }

    public async Task<PasswordReset?> GetByTokenHashAsync(string tokenHash)
    {
        return await _context.PasswordResets
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.TokenHash == tokenHash);
    }

    public async Task<int> CountCreatedSinceAsync(long userId, DateTime since)
    {
        return await _context.PasswordResets.CountAsync(r => r.UserId == userId && r.CreatedAt > since);
    }

    public async Task CancelPendingAsync(long userId, DateTime now)
    {
        await _context.PasswordResets
            .Where(r => r.UserId == userId && r.Status == PasswordResetStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, PasswordResetStatus.Cancelled)
                .SetProperty(r => r.UpdatedAt, now));
    }

    public async Task<PasswordReset> UpdateAsync(PasswordReset reset)
    {
        reset.UpdatedAt = DateTime.UtcNow;
        // So o link: Update() marcaria tambem o usuario carregado.
        var entry = _context.Entry(reset);
        if (entry.State == EntityState.Detached)
            entry.State = EntityState.Modified;
        await _context.SaveChangesAsync();
        return reset;
    }
}
