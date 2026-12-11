using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Cartao de credito salvo da conta (feature 034, research R1-R3, R6):
/// - PrepareAsync monta o cartao da cobranca: o token decifrado do cartao salvo (useSavedCard), o token de uma
///   tokenizacao nova (saveCard) ou o cartao aberto, como na feature 032. A falha da tokenizacao nao impede a compra:
///   segue com o cartao aberto e cardSaved = false;
/// - CommitAsync grava (ou substitui) o cartao quando a cobranca e aceita (aprovada ou pendente, research R10) ou a
///   troca do cartao da assinatura da certo; so a recusa imediata nao salva;
/// - ForgetSavedByPurchaseAsync apaga o cartao salvo por uma compra que depois fecha sem pagamento (recusa, reprovacao
///   na analise de risco, cobranca cancelada ou vencida), se o cartao salvo ainda for o daquela compra (R10);
/// - o token e cifrado com o ISecretProtector e nunca e logado nem devolvido (os logs registram ids e a bandeira).
/// </summary>
public class SavedCardService
{
    public const string CardSavedMessage = "Cartão salvo para as próximas compras.";
    public const string CardNotSavedMessage = "Não foi possível salvar o cartão. A compra foi concluída normalmente.";
    public const string SavedCardRefusedMessage = "O cartão salvo foi recusado. Use outro cartão.";
    public const string RemovedMessage = "Cartão removido.";
    public const string CreditCardOnlyMessage = "O cartão salvo só vale no pagamento com cartão de crédito.";
    public const string SavedCardWithCardDataMessage = "Para usar o cartão salvo, não envie os dados de outro cartão.";
    public const string SavedCardOtherCustomerMessage = "O cartão salvo é de outro cadastro de pagador. Use outro cartão.";

    private readonly IUserSavedCardRepository<UserSavedCard> _cards;
    private readonly IAsaasAppService _asaas;
    private readonly ISecretProtector _protector;
    private readonly ILogger<SavedCardService> _logger;

    public SavedCardService(
        IUserSavedCardRepository<UserSavedCard> cards,
        IAsaasAppService asaas,
        ISecretProtector protector,
        ILogger<SavedCardService> logger)
    {
        _cards = cards;
        _asaas = asaas;
        _protector = protector;
        _logger = logger;
    }

    /// <summary>GET me/saved-card: bandeira, final e data; nulo sem cartao. O token nunca sai daqui.</summary>
    public async Task<SavedCardInfo?> GetInfoAsync(long userId)
    {
        var card = await _cards.GetByUserAsync(userId);
        return card == null
            ? null
            : new SavedCardInfo { Brand = card.Brand, Last4 = card.Last4, CreatedAt = card.CreatedAt };
    }

    /// <summary>DELETE me/saved-card: apaga o cartao (idempotente). As assinaturas ativas nao mudam (FR-011).</summary>
    public async Task DeleteAsync(long userId)
    {
        if (await _cards.DeleteByUserAsync(userId))
            _logger.LogInformation("Cartao salvo do usuario {UserId} removido.", userId);
    }

    /// <summary>
    /// Regras do corpo (contracts/api.md), conferidas tambem pelo PaymentInfoValidator: saveCard e useSavedCard so no
    /// cartao; com useSavedCard, sem cartao, sem titular e sem saveCard; sem useSavedCard, cartao e titular
    /// obrigatorios. Lanca ArgumentException com mensagem fixa.
    /// </summary>
    public static void EnsureValidCardInput(PaymentMethod method, CreditCardInfo? card, CreditCardHolderInfo? holder,
        bool saveCard, bool useSavedCard)
    {
        if (method != PaymentMethod.CreditCard)
        {
            if (saveCard || useSavedCard)
                throw new ArgumentException(CreditCardOnlyMessage);
            return;
        }

        if (useSavedCard)
        {
            if (saveCard || card != null || holder != null)
                throw new ArgumentException(SavedCardWithCardDataMessage);
            return;
        }

        if (card == null || holder == null)
            throw new ArgumentException(TokenCheckoutService.CardRequiredMessage);
    }

