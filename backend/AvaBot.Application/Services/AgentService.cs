using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AutoMapper;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO.Settings;
using Microsoft.Extensions.Options;
using AvaBot.DTO;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services;

public class AgentService
{
    private readonly IAgentRepository<Agent> _repository;
    private readonly ISecretProtector _secretProtector;
    private readonly IMapper _mapper;
    private readonly IEmailNotificationService _emails;
    private readonly AvaBotModelsSettings _avabotModels;
    private readonly IAgentPlanPolicy _planPolicy;
    private readonly IAgentPlanChangeRepository<AgentPlanChange> _planChanges;

    public AgentService(
        IAgentRepository<Agent> repository,
        ISecretProtector secretProtector,
        IMapper mapper,
        IEmailNotificationService emails,
        IOptions<AvaBotModelsSettings> avabotModels,
        IAgentPlanPolicy planPolicy,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges)
    {
        _repository = repository;
        _secretProtector = secretProtector;
        _mapper = mapper;
        _emails = emails;
        _avabotModels = avabotModels.Value;
        _planPolicy = planPolicy;
        _planChanges = planChanges;
    }

    // Painel: tudo filtrado pelos agentes de que o usuario do token e membro (features 016 e 023).
    public async Task<List<Agent>> GetAllAsync(long userId)
    {
        return await _repository.GetAllByMemberAsync(userId);
    }

    /// <summary>Agente de que o usuario e membro (feature 023); de outro usuario responde null.</summary>
    public async Task<Agent?> GetAccessibleByIdAsync(long id, long userId)
    {
        return await _repository.GetByIdAsync(id, userId);
    }

    public async Task<Agent?> GetAccessibleBySlugAsync(string slug, long userId)
    {
        return await _repository.GetBySlugAsync(slug, userId);
    }

    // Publico/interno (chat, widget, webhooks, ChatService): sem dono.
    public async Task<Agent?> GetBySlugAsync(string slug)
    {
        return await _repository.GetBySlugAsync(slug);
    }

    public async Task<Agent?> GetByIdAsync(long id)
    {
        return await _repository.GetByIdAsync(id);
    }

    private string DefaultPrompt => DefaultSystemPrompt.Resolve(_avabotModels.DefaultSystemPrompt);

    /// <param name="systemPrompt">So o MCP informa; vazio usa o prompt padrao.</param>
    public async Task<Agent> CreateAsync(AgentInsertInfo info, long userId, string? systemPrompt = null)
    {
        // Feature 028: plano e ciclo obrigatorios; so planos ativos (FR-005, FR-004).
        var plan = _planPolicy.Catalog.Find(info.PlanKey);
        if (plan == null || !plan.Active)
            throw new InvalidOperationException(AgentPlanService.PlanRequiredMessage);
        var cycle = PlanEnumNames.ParseBillingCycle(info.BillingCycle)
            ?? throw new InvalidOperationException(AgentPlanService.BillingCycleRequiredMessage);

        // Sem Telegram no plano, os campos do bot nao sao aceitos (research R3).
        if (!plan.Telegram && (!string.IsNullOrWhiteSpace(info.TelegramBotToken) || !string.IsNullOrWhiteSpace(info.TelegramBotName)))
            throw new PlanFeatureUnavailableException(PlanFeature.Telegram, plan, _planPolicy.Catalog.MinimumPlanFor(PlanFeature.Telegram));

        await ValidateTelegramBotTokenAsync(info.TelegramBotToken);

        var agent = _mapper.Map<Agent>(info);
        agent.TelegramBotToken = string.IsNullOrWhiteSpace(info.TelegramBotToken) ? null : info.TelegramBotToken.Trim();
        agent.Status = 1;
        agent.OwnerUserId = userId;
        // Feature 039: aparencia do widget, se veio preenchida (senao fica o padrao); sem regra de plano.
        AgentWidgetAppearance.Apply(agent, info);

        // No Gratuito o agente sempre se chama "Ava"; o nome enviado e ignorado (FR-006, research R5).
        if (!plan.CustomBranding)
            agent.Name = PlanKeys.DefaultAgentName;
        agent.Slug = await GenerateUniqueSlugAsync(agent.Name);

        // Feature 032 (R10, T043): nada pago sem pagamento. Um plano pago pedido vira Gratuito, e o painel abre a
        // assinatura do plano escolhido (RequiresPaymentFor). O nome e os campos ja validados pelo plano pedido ficam
        // guardados, como num downgrade, e voltam com a assinatura.
        var stored = IsPaid(plan) ? _planPolicy.Get(PlanKeys.Free) : plan;

        var now = DateTime.UtcNow;
        agent.PlanKey = stored.Key;
        agent.BillingCycle = cycle;
        agent.PlanStartedAt = now;
        agent.PlanRenewsAt = Agent.RenewalFor(now, cycle);

        if (!string.IsNullOrEmpty(info.TelegramBotToken))
            agent.TelegramWebhookSecret = TelegramService.GenerateWebhookSecret();

        // Feature 027: todo agente novo nasce nos modelos da AvaBot com o prompt padrao (FR-003/FR-004).
        agent.AiMode = AiMode.AvaBot;
        agent.SystemPrompt = string.IsNullOrWhiteSpace(systemPrompt) ? DefaultPrompt : systemPrompt.Trim();
        agent.ChatModel = string.Empty;

        var created = await _repository.CreateAsync(agent);

        await _planChanges.AddAsync(new AgentPlanChange
        {
            AgentId = created.AgentId,
            FromPlanKey = null,
            ToPlanKey = stored.Key,
            BillingCycle = cycle,
            ChangedByUserId = userId,
            Reason = PlanChangeReason.Created,
            CreatedAt = now
        });

        return created;
    }

