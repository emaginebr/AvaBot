---
name: dotnet-mailersend
description: "Integração de envio de email transacional com a MailerSend (https://mailersend.com) em .NET 8 pela API REST v1, conforme a documentação oficial (developers.mailersend.com): MailerSendSettings via IOptions, DTOs snake_case, IMailerSendAppService/MailerSendAppService com IHttpClientFactory, envio simples, templates, personalization, anexos, tracking, agendamento, bulk com consulta de status, tratamento de 202/401/403/422/429 (rate limit e cota diária) e testes. Use para enviar emails pela MailerSend num projeto .NET seguindo Clean Architecture."
allowed-tools: Read, Grep, Glob, Bash, Write, Edit, Task
user-invocable: true
---

# dotnet-mailersend — envio de email com MailerSend em .NET

A integração é feita **direto na API REST v1** da MailerSend: a página de SDKs oficiais
(`developers.mailersend.com`) só lista PHP, Node.js, Python, Go, Ruby e Java — **não há SDK oficial
para .NET**, e não use pacotes de comunidade.
Padrão baseado na implementação do Viralt (`MailerSendAppService`) e encaixado nas camadas da skill
`dotnet-architecture` (DTO → Infra.Interfaces → Infra → Application; o Domain só usa a interface).

## Entrada

Contexto opcional em `$ARGUMENTS` (ex.: "email de boas-vindas", "com template", "envio em massa").
Sem argumentos, implemente o envio transacional (seções 1–7) e use-o no caso pedido.

## 0. Antes de começar

1. Leia a solução (`{Project}.DTO`, `.Infra.Interfaces`, `.Infra`, `.Application`), o `Startup.cs` e
   como o projeto trata erros. Se já houver uma integração de email, **evolua-a** em vez de duplicar.
2. **Não** use o zTools (legado) para enviar email — nem `IMailClient`, nem a API do zTools.
3. No painel da MailerSend: domínio de envio **verificado** (senão `422` `#MS42207`) e um API token
   com permissão de *Email: Full access* (o token é por domínio e tem escopos; sem o escopo → `403`
   `#MS40301`). Em conta **não aprovada**, `to`, `cc` e `bcc` aceitam só **1** destinatário cada.

## 1. Referência rápida da API

Fonte: `https://developers.mailersend.com/api/v1/email.html` e `.../general.html`.

| Item | Valor |
|---|---|
| Base URL | `https://api.mailersend.com/v1/` |
| Auth | `Authorization: Bearer {token}` |
| Enviar | `POST email` → `202 Accepted`, header `x-message-id`, corpo vazio (`text/plain`) |
| Envio pausado | `202` com header `x-send-paused: true` |
| Destinatários suprimidos | `202` com JSON `{ message, warnings: [{ type, warning, recipients: [{ email, name, reasons }] }] }`: `SOME_SUPPRESSED` (enviado aos demais) ou `ALL_SUPPRESSED` (**nada** enviado, **sem** `x-message-id`) |
| Bulk | `POST bulk-email` (array de emails) → `202` `{ "message", "bulk_email_id" }`; status em `GET bulk-email/{id}` |
| Erros | `401` token inválido · `403` sem permissão/plano (`MS40301` escopo, `MS40302` API desligada, `MS40304` conta suspensa, `MS40305` IP fora da allowlist, `MS40306` plano sem bulk) · `422` validação `{ message, errors: { "campo": ["... #MS422xx"] } }` · `429` `{ message }` (`#MS42903` rate limit, `#MS42901` cota diária) · `408`/`5xx` instabilidade |
| Limites do envio | `to` 1–50 · `cc`/`bcc` até 10 (**1** cada em conta não aprovada) · `name` sem `<`/`>` · `subject` ≤ 998 · `html`/`text` ≤ 2 MB · anexos ≤ 25 MB no total após decodificar o Base64 (10 MB com remetente em domínio trial) · `tags` ≤ 5, cada uma ≤ 191 caracteres · `send_at` entre agora e +72 h · `list_unsubscribe` ≤ 990 |
| Restrições de plano | `send_at`, `in_reply_to`, `references`: indisponíveis no plano Sandbox · `headers` e `list_unsubscribe`: só Professional/Enterprise (`MS42233`) · bulk: Hobby ou superior |
| Rate limit | `POST email` 120/min · `POST bulk-email` 10/min (até 60/min em planos maiores) · demais 60/min. No `429`: headers `retry-after` (s), `x-ratelimit-limit`, `x-ratelimit-remaining`, `x-ratelimit-reset` |
| Cota diária | Toda requisição conta; reset 00:00 UTC (Sandbox/trial 100 · Hobby 1.000 · Starter 100.000 · Professional/Enterprise 500.000). Headers `x-apiquota-remaining` e `x-apiquota-reset` em toda resposta |
| Bulk | Até 500 emails por requisição (5 no plano Sandbox), payload ≤ 50 MB |

