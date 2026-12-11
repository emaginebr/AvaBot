using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class UserRepository : IUserRepository<User>
{
    private readonly AvaBotContext _context;

    public UserRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<User?> GetByIdAsync(long id)
    {
        return await _context.Users.FirstOrDefaultAsync(u => u.UserId == id);
    }

    public async Task<User?> GetByEmailAsync(string normalizedEmail)
    {
        return await _context.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
    }

    public async Task<bool> EmailExistsAsync(string normalizedEmail)
    {
        return await _context.Users.AnyAsync(u => u.Email == normalizedEmail);
    }

    public async Task<int> CountAsync()
    {
        return await _context.Users.CountAsync();
    }

    public async Task<User> CreateAsync(User user)
    {
        user.CreatedAt = DateTime.UtcNow;
        user.UpdatedAt = DateTime.UtcNow;
        _context.Users.Add(user);
        await _context.SaveChangesAsync();
        return user;
    }

    public async Task<User> UpdateAsync(User user)
    {
        user.UpdatedAt = DateTime.UtcNow;
        _context.Users.Update(user);
        await _context.SaveChangesAsync();
        return user;
    }

    public async Task UpdateBillingAsync(long userId, string? cpfCnpj, string? gatewayCustomerId)
    {
        var now = DateTime.UtcNow;
        await _context.Users
            .Where(u => u.UserId == userId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.CpfCnpj, cpfCnpj)
                .SetProperty(u => u.GatewayCustomerId, gatewayCustomerId)
                .SetProperty(u => u.UpdatedAt, now));
    }

    public async Task<bool> MarkEmailVerifiedAsync(long userId, DateTime verifiedAt)
    {
        var rows = await _context.Users
            .Where(u => u.UserId == userId && u.EmailVerifiedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.EmailVerifiedAt, verifiedAt)
                .SetProperty(u => u.UpdatedAt, verifiedAt));
        return rows == 1;
    }
}