    /// <summary>
    /// Feature 032 (R10): o plano pago pedido na criacao, que ainda precisa ser assinado (campo requiresPayment da
    /// resposta). Nulo para o Gratuito ou um pedido invalido.
    /// </summary>
    public RequiresPaymentInfo? RequiresPaymentFor(AgentInsertInfo info)
    {
        var plan = _planPolicy.Catalog.Find(info.PlanKey);
        var cycle = PlanEnumNames.ParseBillingCycle(info.BillingCycle);
        if (plan == null || !plan.Active || cycle == null || !IsPaid(plan))
            return null;
        return new RequiresPaymentInfo { RequiresPayment = true, PlanKey = plan.Key, BillingCycle = cycle.Value.ToKey() };
    }

    private static bool IsPaid(PlanDefinition plan) => plan.Key != PlanKeys.Free && plan.MonthlyPrice > 0;

    public async Task<Agent?> UpdateAsync(long id, AgentInsertInfo info, long userId)
    {
        var agent = await _repository.GetByIdAsync(id, userId);
        if (agent == null) return null;

        // Feature 028: nome e campos do Telegram dependem do plano (research R3/R5).
        var keepName = EnsureNameAllowed(agent, info.Name);
        // O cliente nunca recebe o token: vazio mantem o salvo; so RemoveTelegramBotToken apaga.
        var newToken = !string.IsNullOrWhiteSpace(info.TelegramBotToken)
            ? info.TelegramBotToken.Trim()
            : info.RemoveTelegramBotToken ? null : agent.TelegramBotToken;
        EnsureTelegramFieldsAllowed(agent, info.TelegramBotName, newToken);

        await ValidateTelegramBotTokenAsync(newToken, id);

        var oldName = agent.Name;
        var hadToken = !string.IsNullOrEmpty(agent.TelegramBotToken);
        _mapper.Map(info, agent);
        agent.TelegramBotToken = newToken;
        // Feature 039: aparencia do widget; campo ausente mantem o valor atual. Sem regra de plano.
        AgentWidgetAppearance.Apply(agent, info);
        if (keepName)
            agent.Name = oldName;

        if (!string.Equals(oldName, agent.Name, StringComparison.Ordinal))
            agent.Slug = await GenerateUniqueSlugAsync(agent.Name, id);

        if (!string.IsNullOrEmpty(newToken) && !hadToken)
            agent.TelegramWebhookSecret = TelegramService.GenerateWebhookSecret();

        return await _repository.UpdateAsync(agent);
    }