Campos do JSON são **snake_case** (`reply_to`, `template_id`, `send_at`). Obrigatórios: `to`; `from`
e `subject` (exceto se o template tiver remetente/assunto padrão); e pelo menos um entre `text`, `html`
e `template_id`.

## 2. DTO — `{Project}.DTO`

### `Settings/MailerSendSettings.cs`

```csharp
namespace {Project}.DTO.Settings;

public class MailerSendSettings
{
    public const string DEFAULT_API_URL = "https://api.mailersend.com/v1/";

    public string ApiToken { get; set; } = string.Empty;
    public string ApiUrl { get; set; } = DEFAULT_API_URL;
    /// <summary>Remetente padrão (domínio verificado na MailerSend)</summary>
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}
```

### `MailerSend/MailerSendDtos.cs`

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;

namespace {Project}.DTO.MailerSend;

public class MailerSendRecipientInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }
}

public class MailerSendAttachmentInfo
{
    /// <summary>Conteúdo em Base64</summary>
    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;

    [JsonPropertyName("filename")]
    public string Filename { get; set; } = string.Empty;

    /// <summary>"attachment" (padrão) ou "inline" (com Id para &lt;img src="cid:..."&gt;)</summary>
    [JsonPropertyName("disposition")]
    public string? Disposition { get; set; }

    [JsonPropertyName("id")]
    public string? Id { get; set; }
}

public class MailerSendPersonalizationInfo
{
    /// <summary>Tem que estar também em To</summary>
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    /// <summary>Variáveis {{chave}} do subject/html/text/template (chaves sem ".")</summary>
    [JsonPropertyName("data")]
    public Dictionary<string, object> Data { get; set; } = new();
}

public class MailerSendEmailInfo
{
    [JsonPropertyName("from")]
    public MailerSendRecipientInfo? From { get; set; }

    [JsonPropertyName("to")]
    public List<MailerSendRecipientInfo> To { get; set; } = new();

    [JsonPropertyName("cc")]
    public List<MailerSendRecipientInfo>? Cc { get; set; }

    [JsonPropertyName("bcc")]
    public List<MailerSendRecipientInfo>? Bcc { get; set; }

    [JsonPropertyName("reply_to")]
    public MailerSendRecipientInfo? ReplyTo { get; set; }

    [JsonPropertyName("subject")]
    public string? Subject { get; set; }

    [JsonPropertyName("html")]
    public string? Html { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("template_id")]
    public string? TemplateId { get; set; }

    [JsonPropertyName("personalization")]
    public List<MailerSendPersonalizationInfo>? Personalization { get; set; }

    [JsonPropertyName("attachments")]
    public List<MailerSendAttachmentInfo>? Attachments { get; set; }

    [JsonPropertyName("tags")]
    public List<string>? Tags { get; set; }

    /// <summary>Agendamento (Unix timestamp), no máximo 72 h à frente</summary>
    [JsonPropertyName("send_at")]
    public long? SendAt { get; set; }

    /// <summary>Tradução do template: de, en, es, fr, it, lt, nl, pl, pt-BR (só com TemplateId)</summary>
    [JsonPropertyName("language")]
    public string? Language { get; set; }

