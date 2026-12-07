using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AvaBot.DTO.MailerSend;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Envio simples pela API REST v1 da MailerSend (feature 025, skill dotnet-mailersend). Nunca loga
/// o token nem o corpo do email.
/// </summary>
public class MailerSendAppService : IMailerSendAppService
{
    public const string HTTP_CLIENT_NAME = "MailerSend";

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
        email.From ??= new MailerSendRecipientInfo { Email = _settings.FromEmail, Name = _settings.FromName };

        using var response = await SendRequestAsync(
            HttpMethod.Post, "email", JsonContent.Create(email, options: JSON_OPTIONS), cancellationToken);

        var result = new MailerSendResult
        {
            MessageId = response.Headers.TryGetValues("x-message-id", out var ids) ? ids.FirstOrDefault() : null,
            Paused = response.Headers.TryGetValues("x-send-paused", out var paused)
                && string.Equals(paused.FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase),
            QuotaRemaining = ReadIntHeader(response, "x-apiquota-remaining")
        };

        // 202 com JSON = avisos de supressao (SOME_SUPPRESSED / ALL_SUPPRESSED).
        if (response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            MailerSendWarningResponse? warning = null;
            try
            {
                warning = await response.Content.ReadFromJsonAsync<MailerSendWarningResponse>(JSON_OPTIONS, cancellationToken);
            }
            catch (JsonException)
            {
                // corpo inesperado: segue como aceito
            }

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

        return result;
    }

    private async Task<HttpResponseMessage> SendRequestAsync(HttpMethod method, string path, HttpContent? content,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiToken))
            throw new MailerSendException("MailerSend__ApiToken não configurado.", HttpStatusCode.Unauthorized);

        var client = _httpClientFactory.CreateClient(HTTP_CLIENT_NAME);
        using var request = new HttpRequestMessage(method, path) { Content = content };
        // Token por requisicao: nunca alterar DefaultRequestHeaders de um HttpClient compartilhado.
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiToken.Trim());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new MailerSendException($"MailerSend indisponível: {ex.GetType().Name}", inner: ex);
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
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // corpo vazio ou nao-JSON
        }

        return status switch
        {
            HttpStatusCode.Unauthorized => new MailerSendException(
                "MailerSend: token inválido (MailerSend__ApiToken).", status),
            HttpStatusCode.Forbidden => new MailerSendException(
                $"MailerSend: sem permissão para esta operação ({error?.Message ?? "verifique o token e o plano"}).", status),
            (HttpStatusCode)422 => new MailerSendException(
                $"MailerSend: {FormatValidation(error)}", status, errors: error?.Errors),
            // #MS42903 = limite por minuto (retry-after); #MS42901 = cota diaria (volta as 00:00 UTC).
            (HttpStatusCode)429 => new MailerSendException(
                $"MailerSend: {(error?.Message?.Contains("MS42901") == true ? "cota diária da API esgotada" : "limite de requisições por minuto atingido")}.",
                status,
                retryAfterSeconds: response.Headers.RetryAfter?.Delta is { } delta ? (int)delta.TotalSeconds : ReadIntHeader(response, "retry-after")),
            _ => new MailerSendException($"MailerSend: HTTP {(int)status} {error?.Message}".Trim(), status)
        };
    }

    private static int? ReadIntHeader(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) && int.TryParse(values.FirstOrDefault(), out var value)
            ? value
            : null;

    // So as mensagens de validacao (com o codigo #MS422xx); os valores enviados nao voltam no erro.
    private static string FormatValidation(MailerSendErrorInfo? error)
    {
        if (error == null || string.IsNullOrWhiteSpace(error.Message))
            return "dados inválidos.";
        var details = error.Errors?.SelectMany(kv => kv.Value.Select(v => $"{kv.Key}: {v}")).ToList();
        return details is { Count: > 0 } ? $"{error.Message} ({string.Join("; ", details)})" : error.Message;
    }
}
