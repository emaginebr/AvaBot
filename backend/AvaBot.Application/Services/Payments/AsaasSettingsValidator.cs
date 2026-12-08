using Microsoft.Extensions.Options;
using AvaBot.DTO.Settings;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Validacao da secao Asaas na subida (feature 032, research R2): sem chave, o pagamento fica desligado e a API
/// sobe; com chave, ela tem de bater com o ambiente, o WebhookToken e obrigatorio e a URL e HTTPS. As mensagens
/// nunca trazem a chave.
/// </summary>
public class AsaasSettingsValidator : IValidateOptions<AsaasSettings>
{
    public ValidateOptionsResult Validate(string? name, AsaasSettings options)
    {
        if (!options.IsConfigured)
            return ValidateOptionsResult.Success;

        var errors = options.Validate();
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