    /// <summary>Threading: Message-ID do email respondido (≤ 998; indisponível no plano Sandbox)</summary>
    [JsonPropertyName("in_reply_to")]
    public string? InReplyTo { get; set; }

    [JsonPropertyName("references")]
    public List<string>? References { get; set; }

    /// <summary>Sobrescreve a configuração do domínio para o header Precedence: bulk</summary>
    [JsonPropertyName("precedence_bulk")]
    public bool? PrecedenceBulk { get; set; }

    [JsonPropertyName("settings")]
    public MailerSendTrackingSettings? Settings { get; set; }

    /// <summary>Headers customizados (Professional/Enterprise). Nome: letras, números, "-" e "_"</summary>
    [JsonPropertyName("headers")]
    public List<MailerSendHeaderInfo>? Headers { get; set; }

    /// <summary>List-Unsubscribe (RFC 8058, ≤ 990; Professional/Enterprise)</summary>
    [JsonPropertyName("list_unsubscribe")]
    public string? ListUnsubscribe { get; set; }
}

public class MailerSendTrackingSettings
{
    [JsonPropertyName("track_clicks")]
    public bool? TrackClicks { get; set; }

    [JsonPropertyName("track_opens")]
    public bool? TrackOpens { get; set; }

    [JsonPropertyName("track_content")]
    public bool? TrackContent { get; set; }
}

public class MailerSendHeaderInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;
}

/// <summary>Resultado de um envio aceito (202)</summary>
public class MailerSendResult
{
    /// <summary>x-message-id (nulo quando todos os destinatários foram suprimidos)</summary>
    public string? MessageId { get; set; }
    /// <summary>x-send-paused: o envio ficou pausado na conta</summary>
    public bool Paused { get; set; }
    /// <summary>Destinatários suprimidos (blocklist, bounce, spam...)</summary>
    public List<string> SuppressedRecipients { get; set; } = new();
    /// <summary>ALL_SUPPRESSED: nenhum destinatário recebeu</summary>
    public bool AllSuppressed { get; set; }
    /// <summary>x-apiquota-remaining: requisições restantes na cota diária</summary>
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

    /// <summary>Ex.: blocklisted, hard_bounced, spam_complaint, unsubscribed</summary>
    [JsonPropertyName("reasons")]
    public List<string>? Reasons { get; set; }
}

public class MailerSendBulkResponse
{
    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("bulk_email_id")]
    public string BulkEmailId { get; set; } = string.Empty;
}

/// <summary>GET bulk-email/{id} → { "data": { ... } }</summary>
public class MailerSendBulkStatusResponse
{
    [JsonPropertyName("data")]
    public MailerSendBulkStatusInfo? Data { get; set; }
}

public class MailerSendBulkStatusInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>queued, completed ou failed</summary>
    [JsonPropertyName("state")]
    public string State { get; set; } = string.Empty;

    [JsonPropertyName("total_recipients_count")]
    public int TotalRecipientsCount { get; set; }

    [JsonPropertyName("suppressed_recipients_count")]
    public int SuppressedRecipientsCount { get; set; }

    [JsonPropertyName("suppressed_recipients")]
    public JsonElement? SuppressedRecipients { get; set; }

    [JsonPropertyName("validation_errors_count")]
    public int ValidationErrorsCount { get; set; }

    /// <summary>Erros por objeto, indexados como "message.{posição}"</summary>
    [JsonPropertyName("validation_errors")]
    public JsonElement? ValidationErrors { get; set; }

    /// <summary>Ids das mensagens na ordem do array enviado (null se nada foi enviado)</summary>
    [JsonPropertyName("messages_id")]
    public List<string>? MessagesId { get; set; }

    [JsonPropertyName("created_at")]
    public DateTime? CreatedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTime? UpdatedAt { get; set; }
}
```

## 3. Infra.Interfaces — `AppServices/IMailerSendAppService.cs`

```csharp
using {Project}.DTO.MailerSend;

namespace {Project}.Infra.Interfaces.AppServices;

