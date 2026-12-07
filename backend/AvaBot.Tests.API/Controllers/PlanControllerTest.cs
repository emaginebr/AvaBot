using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Planos dos agentes (feature 028, contracts/api.md): catalogo publico, plano na criacao, previa e troca
/// de plano, e pacotes de tokens avulsos. Precisa da API no ar e de um usuario em appsettings.json.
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

    // ---------- GET plans (T028) ----------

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

    // ---------- POST agents com plano (T028) ----------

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

        var agent = (await Api($"agents/{created.Slug}").GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        agent.GetProperty("planKey").GetString().Should().Be("free");
        agent.GetProperty("displayName").GetString().Should().Be("Ava");
        agent.GetProperty("features").GetProperty("customBranding").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task GetAgentPlan_ShouldReturnTheCreatedPlan_AndTheCreatedHistory()
    {
        var created = await CreateAgentAsync("basic", "annual");

        var response = await Api($"agents/{created.AgentId}/plan").GetAsync();

        response.StatusCode.Should().Be(200);
        var plan = (await response.GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        plan.PlanKey.Should().Be("basic");
        plan.PlanName.Should().Be("Basic");
        plan.BillingCycle.Should().Be("annual");
        plan.CanChange.Should().BeTrue();
        plan.PlanActive.Should().BeTrue();
        plan.RenewsAt.Should().BeCloseTo(plan.StartedAt.AddYears(1), TimeSpan.FromSeconds(1));
        plan.History.Should().ContainSingle(h => h.Reason == "created" && h.ToPlanKey == "basic" && h.FromPlanKey == null);
    }

    [Fact]
    public async Task GetAgentPlan_ShouldReturnNotFound_ForAnUnknownAgent()
    {
        await ExpectStatusAsync(() => Api("agents/999999999/plan").GetAsync(), 404);
    }

    // ---------- Previa e troca (T049) ----------

    [Fact]
    public async Task Preview_ShouldListTheLostFeatures_WithoutChanging()
    {
        var created = await CreateAgentAsync("max");

        var response = await Api($"agents/{created.AgentId}/plan/preview")
            .SetQueryParams(new { planKey = "basic", billingCycle = "monthly" })
            .GetAsync();

        response.StatusCode.Should().Be(200);
        var preview = (await response.GetJsonAsync<ApiResult<PlanPreviewResponse>>()).Dados!;
        preview.LostFeatures.Should().Contain("mcp");
        preview.IsDowngrade.Should().BeTrue();
        preview.NewMonthlyTokens.Should().Be(0);
        preview.MonthlyRemainingAfter.Should().Be(0);

        var plan = (await Api($"agents/{created.AgentId}/plan").GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        plan.PlanKey.Should().Be("max");
    }

    [Fact]
    public async Task Change_ShouldReturnConflict_WithoutConfirmation_AndChange_WhenConfirmed()
    {
        var created = await CreateAgentAsync("max");

        var conflict = await ExpectStatusAsync(() => Api($"agents/{created.AgentId}/plan")
            .PutJsonAsync(new { planKey = "basic", billingCycle = "monthly", confirm = false }), 409);
        conflict.Erros.Should().Contain("plan_change_confirmation_required");
        conflict.Mensagem.Should().StartWith("Confirme a troca:");
        conflict.Dados.GetProperty("lostFeatures").EnumerateArray().Select(e => e.GetString()).Should().Contain("mcp");

        var unchanged = (await Api($"agents/{created.AgentId}/plan").GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        unchanged.PlanKey.Should().Be("max");

        var response = await Api($"agents/{created.AgentId}/plan")
            .PutJsonAsync(new { planKey = "basic", billingCycle = "annual", confirm = true });

        response.StatusCode.Should().Be(200);
        var changed = (await response.GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!;
        changed.PlanKey.Should().Be("basic");
        changed.BillingCycle.Should().Be("annual");
        changed.History.Should().Contain(h => h.Reason == "changed" && h.FromPlanKey == "max" && h.ToPlanKey == "basic");

        var quota = (await Api($"agents/{created.AgentId}/token-quota").GetJsonAsync<ApiResult<TokenQuotaPlanResponse>>()).Dados!;
        quota.MonthlyQuotaTokens.Should().Be(0);
    }

    [Fact]
    public async Task Change_ShouldUpgradeWithoutConfirmation()
    {
        var created = await CreateAgentAsync("free");

        var response = await Api($"agents/{created.AgentId}/plan").PutJsonAsync(new { planKey = "pro", billingCycle = "monthly" });

        response.StatusCode.Should().Be(200);
        (await response.GetJsonAsync<ApiResult<AgentPlanResponse>>()).Dados!.PlanKey.Should().Be("pro");
    }

    [Fact]
    public async Task Change_ShouldReturnBadRequest_ForAnUnknownPlan()
    {
        var created = await CreateAgentAsync("basic");

        var body = await ExpectStatusAsync(() => Api($"agents/{created.AgentId}/plan")
            .PutJsonAsync(new { planKey = "platinum", billingCycle = "monthly", confirm = true }), 400);

        body.Mensagem.Should().Be("Escolha um plano.");
    }

    [Fact]
    public async Task PreviewAndChange_ShouldReturnForbidden_ForAMemberWhoIsNotTheOwner()
    {
        var created = await CreateAgentAsync("basic");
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
        after.PlanKey.Should().Be("basic");
    }

    // ---------- Pacotes de tokens avulsos (T057) ----------

    [Fact]
    public async Task AddTokenPack_ShouldCreditTheExtraBalance_AndShowInTheTokenQuota()
    {
        var created = await CreateAgentAsync("free");

        var response = await Api($"agents/{created.AgentId}/token-packs").PostJsonAsync(new { tokens = 1_000_000 });

        response.StatusCode.Should().Be(200);
        var status = (await response.GetJsonAsync<ApiResult<TokenQuotaPlanResponse>>()).Dados!;
        status.ExtraTokens.Should().Be(1_000_000);
        status.MonthlyQuotaTokens.Should().Be(0);
        status.RemainingTokens.Should().Be(1_000_000);
        status.Status.Should().Be("ok");

        var quota = (await Api($"agents/{created.AgentId}/token-quota").GetJsonAsync<ApiResult<TokenQuotaPlanResponse>>()).Dados!;
        quota.ExtraTokens.Should().Be(1_000_000);
        quota.RemainingTokens.Should().Be(quota.MonthlyRemainingTokens + quota.ExtraTokens);

        var packs = (await Api($"agents/{created.AgentId}/token-packs").GetJsonAsync<ApiResult<TokenPackListResponse>>()).Dados!;
        packs.Packs.Should().ContainSingle(p => p.Tokens == 1_000_000);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2_000_000)]
    [InlineData(-1_000_000)]
    public async Task AddTokenPack_ShouldReturnBadRequest_ForAValueOutOfTheList(long tokens)
    {
        var created = await CreateAgentAsync("free");

        var body = await ExpectStatusAsync(() => Api($"agents/{created.AgentId}/token-packs").PostJsonAsync(new { tokens }), 400);

        body.Mensagem.Should().Be("Escolha um pacote da lista.");
        var quota = (await Api($"agents/{created.AgentId}/token-quota").GetJsonAsync<ApiResult<TokenQuotaPlanResponse>>()).Dados!;
        quota.ExtraTokens.Should().Be(0);
    }

    [Fact]
    public async Task AddTokenPack_ShouldReturnForbidden_ForAMemberWhoIsNotTheOwner()
    {
        var created = await CreateAgentAsync("free");
        using var member = await AddMemberAsync(created.AgentId);

        var add = () => member.Request($"agents/{created.AgentId}/token-packs").PostJsonAsync(new { tokens = 1_000_000 });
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
    public long MonthlyQuotaTokens { get; set; }
    public long MonthlyUsedTokens { get; set; }
    public long MonthlyRemainingTokens { get; set; }
    public long ExtraTokens { get; set; }
    public long RemainingTokens { get; set; }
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
