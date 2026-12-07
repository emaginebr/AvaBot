namespace AvaBot.Application.Services.Email;

/// <summary>
/// Um email para um destinatario (FR-017). Os campos vao crus: quem codifica e o renderizador.
/// UserId serve so para o log.
/// </summary>
public record EmailMessage(
    EmailTemplate Template,
    string ToEmail,
    string? ToName,
    IReadOnlyDictionary<string, string> Fields,
    long? UserId = null);

/// <summary>Resultado de um envio. A API expoe como emailStatus: "sent", "disabled" ou "failed".</summary>
public enum EmailSendOutcome
{
    Sent,
    Disabled,
    Failed
}

public static class EmailSendOutcomeExtensions
{
    public static string ToApiValue(this EmailSendOutcome outcome) => outcome switch
    {
        EmailSendOutcome.Sent => "sent",
        EmailSendOutcome.Disabled => "disabled",
        _ => "failed"
    };
}