public interface IMailerSendAppService
{
    /// <summary>Envia um email. Lança MailerSendException em qualquer falha (nunca devolve "false").</summary>
    Task<MailerSendResult> SendAsync(MailerSendEmailInfo email, CancellationToken cancellationToken = default);

    /// <summary>Envio em massa (plano Hobby ou superior, até 500 emails). Devolve o bulk_email_id.</summary>
    Task<string> SendBulkAsync(IReadOnlyList<MailerSendEmailInfo> emails, CancellationToken cancellationToken = default);

    /// <summary>Status de um bulk (queued/completed/failed); null se o id não existir.</summary>
    Task<MailerSendBulkStatusInfo?> GetBulkStatusAsync(string bulkEmailId, CancellationToken cancellationToken = default);
}
```

E a exceção (em `{Project}.DTO` ou num projeto compartilhado de exceções, conforme o padrão do projeto):

```csharp
using System.Net;

public class MailerSendException : Exception
{
    public HttpStatusCode? StatusCode { get; }
    /// <summary>Segundos a esperar antes de tentar de novo (429)</summary>
    public int? RetryAfterSeconds { get; }
    public IReadOnlyDictionary<string, List<string>> Errors { get; }

    public MailerSendException(string message, HttpStatusCode? statusCode = null, int? retryAfterSeconds = null,
        IReadOnlyDictionary<string, List<string>>? errors = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        RetryAfterSeconds = retryAfterSeconds;
        Errors = errors ?? new Dictionary<string, List<string>>();
    }

    public bool IsTransient => StatusCode is null || StatusCode == (HttpStatusCode)429 || (int)StatusCode >= 500;
}
```

## 4. Infra — `AppServices/MailerSendAppService.cs`

```csharp
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using {Project}.DTO.MailerSend;
using {Project}.DTO.Settings;
using {Project}.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace {Project}.Infra.AppServices;

public class MailerSendAppService : IMailerSendAppService
{
    public const string HTTP_CLIENT_NAME = "MailerSend";
    public const int MAX_BULK_EMAILS = 500;

    private static readonly JsonSerializerOptions JSON_OPTIONS = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly MailerSendSettings _settings;
    private readonly ILogger<MailerSendAppService> _logger;

