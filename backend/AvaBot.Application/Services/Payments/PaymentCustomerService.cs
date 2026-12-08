using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Dados do pagador e cliente no Asaas (feature 032, research R11). O CPF/CNPJ e guardado so com digitos e sai
/// sempre mascarado; o cliente do Asaas e reaproveitado (busca por CPF antes de criar).
/// </summary>
public class PaymentCustomerService
{
    private readonly IUserRepository<User> _users;
    private readonly IAsaasAppService _asaas;
    private readonly ILogger<PaymentCustomerService> _logger;

    public PaymentCustomerService(IUserRepository<User> users, IAsaasAppService asaas, ILogger<PaymentCustomerService> logger)
    {
        _users = users;
        _asaas = asaas;
        _logger = logger;
    }

    public async Task<BillingProfileInfo> GetProfileAsync(long userId)
    {
        var user = await LoadAsync(userId);
        return ToInfo(user);
    }

    /// <summary>Grava o CPF/CNPJ. Trocar o documento esquece o cliente do Asaas (e outro pagador).</summary>
    public async Task<BillingProfileInfo> UpdateProfileAsync(long userId, string? cpfCnpj)
    {
        if (!CpfCnpj.IsValid(cpfCnpj))
            throw new ArgumentException(CpfCnpj.InvalidMessage);

        var user = await LoadAsync(userId);
        var digits = CpfCnpj.Normalize(cpfCnpj);
        if (!string.Equals(digits, user.CpfCnpj, StringComparison.Ordinal))
        {
            user.CpfCnpj = digits;
            user.AsaasCustomerId = null;
            await _users.UpdateBillingAsync(user.UserId, user.CpfCnpj, user.AsaasCustomerId);
            _logger.LogInformation("CPF/CNPJ do usuario {UserId} atualizado ({CpfCnpj}).", user.UserId, CpfCnpj.Mask(digits));
        }

        return ToInfo(user);
    }

    /// <summary>
    /// Cliente do Asaas do usuario. Usa o CPF/CNPJ informado (e o grava) ou o guardado; sem nenhum valido, lanca
    /// ArgumentException. Reaproveita o AsaasCustomerId; sem ele, busca por CPF e, se nao achar, cria com
    /// notificationDisabled (quem avisa e o AvaBot).
    /// </summary>
    public async Task<string> EnsureCustomerAsync(User user, string? cpfCnpj, CancellationToken cancellationToken = default)
    {
        var digits = string.IsNullOrWhiteSpace(cpfCnpj) ? user.CpfCnpj : CpfCnpj.Normalize(cpfCnpj);
        if (!CpfCnpj.IsValid(digits))
            throw new ArgumentException(CpfCnpj.InvalidMessage);

        var sameDocument = string.Equals(digits, user.CpfCnpj, StringComparison.Ordinal);
        if (sameDocument && !string.IsNullOrWhiteSpace(user.AsaasCustomerId))
            return user.AsaasCustomerId;

        var customer = await _asaas.FindCustomerByCpfCnpjAsync(digits!, cancellationToken)
            ?? await _asaas.CreateCustomerAsync(new AsaasCustomerRequest
            {
                Name = user.Name,
                CpfCnpj = digits!,
                Email = user.Email,
                ExternalReference = $"user:{user.UserId}",
                NotificationDisabled = true
            }, cancellationToken);

        user.CpfCnpj = digits;
        user.AsaasCustomerId = customer.Id;
        await _users.UpdateBillingAsync(user.UserId, user.CpfCnpj, user.AsaasCustomerId);

        _logger.LogInformation("Cliente {CustomerId} do Asaas associado ao usuario {UserId} ({CpfCnpj}).",
            customer.Id, user.UserId, CpfCnpj.Mask(digits));
        return customer.Id;
    }

    /// <summary>Esquece o cliente do Asaas (nao existe mais no ambiente atual). O CPF/CNPJ fica.</summary>
    public async Task ForgetCustomerAsync(User user)
    {
        if (string.IsNullOrWhiteSpace(user.AsaasCustomerId))
            return;
        _logger.LogWarning("Cliente {CustomerId} do usuario {UserId} nao existe no Asaas; sera recriado.", user.AsaasCustomerId, user.UserId);
        user.AsaasCustomerId = null;
        await _users.UpdateBillingAsync(user.UserId, user.CpfCnpj, null);
    }

    public static BillingProfileInfo ToInfo(User user) => new()
    {
        CpfCnpj = CpfCnpj.Mask(user.CpfCnpj),
        HasCpfCnpj = CpfCnpj.IsValid(user.CpfCnpj)
    };

    private async Task<User> LoadAsync(long userId) =>
        await _users.GetByIdAsync(userId) ?? throw new UnauthorizedAccessException("Usuario nao encontrado");
}