    /// <summary>
    /// Cartao da cobranca no cartao de credito. O cliente do Asaas e o user.GatewayCustomerId atual (o chamador ja
    /// passou pelo PaymentCustomerService.EnsureCustomerAsync).
    /// - useSavedCard: o token decifrado. Sem cartao salvo, ou com o cartao de outro cliente (que e apagado), lanca
    ///   SavedCardUnavailableException;
    /// - saveCard: tokeniza o cartao e cobra com o token; se a tokenizacao falhar, segue com o cartao aberto e
    ///   CardSaved = false;
    /// - sem os dois: o cartao aberto, como na feature 032.
    /// </summary>
    public Task<CardCharge> PrepareAsync(User user, CreditCardInfo? card, CreditCardHolderInfo? holder, bool saveCard,
        bool useSavedCard, string? remoteIp, CancellationToken cancellationToken = default) =>
        PrepareCoreAsync(user, user.GatewayCustomerId, subscriptionCustomer: false, card, holder, saveCard, useSavedCard, remoteIp,
            cancellationToken);

    /// <summary>
    /// Cartao da troca do cartao de uma assinatura (research R10). O token so vale com o cliente do Asaas que o gerou,
    /// e a assinatura pode ser de um cliente anterior do usuario (CPF/CNPJ trocado depois de assinar):
    /// - useSavedCard: o cartao salvo precisa ser do cliente da assinatura; senao, SavedCardUnavailableException com
    ///   "outro cadastro de pagador" e o cartao NAO e apagado (continua valido para o cliente atual);
    /// - saveCard: tokeniza com o cliente da assinatura; o CommitAsync so grava se ele for o user.GatewayCustomerId atual
    ///   (senao, troca o cartao e responde CardSaved = false). Sem cliente atual, a mesma regra: nao grava.
    /// </summary>
    public Task<CardCharge> PrepareForSubscriptionAsync(User user, string subscriptionCustomerId, CreditCardInfo? card,
        CreditCardHolderInfo? holder, bool saveCard, bool useSavedCard, string? remoteIp, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(subscriptionCustomerId))
            throw new ArgumentException("Cliente da assinatura obrigatorio.", nameof(subscriptionCustomerId));
        return PrepareCoreAsync(user, subscriptionCustomerId, subscriptionCustomer: true, card, holder, saveCard, useSavedCard,
            remoteIp, cancellationToken);
    }

    private async Task<CardCharge> PrepareCoreAsync(User user, string? customerId, bool subscriptionCustomer, CreditCardInfo? card,
        CreditCardHolderInfo? holder, bool saveCard, bool useSavedCard, string? remoteIp, CancellationToken cancellationToken)
    {
        if (useSavedCard)
        {
            var saved = await _cards.GetByUserAsync(user.UserId);
            if (saved == null)
                throw new SavedCardUnavailableException();

            if (subscriptionCustomer && !string.Equals(saved.GatewayCustomerId, customerId, StringComparison.Ordinal))
            {
                // R10: o cartao salvo e de outro cliente que nao o da assinatura. Continua salvo (vale para o cliente atual).
                _logger.LogInformation("Cartao salvo do usuario {UserId} e de outro cliente do Asaas que nao o da assinatura; mantido.",
                    user.UserId);
                throw new SavedCardUnavailableException(SavedCardOtherCustomerMessage);
            }

            if (string.IsNullOrWhiteSpace(customerId) || !string.Equals(saved.GatewayCustomerId, customerId, StringComparison.Ordinal))
            {
                // O token pertence ao cliente que o gerou (research R3): com outro cliente, nao serve mais.
                await _cards.DeleteByUserAsync(user.UserId);
                _logger.LogWarning("Cartao salvo do usuario {UserId} ligado a outro cliente do Asaas; removido.", user.UserId);
                throw new SavedCardUnavailableException();
            }

            string token;
            try
            {
                token = _protector.Unprotect(saved.TokenEncrypted);
            }
            catch (Exception ex)
            {
                await _cards.DeleteByUserAsync(user.UserId);
                _logger.LogWarning("Cartao salvo do usuario {UserId} ilegivel ({Error}); removido.", user.UserId, ex.GetType().Name);
                throw new SavedCardUnavailableException();
            }

            return new CardCharge(customerId!, saveRequested: false, usesSavedCard: true)
            {
                Token = token,
                Brand = saved.Brand,
                Last4 = saved.Last4
            };
        }

        if (card == null || holder == null)
            throw new ArgumentException(TokenCheckoutService.CardRequiredMessage);

        var charge = new CardCharge(customerId ?? string.Empty, saveCard, usesSavedCard: false)
        {
            OpenCard = PaymentCardRules.ToAsaas(card),
            OpenHolder = PaymentCardRules.ToAsaas(holder),
            TypedLast4 = PaymentApplyService.Last4(card.Number),
            // R10: o token so e gravado se for do cliente atual do usuario (na troca do cartao, o da assinatura pode ser outro).
            Storable = !string.IsNullOrWhiteSpace(customerId)
                && string.Equals(customerId, user.GatewayCustomerId, StringComparison.Ordinal)
        };
        if (!saveCard)
            return charge;

        if (string.IsNullOrWhiteSpace(customerId) || string.IsNullOrWhiteSpace(remoteIp))
        {
            charge.CardSaved = false;
            return charge;
        }

        var request = new AsaasTokenizeRequest
        {
            Customer = customerId,
            CreditCard = charge.OpenCard,
            CreditCardHolderInfo = charge.OpenHolder,
            RemoteIp = remoteIp
        };
        AsaasTokenizeResult result;
        try
        {
            result = await _asaas.TokenizeCreditCardAsync(request, cancellationToken);
        }
        catch (AsaasException ex)
        {
            // Ex.: 403/invalid_action com a tokenizacao nao habilitada na conta (research R9). A compra segue.
            _logger.LogWarning("Tokenizacao do cartao do usuario {UserId} falhou: HTTP {Status}, codigos {Codes}; a compra segue sem salvar.",
                user.UserId, (int?)ex.StatusCode, string.Join(",", ex.ErrorCodes));
            charge.CardSaved = false;
            return charge;
        }
        finally
        {
            request.CreditCard = null;
            request.CreditCardHolderInfo = null;
        }

        if (string.IsNullOrWhiteSpace(result.CreditCardToken))
        {
            _logger.LogWarning("Tokenizacao do cartao do usuario {UserId} sem token; a compra segue sem salvar.", user.UserId);
            charge.CardSaved = false;
            return charge;
        }

        charge.Token = result.CreditCardToken.Trim();
        charge.Brand = NormalizeBrand(result.CreditCardBrand);
        charge.Last4 = PaymentApplyService.Last4(result.CreditCardNumber) ?? charge.TypedLast4;
        return charge;
    }

    /// <summary>
    /// Fecha o cartao da cobranca (research R10). Com saveCard e a cobranca aceita pelo Asaas (aprovada ou pendente, ex.:
    /// AWAITING_RISK_ANALYSIS ou a primeira cobranca da assinatura ainda nao gerada) ou a troca do cartao feita, grava
    /// ou substitui o cartao salvo e marca CardSaved = true. So a recusa imediata (accepted = false) nao grava. O token
    /// de outro cliente que nao o atual do usuario (troca do cartao de uma assinatura antiga) tambem nao e gravado.
    /// <paramref name="savedAt"/> vira o updated_at do cartao: numa compra, o created_at dela, que e o que o
    /// ForgetSavedByPurchaseAsync compara depois. Nunca lanca: uma falha ao gravar vira CardSaved = false (a compra ja
    /// foi feita). Depois disso o token sai da memoria.
    /// </summary>
    public async Task CommitAsync(long userId, CardCharge charge, bool accepted, DateTime savedAt)
    {
        try
        {
            if (!charge.SaveRequested || charge.UsesSavedCard || charge.CardSaved == false)
                return;

            if (!accepted || !charge.Storable || string.IsNullOrWhiteSpace(charge.Token) || string.IsNullOrWhiteSpace(charge.CustomerId))
            {
                charge.CardSaved = false;
                return;
            }

            try
            {
                await _cards.UpsertAsync(new UserSavedCard
                {
                    UserId = userId,
                    GatewayCustomerId = charge.CustomerId,
                    TokenEncrypted = _protector.Protect(charge.Token),
                    Brand = charge.Brand ?? string.Empty,
                    Last4 = charge.Last4 ?? string.Empty,
                    CreatedAt = savedAt,
                    UpdatedAt = savedAt
                });
                charge.CardSaved = true;
                _logger.LogInformation("Cartao {Brand} salvo para o usuario {UserId}.", charge.Brand, userId);
            }
            catch (Exception ex)
            {
                _logger.LogError("Cartao do usuario {UserId} nao foi salvo: {Error}.", userId, ex.GetType().Name);
                charge.CardSaved = false;
            }
        }
        finally
        {
            charge.Clear();
        }
    }

    /// <summary>
    /// A compra que salvou o cartao (saved_card_on_purchase) fechou sem pagamento: recusada, reprovada na analise de
    /// risco, cancelada ou vencida antes de paga (research R10). Apaga o cartao salvo do comprador se ele ainda for o
    /// que essa compra salvou. Criterio (os dois precisam valer):
    /// 1. updated_at do cartao &lt;= created_at da compra. O CommitAsync grava o cartao com updated_at = created_at da
    ///    compra que o salvou; qualquer substituicao depois (outra compra, criada depois, ou a troca do cartao da
    ///    assinatura, gravada com o relogio) deixa o updated_at maior, e o cartao novo nao e apagado. O DELETE e
    ///    condicional no banco (DeleteByUserIfNotUpdatedAfterAsync), sem janela entre conferir e apagar;
    /// 2. o final (e a bandeira, quando as duas pontas a tem) igual ao gravado na compra: protege de duas compras
    ///    simultaneas do mesmo usuario em agentes diferentes que gravem o cartao fora de ordem.
    /// Nunca lanca; devolve true se apagou.
    /// </summary>
    public async Task<bool> ForgetSavedByPurchaseAsync(AgentPurchase purchase)
    {
        if (!purchase.SavedCardOnPurchase || purchase.UserId is not { } userId)
            return false;

        try
        {
            var card = await _cards.GetByUserAsync(userId);
            if (card == null)
                return false;

            if (!IsCardSavedBy(card, purchase))
            {
                _logger.LogInformation("Compra {PurchaseId} fechou sem pagamento, mas o cartao salvo do usuario {UserId} ja foi trocado; mantido.",
                    purchase.AgentPurchaseId, userId);
                return false;
            }

            var deleted = await _cards.DeleteByUserIfNotUpdatedAfterAsync(userId, purchase.CreatedAt);
            if (deleted)
                _logger.LogInformation("Cartao salvo do usuario {UserId} removido: a compra {PurchaseId} que o salvou fechou sem pagamento ({Status}).",
                    userId, purchase.AgentPurchaseId, purchase.PaymentStatus.ToKey());
            return deleted;
        }
        catch (Exception ex)
        {
            _logger.LogError("Cartao salvo do usuario {UserId} nao removido depois da compra {PurchaseId}: {Error}.",
                userId, purchase.AgentPurchaseId, ex.GetType().Name);
            return false;
        }
    }

    /// <summary>Criterio do ForgetSavedByPurchaseAsync (research R10).</summary>
    internal static bool IsCardSavedBy(UserSavedCard card, AgentPurchase purchase)
    {
        if (card.UpdatedAt > purchase.CreatedAt)
            return false;
        if (!string.IsNullOrWhiteSpace(purchase.CardLast4) && !string.IsNullOrWhiteSpace(card.Last4)
            && !string.Equals(purchase.CardLast4, card.Last4, StringComparison.Ordinal))
            return false;
        if (!string.IsNullOrWhiteSpace(purchase.CardBrand) && !string.IsNullOrWhiteSpace(card.Brand)
            && !string.Equals(NormalizeBrand(purchase.CardBrand), card.Brand, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    /// <summary>Bandeira em maiusculas, ate 30 caracteres (ex.: MASTERCARD).</summary>
    internal static string NormalizeBrand(string? brand)
    {
        var value = (brand ?? string.Empty).Trim().ToUpperInvariant();
        return value.Length <= 30 ? value : value[..30];
    }

    /// <summary>Mensagem de cardSaved: nulo sem saveCard.</summary>
    public static string? MessageFor(bool? cardSaved) => cardSaved switch
    {
        true => CardSavedMessage,
        false => CardNotSavedMessage,
        _ => null
    };
}

/// <summary>
/// Cartao de uma cobranca (feature 034): o token (do cartao salvo ou de uma tokenizacao nova) ou o cartao aberto.
/// Vive so na requisicao; ToString() nunca mostra o cartao nem o token.
/// </summary>
public sealed class CardCharge
{
    public CardCharge(string customerId, bool saveRequested, bool usesSavedCard)
    {
        CustomerId = customerId;
        SaveRequested = saveRequested;
        UsesSavedCard = usesSavedCard;
    }

    /// <summary>Cliente do Asaas a que o token pertence.</summary>
    public string CustomerId { get; }

    /// <summary>O usuario marcou "Salvar este cartao".</summary>
    public bool SaveRequested { get; }

    /// <summary>Cobranca com o cartao salvo da conta.</summary>
    public bool UsesSavedCard { get; }

    /// <summary>
    /// O token novo pode ser gravado: e do cliente atual do usuario (research R10). Falso na troca do cartao de uma
    /// assinatura de outro cliente.
    /// </summary>
    internal bool Storable { get; init; } = true;

    /// <summary>Nulo sem saveCard; true salvo; false nao foi possivel salvar.</summary>
    public bool? CardSaved { get; internal set; }

    public string? CardSavedMessage => SavedCardService.MessageFor(CardSaved);

    /// <summary>Bandeira e final do token (cartao salvo ou tokenizacao).</summary>
    public string? Brand { get; internal set; }
    public string? Last4 { get; internal set; }

    internal string? Token { get; set; }
    internal AsaasCreditCardInfo? OpenCard { get; set; }
    internal AsaasCreditCardHolderInfo? OpenHolder { get; set; }
    internal string? TypedLast4 { get; set; }

    /// <summary>A cobranca vai com o token (nao com o cartao aberto).</summary>
    public bool UsesToken => !string.IsNullOrWhiteSpace(Token);

    /// <summary>Final conhecido: o do token ou o digitado.</summary>
    public string? KnownLast4 => Last4 ?? TypedLast4;

    /// <summary>
    /// O token de uma tokenizacao nova nao serve (ex.: o cliente do Asaas foi recriado): volta ao cartao aberto e
    /// CardSaved = false. Devolve false quando nao ha cartao aberto (cartao salvo).
    /// </summary>
    public bool FallBackToOpenCard()
    {
        if (OpenCard == null || OpenHolder == null)
            return false;
        Token = null;
        if (SaveRequested)
            CardSaved = false;
        return true;
    }

    public void ApplyTo(AsaasPaymentRequest request)
    {
        request.CreditCardToken = UsesToken ? Token : null;
        request.CreditCard = UsesToken ? null : OpenCard;
        request.CreditCardHolderInfo = UsesToken ? null : OpenHolder;
    }

    public void ApplyTo(AsaasSubscriptionRequest request)
    {
        request.CreditCardToken = UsesToken ? Token : null;
        request.CreditCard = UsesToken ? null : OpenCard;
        request.CreditCardHolderInfo = UsesToken ? null : OpenHolder;
    }

    public void ApplyTo(AsaasSubscriptionCreditCardRequest request)
    {
        request.CreditCardToken = UsesToken ? Token : null;
        request.CreditCard = UsesToken ? null : OpenCard;
        request.CreditCardHolderInfo = UsesToken ? null : OpenHolder;
    }

    /// <summary>Tira o cartao aberto da memoria (o token fica ate o CommitAsync).</summary>
    public void ClearOpenCard()
    {
        OpenCard = null;
        OpenHolder = null;
    }

    /// <summary>Tira o cartao e o token da memoria.</summary>
    public void Clear()
    {
        ClearOpenCard();
        Token = null;
    }

    public override string ToString() => $"CardCharge(savedCard={UsesSavedCard}, saveCard={SaveRequested}, token={AsaasTokenMask.Mask(Token)})";
}