    public MailerSendAppService(IHttpClientFactory httpClientFactory, IOptions<MailerSendSettings> settings,
        ILogger<MailerSendAppService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<MailerSendResult> SendAsync(MailerSendEmailInfo email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        ApplyDefaultSender(email);

        using var response = await PostAsync("email", email, cancellationToken);

        var result = new MailerSendResult
        {
            MessageId = response.Headers.TryGetValues("x-message-id", out var ids) ? ids.FirstOrDefault() : null,
            Paused = response.Headers.TryGetValues("x-send-paused", out var paused)
                && string.Equals(paused.FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase),
            QuotaRemaining = ReadIntHeader(response, "x-apiquota-remaining")
        };

        // 202 com JSON = avisos de supressão (SOME_SUPPRESSED / ALL_SUPPRESSED)
        if (response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            var warning = await response.Content.ReadFromJsonAsync<MailerSendWarningResponse>(JSON_OPTIONS, cancellationToken);
            result.AllSuppressed = warning?.Warnings?.Any(w => w.Type == "ALL_SUPPRESSED") == true;
            result.SuppressedRecipients = warning?.Warnings?
                .SelectMany(w => w.Recipients ?? new())
                .Select(r => r.Email)
                .Distinct()
                .ToList() ?? new();
            if (result.SuppressedRecipients.Count > 0)
                _logger.LogWarning("MailerSend suprimiu {Count} destinatário(s) da mensagem {MessageId}",
                    result.SuppressedRecipients.Count, result.MessageId);
        }

        _logger.LogInformation("MailerSend aceitou a mensagem {MessageId} (pausada: {Paused}, cota restante: {Quota})",
            result.MessageId, result.Paused, result.QuotaRemaining);
        return result;
    }

    public async Task<string> SendBulkAsync(IReadOnlyList<MailerSendEmailInfo> emails, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(emails);
        if (emails.Count is 0 or > MAX_BULK_EMAILS)
            throw new ArgumentException($"Informe de 1 a {MAX_BULK_EMAILS} emails por requisição.", nameof(emails));
        foreach (var email in emails)
            ApplyDefaultSender(email);

        using var response = await PostAsync("bulk-email", emails, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<MailerSendBulkResponse>(JSON_OPTIONS, cancellationToken);
        return body?.BulkEmailId ?? throw new MailerSendException("MailerSend: resposta do bulk sem bulk_email_id.");
    }

    public async Task<MailerSendBulkStatusInfo?> GetBulkStatusAsync(string bulkEmailId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(bulkEmailId))
            throw new ArgumentException("Informe o bulk_email_id.", nameof(bulkEmailId));
        try
        {
            using var response = await SendRequestAsync(HttpMethod.Get, $"bulk-email/{Uri.EscapeDataString(bulkEmailId)}", null, cancellationToken);
            var body = await response.Content.ReadFromJsonAsync<MailerSendBulkStatusResponse>(JSON_OPTIONS, cancellationToken);
            return body?.Data;
        }
        catch (MailerSendException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private void ApplyDefaultSender(MailerSendEmailInfo email)
    {
        if (email.From == null && string.IsNullOrWhiteSpace(email.TemplateId))
            email.From = new MailerSendRecipientInfo { Email = _settings.FromEmail, Name = _settings.FromName };
    }

    private Task<HttpResponseMessage> PostAsync<T>(string path, T payload, CancellationToken cancellationToken)
        => SendRequestAsync(HttpMethod.Post, path, JsonContent.Create(payload, options: JSON_OPTIONS), cancellationToken);

    private async Task<HttpResponseMessage> SendRequestAsync(HttpMethod method, string path, HttpContent? content,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiToken))
            throw new MailerSendException("MailerSend__ApiToken não configurado.");

        var client = _httpClientFactory.CreateClient(HTTP_CLIENT_NAME);
        using var request = new HttpRequestMessage(method, path) { Content = content };
        // Token por requisição: nunca alterar DefaultRequestHeaders de um HttpClient compartilhado
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiToken.Trim());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new MailerSendException($"MailerSend indisponível: {ex.Message}", inner: ex);
        }

        if (response.IsSuccessStatusCode)
            return response;

        using (response)
            throw await BuildExceptionAsync(response, cancellationToken);
    }

    private static async Task<MailerSendException> BuildExceptionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = response.StatusCode;
        MailerSendErrorInfo? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync<MailerSendErrorInfo>(JSON_OPTIONS, cancellationToken);
        }
        catch (JsonException)
        {
            // corpo vazio ou não-JSON
        }

        return status switch
        {
            HttpStatusCode.Unauthorized => new MailerSendException(
                "MailerSend: token inválido (MailerSend__ApiToken).", status),
            HttpStatusCode.Forbidden => new MailerSendException(
                $"MailerSend: sem permissão para esta operação ({error?.Message ?? "verifique o token e o plano"}).", status),
            (HttpStatusCode)422 => new MailerSendException(
                $"MailerSend: {FormatValidation(error)}", status, errors: error?.Errors),
            // #MS42903 = rate limit por minuto (retry-after); #MS42901 = cota diária (só volta após 00:00 UTC)
            (HttpStatusCode)429 => new MailerSendException(
                $"MailerSend: {(error?.Message?.Contains("MS42901") == true ? "cota diária da API esgotada" : "limite de requisições por minuto atingido")} ({error?.Message}).",
                status,
                retryAfterSeconds: response.Headers.RetryAfter?.Delta is { } delta ? (int)delta.TotalSeconds : ReadIntHeader(response, "retry-after")),
            _ => new MailerSendException($"MailerSend: HTTP {(int)status} {error?.Message}".Trim(), status)
        };
    }

    private static int? ReadIntHeader(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) && int.TryParse(values.FirstOrDefault(), out var value)
            ? value
            : null;

    private static string FormatValidation(MailerSendErrorInfo? error)
    {
        if (error == null || string.IsNullOrWhiteSpace(error.Message))
            return "dados inválidos.";
        var details = error.Errors?.SelectMany(kv => kv.Value.Select(v => $"{kv.Key}: {v}")).ToList();
        return details is { Count: > 0 } ? $"{error.Message} ({string.Join("; ", details)})" : error.Message;
    }
}
```

## 5. Application — DI (`Startup.cs`)

```csharp
services.Configure<MailerSendSettings>(configuration.GetSection("MailerSend"));

