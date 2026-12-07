using FluentValidation;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>
/// Regras sem estado da tela "Modelos de IA" (feature 027, contracts/api.md). As que dependem do agente
/// (modelo da lista, chave salva) ficam no AgentAiConfigService.
/// </summary>
public class AgentAiConfigUpdateInfoValidator : AbstractValidator<AgentAiConfigUpdateInfo>
{
    public const int SystemPromptMaxLength = 20_000;
    public const string SystemPromptMessage = "Informe o prompt de sistema (até 20.000 caracteres).";

    public AgentAiConfigUpdateInfoValidator()
    {
        RuleFor(x => x.SystemPrompt)
            .Must(p => !string.IsNullOrWhiteSpace(p) && p.Trim().Length <= SystemPromptMaxLength)
            .When(x => x.SystemPrompt != null)
            .WithMessage(SystemPromptMessage);

        RuleFor(x => x.Mode)
            .Must(m => AiProviderNames.ParseMode(m) != null)
            .When(x => x.Mode != null)
            .WithMessage("Escolha entre modelos da AvaBot e modelos próprios.");

        RuleFor(x => x.Provider)
            .Must(p => AiProviderNames.ParseProvider(p) != null)
            .When(x => AiProviderNames.ParseMode(x.Mode) == AiMode.Own)
            .WithMessage("Escolha o provedor.");

        RuleFor(x => x.ApiFormat)
            .Must(f => AiProviderNames.ParseFormat(f) != null)
            .When(x => AiProviderNames.ParseMode(x.Mode) == AiMode.Own && AiProviderNames.ParseProvider(x.Provider) == AiProvider.Qwen)
            .WithMessage("Escolha o tipo de URL do Qwen.");

        RuleFor(x => x.BaseUrl)
            .Must(BeHttpsUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.BaseUrl))
            .WithMessage("Informe uma URL https válida.");

        RuleFor(x => x.ApiKey)
            .MaximumLength(500).WithMessage("A chave de API deve ter no máximo 500 caracteres.");
    }

    private static bool BeHttpsUrl(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
