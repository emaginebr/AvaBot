namespace AvaBot.DTO.Settings;

/// <summary>
/// Configuracao da MailerSend (feature 025, skill dotnet-mailersend). Token vazio desliga o envio:
/// a API sobe normalmente e os emails sao registrados no log como "envio desligado".
/// </summary>
public class MailerSendSettings
{
    public const string SectionName = "MailerSend";
    public const string DEFAULT_API_URL = "https://api.mailersend.com/v1/";

    public string ApiToken { get; set; } = string.Empty;
    public string ApiUrl { get; set; } = DEFAULT_API_URL;
    /// <summary>Remetente, de um dominio verificado na MailerSend.</summary>
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
    /// <summary>Endereco de resposta (suporte). Vazio: sem reply_to.</summary>
    public string ReplyToEmail { get; set; } = string.Empty;
    /// <summary>Abaixo dos 30 s da skill: o convite espera o envio na propria requisicao.</summary>
    public int TimeoutSeconds { get; set; } = 10;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiToken);
}
