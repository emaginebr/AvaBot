using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Moq;
using AvaBot.API.Controllers;
using AvaBot.API.Filters;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Tests.API.Controllers;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 038 (research R5, contracts/api.md secao 4, SC-006): o provedor de pagamentos nunca aparece para o usuario.
/// (a) As respostas reais das rotas de pagamento, com o provedor simulado devolvendo ids pay_/cus_/sub_/evt_ e a URL do
/// PDF no dominio do provedor, serializadas com as opcoes JSON da API, nao trazem o nome nem os ids. (b) Nenhum
/// JsonPropertyName publico de AvaBot.DTO (fora de AvaBot.DTO.Asaas e AvaBot.DTO.Settings) cita o provedor ou bankSlip.
/// (c) Nenhuma rota cita o provedor e o webhook fica em webhooks/payments. (d) As mensagens fixas de pagamento nao
/// citam o provedor.
/// </summary>
public class ProviderNeutralityTest
{
    private const string BankSlipUrl = "https://sandbox.asaas.com/b/pdf/x";
    private const string InvoiceUrl = "https://sandbox.asaas.com/i/x";
    private static readonly string[] Forbidden = { "asaas", "pay_", "cus_", "sub_", "evt_" };

    /// <summary>Opcoes padrao do AddControllers (JsonSerializerDefaults.Web): as mesmas da API.</summary>
    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web);

    private readonly PaymentTestContext _ctx = new();
    private readonly List<(string Route, string Json)> _responses = new();

    public ProviderNeutralityTest()
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_neutral" });
        _ctx.AsaasMock.Setup(a => a.CreateCustomerAsync(It.IsAny<AsaasCustomerRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_neutral" });
        _ctx.AsaasMock.Setup(a => a.GetPixQrCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasPixQrCodeInfo { EncodedImage = "iVBOR", Payload = "000201", ExpirationDate = "2026-12-09 12:00:00" });
        _ctx.AsaasMock.Setup(a => a.GetBoletoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasBoletoInfo { IdentificationField = "23793.38128 60082.677219 63000.063305 9 10230000024750" });
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AsaasPaymentRequest r, CancellationToken _) => Remote(r));
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => RemoteById(id));
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_neutral", Customer = "cus_neutral", Status = "ACTIVE" });
        _ctx.AsaasMock.Setup(a => a.GetSubscriptionAsync("sub_neutral", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_neutral", Customer = "cus_neutral", Status = "ACTIVE" });
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_neutral", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasListResponse<AsaasPaymentInfo>
            {
                Data = { WithUrls(Payment("pay_first", AsaasPaymentStatus.PENDING, 990m, AsaasBillingType.PIX, subscription: "sub_neutral")) }
            });
    }

    private static AsaasPaymentInfo WithUrls(AsaasPaymentInfo payment)
    {
        payment.Customer = "cus_neutral";
        payment.ExternalReference = "purchase:evt_ref";
        if (payment.BillingType == AsaasBillingType.BOLETO)
            payment.BankSlipUrl = BankSlipUrl;
        return payment;
    }

    private static AsaasPaymentInfo Remote(AsaasPaymentRequest request)
    {
        var payment = request.BillingType switch
        {
            AsaasBillingType.BOLETO => Payment("pay_boleto", AsaasPaymentStatus.PENDING, request.Value, AsaasBillingType.BOLETO, dueDate: request.DueDate!),
            AsaasBillingType.CREDIT_CARD => Payment("pay_card", AsaasPaymentStatus.CONFIRMED, request.Value, AsaasBillingType.CREDIT_CARD, dueDate: request.DueDate!),
            _ => Payment("pay_pix", AsaasPaymentStatus.PENDING, request.Value, AsaasBillingType.PIX, dueDate: request.DueDate!)
        };
        if (payment.BillingType == AsaasBillingType.CREDIT_CARD)
            payment.CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" };
        return WithUrls(payment);
    }

    private AsaasPaymentInfo? RemoteById(string id)
    {
        var purchase = _ctx.Purchases.Items.FirstOrDefault(p => p.GatewayPaymentId == id);
        var billingType = purchase?.PaymentMethod switch
        {
            PaymentMethod.Boleto => AsaasBillingType.BOLETO,
            PaymentMethod.CreditCard => AsaasBillingType.CREDIT_CARD,
            _ => AsaasBillingType.PIX
        };
        return WithUrls(Payment(id, AsaasPaymentStatus.PENDING, purchase?.Amount ?? 24.75m, billingType, dueDate: "2026-12-11"));
    }

    private T Capture<T>(string route, IActionResult result)
    {
        var obj = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.True(obj.StatusCode is null or < 300, $"{route} respondeu {obj.StatusCode}: {JsonSerializer.Serialize(obj.Value, ApiJson)}");
        _responses.Add((route, JsonSerializer.Serialize(obj.Value, obj.Value?.GetType() ?? typeof(object), ApiJson)));
        return Assert.IsType<Result<T>>(obj.Value).Dados!;
    }

    private static void AssertNeutral(string place, string text)
    {
        foreach (var forbidden in Forbidden)
            Assert.False(text.Contains(forbidden, StringComparison.OrdinalIgnoreCase), $"'{forbidden}' apareceu em {place}: {text}");
    }

    // ---------- (a) Respostas reais ----------

    [Fact]
    public async Task PaymentResponses_ShouldNotExposeTheProvider()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_neutral";
        var store = _ctx.UseSavedCardStore();
        store[OwnerId] = new UserSavedCard
        {
            UserId = OwnerId, GatewayCustomerId = "cus_neutral", TokenEncrypted = "enc:tok_x", Brand = "MASTERCARD", Last4 = "8829",
            CreatedAt = Now.AddDays(-1), UpdatedAt = Now.AddDays(-1)
        };
        var plans = PlanControllerTest.Create(_ctx);
        var payments = PaymentControllerTest.Create(_ctx);
        var purchases = new PurchaseController(new AgentPurchaseService(_ctx.Purchases, _ctx.Agents.Object)).WithUser(OwnerId);

        // Checkout PIX, boleto e cartao (PaymentCheckoutInfo).
        var pix = Capture<PaymentCheckoutInfo>("POST agents/{id}/token-packs (pix)", await plans.BuyTokenPack(AgentId,
            new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = Pix() }, default));
        var boleto = Capture<PaymentCheckoutInfo>("POST agents/{id}/token-packs (boleto)", await plans.BuyTokenPack(AgentId,
            new TokenPackPurchaseInfo { Tokens = 10_000_000, Payment = Boleto() }, default));
        var card = Capture<PaymentCheckoutInfo>("POST agents/{id}/token-packs (cartao)", await plans.BuyTokenPack(AgentId,
            new TokenPackPurchaseInfo { Tokens = 2_000_000, Payment = Card() }, default));

        Assert.NotNull(pix.Pix);
        Assert.True(boleto.Boleto!.PdfAvailable);
        Assert.Equal("8829", card.Card!.Last4);

        // Situacao da compra.
        Capture<PaymentCheckoutInfo>("GET purchases/{id}/payment", await payments.GetPayment(boleto.PurchaseId, default));

        // Assinatura (checkout e consulta).
        Capture<PaymentCheckoutInfo>("POST agents/{id}/subscription", await payments.StartSubscription(AgentId,
            new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "monthly", Payment = Pix() }, default));
        Capture<AgentSubscriptionInfo>("GET agents/{id}/subscription", await payments.GetSubscription(AgentId));

        // Historico de compras, cartao salvo, perfil de cobranca, catalogo e pacotes.
        Capture<AgentPurchaseListInfo>("GET agents/{id}/purchases", await purchases.ListByAgent(AgentId));
        Capture<SavedCardInfo>("GET me/saved-card", await payments.GetSavedCard());
        Capture<BillingProfileInfo>("GET me/billing-profile", await payments.GetBillingProfile());
        Capture<PlanCatalogInfo>("GET plans", plans.GetCatalog());

        // O provedor simulado devolveu os ids (senao o teste nao prova nada).
        Assert.Contains(_ctx.Purchases.Items, p => p.GatewayPaymentId == "pay_boleto");
        Assert.Contains(_ctx.Subscriptions.Items, s => s.GatewaySubscriptionId == "sub_neutral");
        Assert.True(_responses.Count >= 10);
        // Serializado como a API serializa (camelCase), com o boleto e o cartao salvo presentes.
        Assert.Contains(_responses, r => r.Json.Contains("\"pdfAvailable\":true", StringComparison.Ordinal));
        Assert.Contains(_responses, r => r.Route == "GET me/saved-card" && r.Json.Contains("8829", StringComparison.Ordinal));
        foreach (var (route, json) in _responses)
            AssertNeutral($"resposta de {route}", json);
    }

    [Fact]
    public async Task BoletoDownloadErrors_ShouldNotExposeTheProvider()
    {
        var purchase = _ctx.SeedTokenPurchase(method: PaymentMethod.Boleto, paymentId: "pay_boleto");
        _ctx.AsaasMock.Setup(a => a.DownloadBankSlipAsync(BankSlipUrl, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 503.", System.Net.HttpStatusCode.ServiceUnavailable));
        var pix = _ctx.SeedTokenPurchase(method: PaymentMethod.Pix, paymentId: "pay_pix");

        var unavailable = Assert.IsAssignableFrom<ObjectResult>(await PaymentControllerTest.Create(_ctx).DownloadBoleto(purchase.AgentPurchaseId, default));
        var noBoleto = Assert.IsAssignableFrom<ObjectResult>(await PaymentControllerTest.Create(_ctx).DownloadBoleto(pix.AgentPurchaseId, default));

        Assert.Equal(503, unavailable.StatusCode);
        Assert.Equal(400, noBoleto.StatusCode);
        AssertNeutral("503 do boleto", JsonSerializer.Serialize(unavailable.Value, ApiJson));
        AssertNeutral("400 do boleto", JsonSerializer.Serialize(noBoleto.Value, ApiJson));
        Assert.DoesNotContain(BankSlipUrl, _ctx.Logs.All);
    }

    // ---------- (b) Nomes no JSON ----------

    [Fact]
    public void DtoJsonNames_ShouldNotNameTheProvider()
    {
        var types = typeof(PaymentCheckoutInfo).Assembly.GetExportedTypes()
            .Where(t => t.Namespace != null
                && t.Namespace.StartsWith("AvaBot.DTO", StringComparison.Ordinal)
                && t.Namespace != "AvaBot.DTO.Asaas" && !t.Namespace.StartsWith("AvaBot.DTO.Asaas.", StringComparison.Ordinal)
                && t.Namespace != "AvaBot.DTO.Settings" && !t.Namespace.StartsWith("AvaBot.DTO.Settings.", StringComparison.Ordinal))
            .ToList();
        Assert.Contains(typeof(BoletoDisplayInfo), types);

        var offenders = new List<string>();
        var checkedNames = 0;
        foreach (var type in types)
            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var names = member.GetCustomAttributes<JsonPropertyNameAttribute>().Select(a => a.Name).ToList();
                // Sem JsonPropertyName, o nome sai do proprio membro (camelCase): tambem nao pode citar o provedor.
                if (member is PropertyInfo && names.Count == 0)
                    names.Add(member.Name);
                foreach (var name in names)
                {
                    checkedNames++;
                    if (name.Contains("asaas", StringComparison.OrdinalIgnoreCase) || name.Contains("bankSlip", StringComparison.OrdinalIgnoreCase))
                        offenders.Add($"{type.FullName}.{member.Name} ({name})");
                }
            }

        Assert.True(checkedNames > 100, $"Poucos nomes conferidos ({checkedNames}).");
        Assert.True(offenders.Count == 0, "Nomes que citam o provedor: " + string.Join(", ", offenders));
        Assert.Null(typeof(BoletoDisplayInfo).GetProperty("BankSlipUrl"));
        Assert.NotNull(typeof(BoletoDisplayInfo).GetProperty(nameof(BoletoDisplayInfo.PdfAvailable)));
    }

    // ---------- (c) Rotas ----------

    private static IEnumerable<(Type Controller, string? Method, string Http, string Template)> Routes()
    {
        var controllers = typeof(PaymentController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract);
        foreach (var controller in controllers)
        {
            var prefixes = controller.GetCustomAttributes<RouteAttribute>(true).Select(r => r.Template).DefaultIfEmpty(string.Empty).ToList();
            foreach (var prefix in prefixes)
                yield return (controller, null, "*", prefix);
            foreach (var method in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (var http in method.GetCustomAttributes<HttpMethodAttribute>(true))
                    foreach (var prefix in prefixes)
                        foreach (var verb in http.HttpMethods)
                            yield return (controller, method.Name, verb, Combine(prefix, http.Template));
                foreach (var route in method.GetCustomAttributes<RouteAttribute>(true))
                    foreach (var prefix in prefixes)
                        yield return (controller, method.Name, "*", Combine(prefix, route.Template));
            }
        }
    }

    private static string Combine(string prefix, string? template) =>
        string.IsNullOrEmpty(template) ? prefix
        : template.StartsWith('/') || template.StartsWith("~/") ? template.TrimStart('~', '/')
        : string.IsNullOrEmpty(prefix) ? template
        : $"{prefix.TrimEnd('/')}/{template}";

    [Fact]
    public void Routes_ShouldNotNameTheProvider_AndTheWebhookShouldBeNeutral()
    {
        var routes = Routes().ToList();
        Assert.True(routes.Count > 50, $"Poucas rotas encontradas ({routes.Count}).");

        var offenders = routes.Where(r => r.Template.Contains("asaas", StringComparison.OrdinalIgnoreCase)
                || r.Controller.Name.Contains("asaas", StringComparison.OrdinalIgnoreCase))
            .Select(r => $"{r.Controller.Name}.{r.Method}: {r.Http} {r.Template}").ToList();
        Assert.True(offenders.Count == 0, "Rotas que citam o provedor: " + string.Join(", ", offenders));

        Assert.Contains(routes, r => r.Controller == typeof(PaymentWebhookController) && r.Http == "POST" && r.Template == "webhooks/payments");
        Assert.DoesNotContain(routes, r => r.Template.StartsWith("webhooks/asaas", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(routes, r => r.Controller == typeof(PaymentController) && r.Http == "GET"
            && r.Template == "purchases/{purchaseId:long}/boleto");
    }

    // ---------- (d) Mensagens fixas ----------

    private static IEnumerable<(string Name, string Value)> PaymentMessages()
    {
        var types = typeof(PaymentCheckoutFactory).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(PaymentCheckoutFactory).Namespace)
            .Append(typeof(SensitivePayloadAttribute))
            .Append(typeof(PaymentController).Assembly.GetType("AvaBot.API.Controllers.PaymentResults", throwOnError: true)!)
            .Append(typeof(AsaasAppService));
        foreach (var type in types)
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy))
                if (field.IsLiteral && field.FieldType == typeof(string) && field.Name.Contains("Message", StringComparison.Ordinal))
                    yield return ($"{type.Name}.{field.Name}", (string)field.GetRawConstantValue()!);
    }

    [Fact]
    public void PaymentMessages_ShouldNotNameTheProvider()
    {
        var messages = PaymentMessages().ToList();

        Assert.Contains(messages, m => m.Name == "BoletoDownloadService.UnavailableMessage");
        Assert.Contains(messages, m => m.Name == "SensitivePayloadAttribute.InvalidPayloadMessage");
        Assert.Contains(messages, m => m.Name == "PaymentResults.GenericErrorMessage");
        Assert.True(messages.Count > 30, $"Poucas mensagens encontradas ({messages.Count}).");
        var offenders = messages.Where(m => m.Value.Contains("asaas", StringComparison.OrdinalIgnoreCase))
            .Select(m => $"{m.Name} = \"{m.Value}\"").ToList();
        Assert.True(offenders.Count == 0, "Mensagens que citam o provedor: " + string.Join(", ", offenders));
    }
}
