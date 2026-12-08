using FluentValidation;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>
/// Escolha de imagem pronta (feature 030, contracts/api.md): chave obrigatoria, de ate 40 caracteres. Se
/// ela existe e esta ativa no catalogo, quem confere e o AgentImageService (mesma mensagem).
/// </summary>
public class AgentImagePresetSelectInfoValidator : AbstractValidator<AgentImagePresetSelectInfo>
{
    public AgentImagePresetSelectInfoValidator()
    {
        RuleFor(x => x.Preset)
            .Must(p => !string.IsNullOrWhiteSpace(p) && p.Trim().Length <= AgentImagePresetCatalog.KeyMaxLength)
            .WithMessage(AgentImageService.PresetNotFoundMessage);
    }
}
