using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class EmailVerificationCodeRepository : IEmailVerificationCodeRepository<EmailVerificationCode>
{
    private readonly AvaBotContext _context;

    public EmailVerificationCodeRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<EmailVerificationCode> CreateAsync(EmailVerificationCode code)
    {
        if (code.CreatedAt == default)
            code.CreatedAt = DateTime.UtcNow;
        _context.EmailVerificationCodes.Add(code);
        await _context.SaveChangesAsync();
        return code;
    }

    public async Task<EmailVerificationCode?> GetCurrentAsync(long userId, DateTime now)
    {
        return await _context.EmailVerificationCodes
            .Where(c => c.UserId == userId && c.UsedAt == null && c.InvalidatedAt == null && c.ExpiresAt > now)
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.EmailVerificationCodeId)
            .FirstOrDefaultAsync();
    }

    public async Task<EmailVerificationCode?> GetLastAsync(long userId)
    {
        return await _context.EmailVerificationCodes
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.EmailVerificationCodeId)
            .FirstOrDefaultAsync();
    }

    public async Task<int> CountSinceAsync(long userId, DateTime since)
    {
        return await _context.EmailVerificationCodes.CountAsync(c => c.UserId == userId && c.CreatedAt > since);
    }

    public async Task<DateTime?> GetFirstCreatedSinceAsync(long userId, DateTime since)
    {
        return await _context.EmailVerificationCodes
            .Where(c => c.UserId == userId && c.CreatedAt > since)
            .OrderBy(c => c.CreatedAt)
            .Select(c => (DateTime?)c.CreatedAt)
            .FirstOrDefaultAsync();
    }

    public async Task InvalidateOpenAsync(long userId, DateTime now)
    {
        await _context.EmailVerificationCodes
            .Where(c => c.UserId == userId && c.UsedAt == null && c.InvalidatedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.InvalidatedAt, now));
    }

    public async Task<EmailVerificationCode> UpdateAsync(EmailVerificationCode code)
    {
        // So o codigo: Update() marcaria tambem o usuario, se estivesse carregado.
        var entry = _context.Entry(code);
        if (entry.State == EntityState.Detached)
            entry.State = EntityState.Modified;
        await _context.SaveChangesAsync();
        return code;
    }
}
