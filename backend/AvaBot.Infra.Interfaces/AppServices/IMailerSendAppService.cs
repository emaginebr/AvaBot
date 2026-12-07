using AvaBot.DTO.MailerSend;

namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>Cliente da API REST v1 da MailerSend (skill dotnet-mailersend), so envio simples.</summary>
public interface IMailerSendAppService
{
    /// <summary>Envia um email. Lanca MailerSendException em qualquer falha (nunca devolve "false").</summary>
    Task<MailerSendResult> SendAsync(MailerSendEmailInfo email, CancellationToken cancellationToken = default);
}
