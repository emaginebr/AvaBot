using System.Text.Json.Serialization;

namespace AvaBot.DTO.MailerSend;

// Feature 025: so o envio simples (POST email). Bulk, templates do painel, anexos e agendamento
// ficam de fora, porque nenhum email do AvaBot precisa deles.

public class MailerSendRecipientInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }
}

public class MailerSendEmailInfo
{
    [JsonPropertyName("from")]
    public MailerSendRecipientInfo? From { get; set; }

    [JsonPropertyName("to")]
    public List<MailerSendRecipientInfo> To { get; set; } = new();

    [JsonPropertyName("reply_to")]
    public MailerSendRecipientInfo? ReplyTo { get; set; }

    [JsonPropertyName("subject")]
    public string? Subject { get; set; }

    [JsonPropertyName("html")]
    public string? Html { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }
}

/// <summary>Resultado de um envio aceito (202).</summary>
public class MailerSendResult
{
    public string? MessageId { get; set; }
    public bool Paused { get; set; }
    public List<string> SuppressedRecipients { get; set; } = new();
    /// <summary>ALL_SUPPRESSED: nada foi enviado.</summary>
    public bool AllSuppressed { get; set; }
    public int? QuotaRemaining { get; set; }
}

public class MailerSendErrorInfo
{
    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("errors")]
    public Dictionary<string, List<string>>? Errors { get; set; }
}

public class MailerSendWarningResponse
{
    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("warnings")]
    public List<MailerSendWarningInfo>? Warnings { get; set; }
}

public class MailerSendWarningInfo
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("warning")]
    public string? Warning { get; set; }

    [JsonPropertyName("recipients")]
    public List<MailerSendSuppressedRecipientInfo>? Recipients { get; set; }
}

public class MailerSendSuppressedRecipientInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("reasons")]
    public List<string>? Reasons { get; set; }
}
