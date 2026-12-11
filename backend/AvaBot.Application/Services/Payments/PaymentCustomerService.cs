using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Dados do pagador e cliente no Asaas (feature 032, research R11). O CPF/CNPJ e guardado so com digitos e sai
/// sempre mascarado; o cliente do Asaas e reaproveitado (busca por CPF antes de criar). Feature 034 (FR-012, research
/// R3): trocar o CPF/CNPJ ou o cliente do Asaas apaga o cartao salvo, que pertence ao cliente antigo.
/// </summary>
public class PaymentCustomerService
{
    private readonly IUserRepository<User> _users;
    private readonly IAsaasAppService _asaas;
    private readonly IUserSavedCardRepository<UserSavedCard> _savedCards;
    private readonly ILogger<PaymentCustomerService> _logger;

    public PaymentCustomerService(IUserRepository<User> users, IAsaasAppService asaas,
        IUserSavedCardRepository<UserSavedCard> savedCards, ILogger<PaymentCustomerService> logger)
    {
        _users = users;
        _asaas = asaas;
        _savedCards = savedCards;
        _logger = logger;
    }

    public async Task<BillingProfileInfo> GetProfileAsync(long userId)
    {
        var user = await LoadAsync(userId);
        return ToInfo(user);
    }

    /// <summary>
    /// Grava o CPF/CNPJ. Trocar o documento esquece o cliente do Asaas (e outro pagador) e apaga o cartao salvo.
    /// </summary>
    public async Task<BillingProfileInfo> UpdateProfileAsync(long userId, string? cpfCnpj)
    {
        if (!CpfCnpj.IsValid(cpfCnpj))
            throw new ArgumentException(CpfCnpj.InvalidMessage);

        var user = await LoadAsync(userId);
        var digits = CpfCnpj.Normalize(cpfCnpj);
        if (!string.Equals(digits, user.CpfCnpj, StringComparison.Ordinal))
        {
            user.CpfCnpj = digits;
            user.GatewayCustomerId = null;
            await _users.UpdateBillingAsync(user.UserId, user.CpfCnpj, user.GatewayCustomerId);
            _logger.LogInformation("CPF/CNPJ do usuario {UserId} atualizado ({CpfCnpj}).", user.UserId, CpfCnpj.Mask(digits));
            await ForgetSavedCardAsync(user.UserId);
        }

        return ToInfo(user);
    }

    /// <summary>
    /// Cliente do Asaas do usuario. Usa o CPF/CNPJ informado (e o grava) ou o guardado; sem nenhum valido, lanca
    /// ArgumentException. Reaproveita o GatewayCustomerId; sem ele, busca por CPF e, se nao achar, cria com
    /// notificationDisabled (quem avisa e o AvaBot). Feature 034: outro documento ou outro cliente apaga o cartao salvo.
    /// </summary>
    public async Task<string> EnsureCustomerAsync(User user, string? cpfCnpj, CancellationToken cancellationToken = default)
    {
        var digits = string.IsNullOrWhiteSpace(cpfCnpj) ? user.CpfCnpj : CpfCnpj.Normalize(cpfCnpj);
        if (!CpfCnpj.IsValid(digits))
            throw new ArgumentException(CpfCnpj.InvalidMessage);

        var sameDocument = string.Equals(digits, user.CpfCnpj, StringComparison.Ordinal);
        if (sameDocument && !string.IsNullOrWhiteSpace(user.GatewayCustomerId))
            return user.GatewayCustomerId;

        var customer = await _asaas.FindCustomerByCpfCnpjAsync(digits!, cancellationToken)
            ?? await _asaas.CreateCustomerAsync(new AsaasCustomerRequest
            {
                Name = user.Name,
                CpfCnpj = digits!,
                Email = user.Email,
                ExternalReference = $"user:{user.UserId}",
                NotificationDisabled = true
            }, cancellationToken);

        var previousCustomerId = user.GatewayCustomerId;
        user.CpfCnpj = digits;
        user.GatewayCustomerId = customer.Id;
        await _users.UpdateBillingAsync(user.UserId, user.CpfCnpj, user.GatewayCustomerId);
        if (!sameDocument || (!string.IsNullOrWhiteSpace(previousCustomerId)
                              && !string.Equals(previousCustomerId, customer.Id, StringComparison.Ordinal)))
            await ForgetSavedCardAsync(user.UserId);

        _logger.LogInformation("Cliente {CustomerId} do Asaas associado ao usuario {UserId} ({CpfCnpj}).",
            customer.Id, user.UserId, CpfCnpj.Mask(digits));
        return customer.Id;
    }

    /// <summary>
    /// Esquece o cliente do Asaas (nao existe mais no ambiente atual). O CPF/CNPJ fica; o cartao salvo, ligado ao
    /// cliente antigo, e apagado (feature 034).
    /// </summary>
    public async Task ForgetCustomerAsync(User user)
    {
        if (string.IsNullOrWhiteSpace(user.GatewayCustomerId))
            return;
        _logger.LogWarning("Cliente {CustomerId} do usuario {UserId} nao existe no Asaas; sera recriado.", user.GatewayCustomerId, user.UserId);
        user.GatewayCustomerId = null;
        await _users.UpdateBillingAsync(user.UserId, user.CpfCnpj, null);
        await ForgetSavedCardAsync(user.UserId);
    }

    // Feature 034 (FR-012): o token do cartao pertence ao cliente que o gerou.
    private async Task ForgetSavedCardAsync(long userId)
    {
        if (await _savedCards.DeleteByUserAsync(userId))
            _logger.LogInformation("Cartao salvo do usuario {UserId} removido: o pagador mudou.", userId);
    }

    public static BillingProfileInfo ToInfo(User user) => new()
    {
        CpfCnpj = CpfCnpj.Mask(user.CpfCnpj),
        HasCpfCnpj = CpfCnpj.IsValid(user.CpfCnpj)
    };

    private async Task<User> LoadAsync(long userId) =>
        await _users.GetByIdAsync(userId) ?? throw new UnauthorizedAccessException("Usuario nao encontrado");
}
