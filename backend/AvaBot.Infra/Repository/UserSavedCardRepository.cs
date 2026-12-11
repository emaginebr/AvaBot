using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>Cartao salvo da conta (feature 034). O token chega ja cifrado; nada aqui o loga.</summary>
public class UserSavedCardRepository : IUserSavedCardRepository<UserSavedCard>
{
    private readonly AvaBotContext _context;

    public UserSavedCardRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<UserSavedCard?> GetByUserAsync(long userId)
    {
        return await _context.UserSavedCards
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.UserId == userId);
    }

    public async Task<UserSavedCard> UpsertAsync(UserSavedCard card)
    {
        // Feature 034 (research R10): o chamador informa o instante (o created_at da compra que salvou o cartao).
        var now = card.UpdatedAt == default ? DateTime.UtcNow : card.UpdatedAt;
        var existing = await _context.UserSavedCards.FirstOrDefaultAsync(c => c.UserId == card.UserId);
        if (existing == null)
        {
            card.SavedCardId = 0;
            card.CreatedAt = now;
            card.UpdatedAt = now;
            _context.UserSavedCards.Add(card);
            try
            {
                await _context.SaveChangesAsync();
                return card;
            }
            catch (DbUpdateException)
            {
                // Outro pedido gravou o cartao do usuario ao mesmo tempo (indice unico): substitui o dele.
                _context.Entry(card).State = EntityState.Detached;
                existing = await _context.UserSavedCards.FirstOrDefaultAsync(c => c.UserId == card.UserId);
                if (existing == null)
                    throw;
            }
        }

        existing.GatewayCustomerId = card.GatewayCustomerId;
        existing.TokenEncrypted = card.TokenEncrypted;
        existing.Brand = card.Brand;
        existing.Last4 = card.Last4;
        existing.UpdatedAt = now;
        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteByUserAsync(long userId)
    {
        var existing = await _context.UserSavedCards.FirstOrDefaultAsync(c => c.UserId == userId);
        if (existing == null)
            return false;
        _context.UserSavedCards.Remove(existing);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteByUserIfNotUpdatedAfterAsync(long userId, DateTime notUpdatedAfter)
    {
        var deleted = await _context.UserSavedCards
            .Where(c => c.UserId == userId && c.UpdatedAt <= notUpdatedAfter)
            .ExecuteDeleteAsync();
        return deleted > 0;
    }
}