    /// <summary>
    /// Atualizacao parcial usada pelo MCP (feature 017): so nome, descricao, coleta e nome do bot (prompt e
    /// modelo ficam em atualizar_modelos_ia, feature 027);
    /// campo nulo mantem o valor. Nunca toca credenciais, tokens, Power BI, status ou dono.
    /// </summary>
    public async Task<Agent> UpdateProfileAsync(long id, AgentProfileUpdateInfo info, long userId)
    {
        var agent = await _repository.GetByIdAsync(id, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");

        if (info.Name != null)
        {
            if (string.IsNullOrWhiteSpace(info.Name))
                throw new ArgumentException("Nome e obrigatorio");
            if (info.Name.Trim().Length > 260)
                throw new ArgumentException("Nome deve ter no maximo 260 caracteres");
        }

        // Feature 028: no Gratuito o nome nao muda; Telegram so com o recurso no plano.
        if (info.Name != null && EnsureNameAllowed(agent, info.Name.Trim()))
            info.Name = null;
        if (info.TelegramBotName != null)
            EnsureTelegramFieldsAllowed(agent, info.TelegramBotName, agent.TelegramBotToken);

        if (info.Name != null && !string.Equals(agent.Name, info.Name.Trim(), StringComparison.Ordinal))
        {
            agent.Name = info.Name.Trim();
            agent.Slug = await GenerateUniqueSlugAsync(agent.Name, id);
        }

        if (info.Description != null) agent.Description = info.Description;
        if (info.CollectName.HasValue) agent.CollectName = info.CollectName.Value;
        if (info.CollectEmail.HasValue) agent.CollectEmail = info.CollectEmail.Value;
        if (info.CollectPhone.HasValue) agent.CollectPhone = info.CollectPhone.Value;
        if (info.TelegramBotName != null) agent.TelegramBotName = info.TelegramBotName;

        agent.UpdatedAt = DateTime.UtcNow;
        return await _repository.UpdateAsync(agent);
    }

    /// <summary>
    /// Suspende (active = false) ou reativa o agente (idempotente). So o dono (feature 023); para
    /// quem nao e membro responde como inexistente. A suspensao mantem dados e membros.
    /// </summary>
    public async Task<Agent> SetActiveAsync(long id, bool active, long userId)
    {
        var agent = await _repository.GetByIdAsync(id, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException();

        var status = active ? 1 : 0;
        if (agent.Status == status)
            return agent;

        agent.Status = status;
        agent.UpdatedAt = DateTime.UtcNow;
        var updated = await _repository.UpdateAsync(agent);

        // Feature 025: aviso a todos os membros, so quando o status muda de fato (FR-011). A
        // suspensao ja valeu; o email vai pela fila e nunca a desfaz.
        await _emails.NotifyAgentStatusChangedAsync(updated, userId, active, agent.UpdatedAt);
        return updated;
    }

    public Task<Agent> SuspendAsync(long id, long userId) => SetActiveAsync(id, false, userId);

    public Task<Agent> ReactivateAsync(long id, long userId) => SetActiveAsync(id, true, userId);

    /// <summary>
    /// Sem customBranding, o nome so pode ficar como esta (ou "Ava", o que o painel exibe): devolve true
    /// para manter o nome gravado. Qualquer outro nome lanca PlanFeatureUnavailableException.
    /// </summary>
    private bool EnsureNameAllowed(Agent agent, string? requestedName)
    {
        if (_planPolicy.Has(agent, PlanFeature.CustomBranding))
            return false;

        var name = requestedName?.Trim() ?? string.Empty;
        if (string.Equals(name, agent.Name, StringComparison.Ordinal)
            || string.Equals(name, PlanKeys.DefaultAgentName, StringComparison.Ordinal))
            return true;

        _planPolicy.Ensure(agent, PlanFeature.CustomBranding);
        return true;
    }

    /// <summary>Sem Telegram no plano, nome e token do bot so podem ficar como estao (contracts/api.md).</summary>
    private void EnsureTelegramFieldsAllowed(Agent agent, string? botName, string? botToken)
    {
        if (_planPolicy.Has(agent, PlanFeature.Telegram))
            return;

        static string Normalize(string? value) => value?.Trim() ?? string.Empty;
        if (Normalize(botName) != Normalize(agent.TelegramBotName) || Normalize(botToken) != Normalize(agent.TelegramBotToken))
            _planPolicy.Ensure(agent, PlanFeature.Telegram);
    }

    /// <summary>Nome exibido ao visitante (feature 028, research R5).</summary>
    public string EffectiveName(Agent agent) => _planPolicy.EffectiveName(agent);

    private async Task ValidateTelegramBotTokenAsync(string? token, long? excludeId = null)
    {
        if (string.IsNullOrEmpty(token)) return;

        var existing = await _repository.GetByTelegramBotTokenAsync(token, excludeId);
        if (existing != null)
            throw new InvalidOperationException("Este TelegramBotToken ja esta em uso por outro agente");
    }

    private async Task ValidateWhatsappTokenAsync(string? token, long? excludeId = null)
    {
        if (string.IsNullOrEmpty(token)) return;

        var existing = await _repository.GetByWhatsappTokenAsync(token, excludeId);
        if (existing != null)
            throw new InvalidOperationException("Este WhatsappToken ja esta em uso por outro agente");
    }

    public async Task<bool> SlugExistsAsync(string slug, long? excludeId = null)
    {
        return await _repository.SlugExistsAsync(slug, excludeId);
    }

    private async Task<string> GenerateUniqueSlugAsync(string name, long? excludeId = null)
    {
        var slug = Slugify(name);

        if (!await _repository.SlugExistsAsync(slug, excludeId))
            return slug;

        for (int i = 2; ; i++)
        {
            var candidate = $"{slug}-{i}";
            if (!await _repository.SlugExistsAsync(candidate, excludeId))
                return candidate;
        }
    }

    public static string Slugify(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();

        foreach (var c in normalized)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }

        var result = sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        result = Regex.Replace(result, @"[^a-z0-9\s-]", "");
        result = Regex.Replace(result, @"[\s-]+", "-");
        result = result.Trim('-');

        return string.IsNullOrEmpty(result) ? "agent" : result;
    }
}