services.AddHttpClient(MailerSendAppService.HTTP_CLIENT_NAME, (sp, client) =>
{
    var settings = sp.GetRequiredService<IOptions<MailerSendSettings>>().Value;
    var apiUrl = string.IsNullOrWhiteSpace(settings.ApiUrl) ? MailerSendSettings.DEFAULT_API_URL : settings.ApiUrl.Trim();
    client.BaseAddress = new Uri(apiUrl.EndsWith('/') ? apiUrl : apiUrl + "/");
    client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
});

services.AddScoped<IMailerSendAppService, MailerSendAppService>();
```

Token ausente **não** impede a API de subir (o envio é que falha com mensagem clara). Se o email for
essencial ao produto, valide `ApiToken` e `FromEmail` na subida, como a `dotnet-auth` faz com o secret.

## 6. Configuração

```json
"MailerSend": {
  "ApiToken": "",
  "ApiUrl": "https://api.mailersend.com/v1/",
  "FromEmail": "noreply@{dominio}",
  "FromName": "{Project}",
  "TimeoutSeconds": 30
}
```

| Variável | Obrigatória | Descrição |
|---|---|---|
| `MailerSend__ApiToken` | Sim | Token da MailerSend. Só em secrets/env, **nunca** no Git nem no código |
| `MailerSend__FromEmail` | Sim | Remetente de um domínio verificado |
| `MailerSend__FromName` | Não | Nome do remetente |
| `MailerSend__ApiUrl` / `MailerSend__TimeoutSeconds` | Não | Padrão: URL v1 e 30 s |

Ambientes por `dotnet-env`. No cluster (`k8s-deploy`): secret `<APP>_MAILERSEND_API_TOKEN` →
`MailerSend__ApiToken`; via SSH (`deploy-prod`): variável no `.env.prod.example`.

## 7. Uso no Domain

O Domain monta o conteúdo e chama a interface; nunca chama HTTP direto.

```csharp
public class WelcomeEmailService : IWelcomeEmailService
{
    private readonly IMailerSendAppService _mailerSend;

    public WelcomeEmailService(IMailerSendAppService mailerSend) => _mailerSend = mailerSend;

    public Task<MailerSendResult> SendAsync(string email, string name, CancellationToken cancellationToken = default)
    {
        var safeName = WebUtility.HtmlEncode(name);
        return _mailerSend.SendAsync(new MailerSendEmailInfo
        {
            To = new() { new MailerSendRecipientInfo { Email = email, Name = name } },
            Subject = "Bem-vindo!",
            Html = $"<p>Olá, {safeName}!</p>",
            Text = $"Olá, {name}!",
            Tags = new() { "welcome" }
        }, cancellationToken);
    }
}
```

- **Template da MailerSend:** `TemplateId` + `Personalization` (`{{name}}` no template); `Subject`/`From`
  podem vir do template; `Language` escolhe a tradução publicada (sem tradução, vai a base, sem erro).
- **Personalization:** só vale quando o array `personalization` é enviado; cada item tem o `email` de um
  destinatário que também está em `to`. Sintaxe Twig limitada: `{{nome}}`, `{{pedido.total}}`,
  `{% if %}`/`{% for %}` (só em `html`/`text`, não no `subject`) e filtros `escape`, `default`, `length`,
  `lower`, `upper`, `keys`. Nomes: letras, números e `_`, sem começar por número ou `_`, sensíveis a
  maiúsculas; chaves de `data` sem `.`.
- **Anexo inline:** `Disposition = "inline"` + `Id = "logo"` e `<img src="cid:logo">` no HTML.
- **Tracking:** `Settings = new() { TrackOpens = true, TrackClicks = true }` sobrescreve o domínio.
- **Agendamento:** `SendAt = DateTimeOffset.UtcNow.AddHours(2).ToUnixTimeSeconds()` (máx. +72 h; não
  disponível no plano Sandbox). A entrega é "a partir de", pode atrasar.
- **Dados do usuário no HTML:** sempre `WebUtility.HtmlEncode`.
- **Envio no meio de uma requisição:** decida se a falha do email desfaz a operação. Para emails não
  críticos (notificações), capture `MailerSendException`, registre e siga; para críticos (recuperação de
  senha), propague o erro.
- **Volume / retentativa:** `429` e `5xx` são transitórios (`IsTransient`): reenvie só em background
  (fila/worker), respeitando `RetryAfterSeconds`. Cota diária esgotada (`#MS42901`) só volta após
  00:00 UTC. **Nunca** reenvie um `422`.
