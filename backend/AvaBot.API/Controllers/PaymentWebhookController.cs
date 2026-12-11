using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;

namespace AvaBot.API.Controllers;

/// <summary>
/// Avisos do provedor de pagamentos (feature 032, T019, skill dotnet-asaas secao 7; feature 038: endereco neutro
/// webhooks/payments, sem a rota antiga). Anonimo (o provedor nao tem o JWT): a credencial e o header definido pelo
/// provedor (TokenHeader), comparado em tempo constante; sem ele ou errado, 401 sem ler o corpo. Depois de
/// autenticado, sempre 200 (respostas nao-2xx pausam a fila de avisos). O corpo nunca e logado.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("webhooks/payments")]
public class PaymentWebhookController : ControllerBase
{
    public const string TokenHeader = "asaas-access-token";
    private const int MaxBodyBytes = 256 * 1024;

    private static readonly JsonSerializerOptions JSON_OPTIONS = new() { PropertyNameCaseInsensitive = true };

    private readonly PaymentWebhookService _webhookService;
    private readonly AsaasSettings _settings;
    private readonly ILogger<PaymentWebhookController> _logger;

    public PaymentWebhookController(PaymentWebhookService webhookService, IOptions<AsaasSettings> settings,
        ILogger<PaymentWebhookController> logger)
    {
        _webhookService = webhookService;
        _settings = settings.Value;
        _logger = logger;
    }

    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        if (!IsAuthentic(Request.Headers[TokenHeader].ToString()))
            return Unauthorized();

        // O corpo so e lido depois do token (sem model binding antes da autenticacao).
        AsaasWebhookEvent? evt = null;
        try
        {
            evt = await JsonSerializer.DeserializeAsync<AsaasWebhookEvent>(Request.Body, JSON_OPTIONS, cancellationToken);
        }
        catch (JsonException)
        {
            _logger.LogWarning("Aviso do Asaas com corpo invalido: ignorado.");
        }

        await _webhookService.HandleAsync(evt, cancellationToken);
        return Ok();
    }

    private bool IsAuthentic(string? presented)
    {
        var expected = _settings.WebhookToken;
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(presented))
            return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(expected));
    }
}
