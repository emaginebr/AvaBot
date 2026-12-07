using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AutoMapper;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Email;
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

    public AgentService(
        IAgentRepository<Agent> repository,
        ISecretProtector secretProtector,
        IMapper mapper,
        IEmailNotificationService emails,
        IOptions<AvaBotModelsSettings> avabotModels)
    {
        _repository = repository;
        _secretProtector = secretProtector;
        _mapper = mapper;
        _emails = emails;
        _avabotModels = avabotModels.Value;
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
        await ValidateTelegramBotTokenAsync(info.TelegramBotToken);

        var agent = _mapper.Map<Agent>(info);
        agent.Status = 1;
        agent.OwnerUserId = userId;
        agent.Slug = await GenerateUniqueSlugAsync(info.Name);

        if (!string.IsNullOrEmpty(info.TelegramBotToken))
            agent.TelegramWebhookSecret = TelegramService.GenerateWebhookSecret();

        // Feature 027: todo agente novo nasce nos modelos da AvaBot com o prompt padrao (FR-003/FR-004).
        agent.AiMode = AiMode.AvaBot;
        agent.SystemPrompt = string.IsNullOrWhiteSpace(systemPrompt) ? DefaultPrompt : systemPrompt.Trim();
        agent.ChatModel = string.Empty;

        return await _repository.CreateAsync(agent);
    }

    public async Task<Agent?> UpdateAsync(long id, AgentInsertInfo info, long userId)
    {
        var agent = await _repository.GetByIdAsync(id, userId);
        if (agent == null) return null;

        await ValidateTelegramBotTokenAsync(info.TelegramBotToken, id);

        var oldName = agent.Name;
        var hadToken = !string.IsNullOrEmpty(agent.TelegramBotToken);
        _mapper.Map(info, agent);

        if (!string.Equals(oldName, info.Name, StringComparison.Ordinal))
            agent.Slug = await GenerateUniqueSlugAsync(info.Name, id);

        if (!string.IsNullOrEmpty(info.TelegramBotToken) && !hadToken)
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