- **Bulk:** os erros de cada email **não** voltam no `202`; consulte `GetBulkStatusAsync` até `state`
  ser `completed`/`failed` e leia `validation_errors` (`message.{posição}`) e `messages_id`.

## 8. Testes (via `qa-developer` / `dotnet-test`)

Use um `HttpMessageHandler` falso (modelo: `MailerSendAppServiceTests` do Viralt) e
`IHttpClientFactory` mockado retornando `new HttpClient(handler) { BaseAddress = ... }`.

- `202` → `MessageId` lido de `x-message-id`; `POST` em `{ApiUrl}email`; header `Bearer {token}`.
- `From` nulo → preenchido com `FromEmail`/`FromName`; JSON em snake_case (`reply_to`, `template_id`) e
  sem campos nulos.
- `202` com `warnings` → `SuppressedRecipients` preenchido; `ALL_SUPPRESSED` → `AllSuppressed` e
  `MessageId` nulo; `x-send-paused: true` → `Paused`; `x-apiquota-remaining` → `QuotaRemaining`.
- Bulk: 0 ou mais de 500 emails → `ArgumentException` sem chamar o handler; `GET bulk-email/{id}`
  desserializa `data` (state, `messages_id`); `404` → `null`.
- Token vazio → `MailerSendException` **sem** chamar o handler.
- `401` / `403` / `422` (mensagem e `Errors` com o campo) / `429` (`RetryAfterSeconds`; mensagem
  distingue `#MS42903` e `#MS42901`) / timeout.
- Integração real (opcional, ignorada sem `MailerSend__ApiToken` no ambiente) com domínio de teste.

## 9. Proibido

- Token ou remetente fixos no código (há um caso legado assim no Viralt: não copiar).
- `new HttpClient()` por envio ou alterar `DefaultRequestHeaders` de um cliente compartilhado.
- Devolver `false`/engolir erro silenciosamente: toda falha vira `MailerSendException`.
- Logar o token, o corpo do email ou dados pessoais além do necessário (use o `MessageId`).
- Usar o zTools (legado) para enviar email.
- Reenviar automaticamente um `422` ou fazer retentativa síncrona longa dentro de uma requisição HTTP.

## Checklist

- [ ] `MailerSendSettings` + seção `MailerSend` nos `appsettings*.json` (token vazio)
- [ ] DTOs com `[JsonPropertyName]` snake_case e nulos ignorados
- [ ] `IMailerSendAppService` em Infra.Interfaces; `MailerSendAppService` em Infra com `IHttpClientFactory`
- [ ] `AddHttpClient("MailerSend")` com `BaseAddress` e timeout; DI registrado
- [ ] Erros 401/403/422/429/timeout mapeados para `MailerSendException`
- [ ] `x-message-id`, `x-send-paused`, `x-apiquota-remaining` e avisos de supressão tratados
- [ ] Limites respeitados: 1 destinatário em conta não aprovada, tags ≤ 5, bulk ≤ 500, recursos por plano
- [ ] HTML com dados do usuário codificado
- [ ] `MailerSend__ApiToken` só em secrets (pipeline/cluster)
- [ ] Testes com handler falso
