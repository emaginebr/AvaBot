namespace AvaBot.Infra.Interfaces.Repository;

public interface IAgentRepository<T> where T : class
{
    Task<List<T>> GetAllAsync();
    Task<T?> GetByIdAsync(long id);
    Task<T?> GetBySlugAsync(string slug);
    Task<T> CreateAsync(T agent);
    Task<T> UpdateAsync(T agent);
    // Sem DeleteAsync: agentes nao sao excluidos, so suspensos pelo dono (feature 023).
    Task<bool> SlugExistsAsync(string slug, long? excludeId = null);
    Task<T?> GetByTelegramBotTokenAsync(string token, long? excludeId = null);
    Task<T?> GetByWhatsappTokenAsync(string token, long? excludeId = null);

    // Filtro por membro (feature 023; antes, por dono). Os metodos sem usuario acima continuam
    // para rotas publicas. Trazem o dono carregado (Owner).
    Task<List<T>> GetAllByMemberAsync(long userId);
    Task<T?> GetByIdAsync(long id, long userId);
    Task<T?> GetBySlugAsync(string slug, long userId);
    Task<int> CountWithoutOwnerAsync();
    Task<int> AssignOwnerToOrphansAsync(long ownerUserId);
}
