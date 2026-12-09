using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Planos dos agentes (feature 028, contracts/api.md): catalogo publico, plano na criacao, previa e troca
/// de plano, e pacotes de tokens avulsos. Feature 032: o agente nasce no Gratuito, plano pago responde 402 e o
/// pacote de tokens e pago pelo Asaas (503 com o pagamento desligado). Precisa da API no ar e de um usuario em appsettings.json.
/// </summary>
public class PlanControllerTest : TestBase
{
    private async Task<AgentResponse> CreateAgentAsync(string planKey = "max", string billingCycle = "monthly", string? name = null)
    {
        var response = await Api("agents").PostJsonAsync(new
        {
            name = name ?? $"Plano {Guid.NewGuid():N}"[..20],
            planKey,
            billingCycle
        });
        response.StatusCode.Should().Be(201);
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    private static async Task<ApiResult<JsonElement>> ExpectStatusAsync(Func<Task<IFlurlResponse>> action, int status)
    {
        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(status);
        return await ex.Which.GetResponseJsonAsync<ApiResult<JsonElement>>();
    }

    private async Task<(IFlurlClient Client, string Email)> RegisterGuestAsync()
    {
        var email = $"plano-{Guid.NewGuid():N}@teste.avabot.net";
        var guest = new FlurlClient(Settings.BaseUrl);
        var response = await guest.Request("auth/register")
            .PostJsonAsync(new { name = "Membro Plano", email, password = "SenhaForte123" });
        var json = await response.GetJsonAsync<JsonElement>();
        guest.WithHeader("Authorization", $"Bearer {json.GetProperty("dados").GetProperty("token").GetString()}");
        return (guest, email);
    }

    /// <summary>Convida e aceita um membro (nao dono) no agente.</summary>
    private async Task<IFlurlClient> AddMemberAsync(long agentId)
    {
        var (guest, email) = await RegisterGuestAsync();
        var invite = await Api($"agents/{agentId}/invites").PostJsonAsync(new { email });
        var token = (await invite.GetJsonAsync<JsonElement>()).GetProperty("dados").GetProperty("token").GetString()!;
        (await guest.Request($"invites/{token}/accept").PostAsync()).StatusCode.Should().Be(200);
        return guest;
    }

    /// <summary>Feature 032: GET plans diz se o pagamento esta ligado nesta API.</summary>
    private async Task<bool> PaymentsEnabledAsync()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);
        var catalog = (await anonymous.Request("plans").GetJsonAsync<ApiResult<PlanCatalogResponse>>()).Dados!;
        return catalog.Payments.Enabled;
    }

    private static object PixPayment => new { method = "pix", cpfCnpj = "52998224725" };

    // ---------- GET plans (T028; feature 032: preco dos pacotes e pagamento) ----------

    [Fact]
    public async Task GetCatalog_ShouldListTheActivePlans_WithoutLogin()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var response = await anonymous.Request("plans").GetAsync();

        response.StatusCode.Should().Be(200);
        var catalog = (await response.GetJsonAsync<ApiResult<PlanCatalogResponse>>()).Dados!;
        catalog.Plans.Select(p => p.Key).Should().Contain(new[] { "free", "max" });
        catalog.Plans.Should().OnlyHaveUniqueItems(p => p.Key);
        var free = catalog.Plans.Single(p => p.Key == "free");
        free.CustomBranding.Should().BeFalse();
        free.Mcp.Should().BeFalse();
        var max = catalog.Plans.Single(p => p.Key == "max");
        max.Telegram.Should().BeTrue();
        max.PowerBI.Should().BeTrue();
        max.MonthlyTokens.Should().BeGreaterThan(0);
        catalog.TokenPacks.Should().NotBeEmpty().And.BeInAscendingOrder();
    }

    [Fact]
    public async Task GetCatalog_ShouldPriceTheTokenPacks_AndShowThePaymentAvailability()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var catalog = (await anonymous.Request("plans").GetJsonAsync<ApiResult<PlanCatalogResponse>>()).Dados!;

        catalog.TokenPackPrices.Select(p => p.Tokens).Should().Equal(catalog.TokenPacks);
        catalog.TokenPackPrices.Should().OnlyContain(p => p.PriceBrl > 0 && p.PriceUsd > 0);
        var oneMillion = catalog.TokenPackPrices.SingleOrDefault(p => p.Tokens == 1_000_000);
        if (oneMillion != null)
        {
            oneMillion.PriceBrl.Should().Be(4.95m);
            oneMillion.Available.Should().BeFalse();
        }
        catalog.TokenPackPrices.SingleOrDefault(p => p.Tokens == 5_000_000)?.PriceBrl.Should().Be(24.75m);
        if (catalog.Payments.Enabled)
            catalog.Payments.Methods.Should().Contain(new[] { "pix", "boleto", "credit_card" });
    }

    // ---------- POST agents com plano (T028; feature 032: nasce no Gratuito) ----------

    [Fact]
    public async Task CreateAgent_ShouldReturnBadRequest_WithoutPlan()
    {
        var body = await ExpectStatusAsync(() => Api("agents").PostJsonAsync(new { name = "Sem plano", billingCycle = "monthly" }), 400);

        body.Sucesso.Should().BeFalse();
        body.Erros.Should().Contain("Escolha um plano.");
    }

    [Fact]
    public async Task CreateAgent_ShouldReturnBadRequest_WithoutCycle()
    {
        var body = await ExpectStatusAsync(() => Api("agents").PostJsonAsync(new { name = "Sem ciclo", planKey = "max" }), 400);

        body.Erros.Should().Contain("Escolha mensal ou anual.");
    }

    [Fact]
    public async Task CreateAgent_ShouldNameTheAgentAva_OnTheFreePlan()
    {
        var created = await CreateAgentAsync("free", name: "Nome ignorado");

        created.Name.Should().Be("Ava");
        created.Slug.Should().StartWith("ava");
        created.RequiresPayment.Should().BeNull();

        var agent = (await Api($"agents/{created.Slug}").GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        agent.GetProperty("planKey").GetString().Should().Be("free");
        agent.GetProperty("displayName").GetString().Should().Be("Ava");
        agent.GetProperty("features").GetProperty("customBranding").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task CreateAgent_OnAPaidPlan_ShouldStartOnFree_AndAskForPayment()
    {
        var created = await CreateAgentAsync("basic", "annual");

        created.RequiresPayment.Should().NotBeNull();
        created.RequiresPayment!.RequiresPayment.Should().BeTrue();
        created.RequiresPayment.PlanKey.Should().Be("basic");
        created.RequiresPayment.BillingCycle.Should().Be("annual");

        var plan = (await Api($"agents/{created.AgentId}/plan").GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        plan.PlanKey.Should().Be("free");
        plan.History.Should().ContainSingle(h => h.Reason == "created" && h.ToPlanKey == "free" && h.FromPlanKey == null);
    }

    [Fact]
    public async Task GetAgentPlan_ShouldReturnTheCreatedPlan_AndTheCreatedHistory()
    {
        var created = await CreateAgentAsync("free");

        var response = await Api($"agents/{created.AgentId}/plan").GetAsync();

        response.StatusCode.Should().Be(200);
        var plan = (await response.GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        plan.PlanKey.Should().Be("free");
        plan.PlanName.Should().Be("Gratuito");
        plan.CanChange.Should().BeTrue();
        plan.PlanActive.Should().BeTrue();
        plan.Scheduled.Should().BeNull();
        plan.History.Should().ContainSingle(h => h.Reason == "created" && h.ToPlanKey == "free" && h.FromPlanKey == null);
    }

    [Fact]
    public async Task GetAgentPlan_ShouldReturnNotFound_ForAnUnknownAgent()
    {
        await ExpectStatusAsync(() => Api("agents/999999999/plan").GetAsync(), 404);
    }

    // ---------- Previa e troca (T049; feature 032: plano pago so com pagamento) ----------

    [Fact]
    public async Task Preview_ShouldShowTheGainedTokens_WithoutChanging()
    {
        var created = await CreateAgentAsync("free");

        var response = await Api($"agents/{created.AgentId}/plan/preview")
            .SetQueryParams(new { planKey = "max", billingCycle = "monthly" })
            .GetAsync();

        response.StatusCode.Should().Be(200);
        var preview = (await response.GetJsonAsync<ApiResult<PlanPreviewResponse>>()).Dados!;
        preview.LostFeatures.Should().BeEmpty();
        preview.IsDowngrade.Should().BeFalse();
        preview.NewMonthlyTokens.Should().BeGreaterThan(0);

        var plan = (await Api($"agents/{created.AgentId}/plan").GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        plan.PlanKey.Should().Be("free");
    }

    [Theory]
    [InlineData("pro", "monthly")]
    [InlineData("max", "annual")]
    public async Task Change_ToAPaidPlan_ShouldReturnPaymentRequired_WithoutChanging(string planKey, string billingCycle)
    {
        var created = await CreateAgentAsync("free");

        var body = await ExpectStatusAsync(() => Api($"agents/{created.AgentId}/plan")
            .PutJsonAsync(new { planKey, billingCycle, confirm = true }), 402);

        body.Sucesso.Should().BeFalse();
        body.Erros.Should().Contain("payment_required");
        body.Dados.GetProperty("requiresPayment").GetBoolean().Should().BeTrue();
        body.Dados.GetProperty("planKey").GetString().Should().Be(planKey);
        body.Dados.GetProperty("billingCycle").GetString().Should().Be(billingCycle);

        var plan = (await Api($"agents/{created.AgentId}/plan").GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        plan.PlanKey.Should().Be("free");
    }

    [Fact]
    public async Task Change_ToTheSameFreePlan_ShouldReturnOk()
    {
        var created = await CreateAgentAsync("free");

        var response = await Api($"agents/{created.AgentId}/plan").PutJsonAsync(new { planKey = "free", billingCycle = "monthly" });

        response.StatusCode.Should().Be(200);
        (await response.GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!.PlanKey.Should().Be("free");
    }

    [Fact]
    public async Task Change_ShouldReturnBadRequest_ForAnUnknownPlan()
    {
        var created = await CreateAgentAsync("free");

        var body = await ExpectStatusAsync(() => Api($"agents/{created.AgentId}/plan")
            .PutJsonAsync(new { planKey = "platinum", billingCycle = "monthly", confirm = true }), 400);

        body.Mensagem.Should().Be("Escolha um plano.");
    }

    [Fact]
    public async Task PreviewAndChange_ShouldReturnForbidden_ForAMemberWhoIsNotTheOwner()
    {
        var created = await CreateAgentAsync("free");
        using var member = await AddMemberAsync(created.AgentId);

        var plan = (await member.Request($"agents/{created.AgentId}/plan").GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        plan.CanChange.Should().BeFalse();

        var preview = () => member.Request($"agents/{created.AgentId}/plan/preview").SetQueryParams(new { planKey = "max" }).GetAsync();
        (await preview.Should().ThrowAsync<FlurlHttpException>()).Which.StatusCode.Should().Be(403);

        var change = () => member.Request($"agents/{created.AgentId}/plan").PutJsonAsync(new { planKey = "max", billingCycle = "monthly", confirm = true });
        var ex = await change.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(403);
        (await ex.Which.GetResponseJsonAsync<ApiResult<JsonElement>>()).Mensagem.Should().Be("Só o dono do agente pode fazer isso.");

        var after = (await Api($"agents/{created.AgentId}/plan").GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        after.PlanKey.Should().Be("free");
    }

    // ---------- Pacotes de tokens avulsos (T057; feature 032: pagos pelo Asaas) ----------

    [Fact]
    public async Task BuyTokenPack_ShouldCreateThePayment_WithoutCreditingBeforeTheConfirmation()
    {
        var created = await CreateAgentAsync("free");
        var enabled = await PaymentsEnabledAsync();

        if (!enabled)
        {
            var off = await ExpectStatusAsync(() => Api($"agents/{created.AgentId}/token-packs")
                .PostJsonAsync(new { tokens = 5_000_000, payment = PixPayment }), 503);
            off.Erros.Should().Contain("payment_unavailable");
        }
        else
        {
            var response = await Api($"agents/{created.AgentId}/token-packs").PostJsonAsync(new { tokens = 5_000_000, payment = PixPayment });

            response.StatusCode.Should().Be(201);
            var checkout = (await response.GetJsonAsync<ApiResult<JsonElement>>()).Dados;
            checkout.GetProperty("status").GetString().Should().Be("pending");
            checkout.GetProperty("amount").GetDecimal().Should().Be(24.75m);
        }

        var quota = (await Api($"agents/{created.AgentId}/token-quota").GetJsonAsync<ApiResult<TokenQuotaPlanResponse>>()).Dados!;
        quota.PurchasedTokens.Should().Be(0);
        var packs = (await Api($"agents/{created.AgentId}/token-packs").GetJsonAsync<ApiResult<TokenPackListResponse>>()).Dados!;
        packs.Packs.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1_000_000)]
    [InlineData(3_000_000)]
    [InlineData(-1_000_000)]
    public async Task BuyTokenPack_ShouldReturnBadRequest_ForAValueOutOfTheList(long tokens)
    {
        var created = await CreateAgentAsync("free");

        var body = await ExpectStatusAsync(() => Api($"agents/{created.AgentId}/token-packs")
            .PostJsonAsync(new { tokens, payment = PixPayment }), 400);

        // Feature 035: o antigo pacote de 1 milhao sai do catalogo com a mensagem da spec.
        body.Mensagem.Should().Be("Pacote indisponível. Escolha 2, 5 ou 10 milhões de tokens.");
        var quota = (await Api($"agents/{created.AgentId}/token-quota").GetJsonAsync<ApiResult<TokenQuotaPlanResponse>>()).Dados!;
        quota.PurchasedTokens.Should().Be(0);
    }

    [Fact]
    public async Task BuyTokenPack_ShouldReturnBadRequest_WithoutThePayment()
    {
        var created = await CreateAgentAsync("free");

        var body = await ExpectStatusAsync(() => Api($"agents/{created.AgentId}/token-packs").PostJsonAsync(new { tokens = 5_000_000 }), 400);

        body.Mensagem.Should().Be("Informe os dados do pagamento.");
    }

    [Fact]
    public async Task BuyTokenPack_ShouldNotEchoTheCard_WhenItIsInvalid()
    {
        var created = await CreateAgentAsync("free");
        var payment = new
        {
            method = "credit_card",
            creditCard = new { holderName = "Titular Teste", number = "5162306219378820", expiryMonth = "05", expiryYear = "2028", ccv = "318" },
            creditCardHolder = new
            {
                name = "Titular Teste", email = "titular@exemplo.com", cpfCnpj = "52998224725",
                postalCode = "01310100", addressNumber = "100", phone = "11999999999"
            }
        };

        var ex = await ((Func<Task<IFlurlResponse>>)(() => Api($"agents/{created.AgentId}/token-packs")
            .PostJsonAsync(new { tokens = 5_000_000, payment }))).Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().Be(400);
        var raw = await ex.Which.GetResponseStringAsync();
        raw.Should().NotContain("5162306219378820").And.NotContain("318").And.NotContain("2028");
    }

    [Fact]
    public async Task BuyTokenPack_ShouldReturnForbidden_ForAMemberWhoIsNotTheOwner()
    {
        var created = await CreateAgentAsync("free");
        using var member = await AddMemberAsync(created.AgentId);

        var add = () => member.Request($"agents/{created.AgentId}/token-packs").PostJsonAsync(new { tokens = 5_000_000, payment = PixPayment });
        (await add.Should().ThrowAsync<FlurlHttpException>()).Which.StatusCode.Should().Be(403);

        // O membro ve a lista, que continua vazia.
        var packs = (await member.Request($"agents/{created.AgentId}/token-packs").GetJsonAsync<ApiResult<TokenPackListResponse>>()).Dados!;
        packs.Packs.Should().BeEmpty();
    }
}

// --- Response DTOs (feature 028) ---

public class PlanCatalogResponse
{
    public List<PlanResponse> Plans { get; set; } = new();
    public List<long> TokenPacks { get; set; } = new();
    public List<TokenPackPriceResponse> TokenPackPrices { get; set; } = new();
    public PaymentsAvailabilityResponse Payments { get; set; } = new();
}

/// <summary>Feature 032: preco de cada pacote.</summary>
public class TokenPackPriceResponse
{
    public long Tokens { get; set; }
    public decimal PriceUsd { get; set; }
    public decimal PriceBrl { get; set; }
    public bool Available { get; set; }
    public string? UnavailableReason { get; set; }
}

/// <summary>Feature 032: pagamento ligado e formas aceitas.</summary>
public class PaymentsAvailabilityResponse
{
    public bool Enabled { get; set; }
    public List<string> Methods { get; set; } = new();
}

/// <summary>Feature 032: plano pago pedido sem pagamento (402 e criacao do agente).</summary>
public class RequiresPaymentResponse
{
    public bool RequiresPayment { get; set; }
    public string PlanKey { get; set; } = string.Empty;
    public string BillingCycle { get; set; } = string.Empty;
}

/// <summary>Feature 032: troca agendada para a renovacao.</summary>
public class AgentPlanScheduledResponse
{
    public string PlanKey { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;
    public string BillingCycle { get; set; } = string.Empty;
    public DateTime EffectiveAt { get; set; }
}

public class PlanResponse
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal MonthlyPrice { get; set; }
    public decimal AnnualMonthlyPrice { get; set; }
    public long MonthlyTokens { get; set; }
    public bool CustomBranding { get; set; }
    public bool Telegram { get; set; }
    public bool Whatsapp { get; set; }
    public bool PowerBI { get; set; }
    public bool Mcp { get; set; }
}

public class AgentPlanResponse
{
    public string PlanKey { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;
    public string BillingCycle { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public DateTime RenewsAt { get; set; }
    public bool CanChange { get; set; }
    public bool PlanActive { get; set; }
    public AgentPlanScheduledResponse? Scheduled { get; set; }
    public List<AgentPlanHistoryResponse> History { get; set; } = new();
}

public class AgentPlanHistoryResponse
{
    public string? FromPlanKey { get; set; }
    public string ToPlanKey { get; set; } = string.Empty;
    public string BillingCycle { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string? ChangedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class PlanPreviewResponse
{
    public List<string> LostFeatures { get; set; } = new();
    public long NewMonthlyTokens { get; set; }
    public long MonthlyRemainingAfter { get; set; }
    public bool IsDowngrade { get; set; }
}

public class TokenQuotaPlanResponse
{
    // Feature 033: saldo por lotes.
    public long AvailableTokens { get; set; }
    public long PlanTokens { get; set; }
    public long PurchasedTokens { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class TokenPackListResponse
{
    public List<TokenPackResponse> Packs { get; set; } = new();
}

public class TokenPackResponse
{
    public long Tokens { get; set; }
    public string? AddedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}
