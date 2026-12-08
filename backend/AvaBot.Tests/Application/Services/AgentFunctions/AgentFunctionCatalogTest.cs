using System.Text.Json;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.DTO;

namespace AvaBot.Tests.Application.Services.AgentFunctions;

/// <summary>
/// Catalogo unico das funcoes do agente (feature 029, research R1; antes McpToolRegistrationTest): nomes,
/// disponibilidade por origem, parametros sem agentId nem credenciais e marcacoes de plano e confirmacao.
/// </summary>
public class AgentFunctionCatalogTest
{
    private static readonly AgentFunctionCatalog Catalog = AgentFunctionCatalog.Default;

    // As 38 ferramentas por conta (feature 017) menos listar_agentes e criar_agente (FR-005) = 36; mais
    // quem_sou_eu, que descreve o agente do token = 37 (desvio aceito).
    private static readonly string[] ExpectedNames =
    [
        "quem_sou_eu", "obter_agente", "atualizar_agente", "definir_agente_ativo",
        "obter_modelos_ia", "atualizar_modelos_ia",
        "listar_sessoes", "listar_mensagens", "listar_consultas_bi", "testar_agente",
        "obter_powerbi", "definir_powerbi_ativo", "testar_conexao_powerbi", "listar_workspaces_powerbi", "listar_datasets_powerbi",
        "vincular_dataset_powerbi", "atualizar_dataset_powerbi", "desvincular_dataset_powerbi",
        "gerar_schema_powerbi", "obter_schema_powerbi", "descrever_schema_powerbi",
        "obter_telegram", "registrar_webhook_telegram", "obter_whatsapp",
        "obter_acesso_whatsapp", "atualizar_acesso_whatsapp", "listar_contatos_whatsapp", "adicionar_contato_whatsapp",
        "atualizar_contato_whatsapp", "remover_contato_whatsapp", "listar_solicitacoes_whatsapp",
        "aprovar_solicitacao_whatsapp", "rejeitar_solicitacao_whatsapp",
        "listar_documentos", "adicionar_documento", "reprocessar_documento", "remover_documento"
    ];

    private static readonly string[] IrreversibleNames =
        ["desvincular_dataset_powerbi", "rejeitar_solicitacao_whatsapp", "remover_contato_whatsapp", "remover_documento"];

    public static IEnumerable<object[]> AllFunctions() => Catalog.All.Select(f => new object[] { f.Name });

    private static IEnumerable<string> ParameterNames(IAgentFunction function)
    {
        using var schema = JsonDocument.Parse(function.ParametersJsonSchema);
        return schema.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToList();
    }

    [Fact]
    public void Default_ShouldHaveExactlyTheExpectedFunctions()
    {
        Assert.Equal(ExpectedNames.OrderBy(n => n), Catalog.All.Select(f => f.Name).OrderBy(n => n));
        Assert.Equal(37, Catalog.All.Count);
    }

    [Theory]
    [InlineData("listar_agentes")]
    [InlineData("criar_agente")]
    public void Default_ShouldNotHaveAccountWideFunctions(string name)
    {
        Assert.Null(Catalog.Find(name));
        Assert.DoesNotContain(Catalog.All, f => f.Name == name);
    }

    [Fact]
    public void Default_ShouldNotExposeAnyWayToDeleteTheAgent()
    {
        Assert.DoesNotContain(Catalog.All, f => f.Name.Contains("agente") &&
            (f.Name.Contains("excluir") || f.Name.Contains("remover") || f.Name.Contains("deletar") || f.Name.Contains("delete")));
    }

    [Fact]
    public void ForToken_ShouldHaveThirtySixFunctions_WithoutDefinirAgenteAtivo()
    {
        var names = Catalog.ForToken().Select(f => f.Name).ToList();

        Assert.Equal(36, names.Count);
        Assert.DoesNotContain("definir_agente_ativo", names);
        Assert.Contains("testar_agente", names);
        Assert.Contains("quem_sou_eu", names);
    }

    [Fact]
    public void ForPanel_ShouldHaveThirtySixFunctions_WithoutTestarAgente()
    {
        var names = Catalog.ForPanel().Select(f => f.Name).ToList();

        Assert.Equal(36, names.Count);
        Assert.DoesNotContain("testar_agente", names);
        Assert.Contains("definir_agente_ativo", names);
    }

    [Theory]
    [MemberData(nameof(AllFunctions))]
    public void EveryFunction_ShouldHaveTitleDescription_AndAnObjectSchemaWithoutAgentId(string name)
    {
        var function = Catalog.Find(name)!;

        Assert.False(string.IsNullOrWhiteSpace(function.Title), $"{name} sem titulo");
        Assert.False(string.IsNullOrWhiteSpace(function.Description), $"{name} sem descricao");

        using var schema = JsonDocument.Parse(function.ParametersJsonSchema);
        Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Object, schema.RootElement.GetProperty("properties").ValueKind);

        // FR-005: o agente vem do token ou da sessao, nunca de um parametro.
        Assert.DoesNotContain(ParameterNames(function), p => string.Equals(p, "agentId", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("\"agentId\"", function.ParametersJsonSchema, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(AllFunctions))]
    public void EveryFunction_ShouldNotAcceptACredentialParameter(string name)
    {
        var function = Catalog.Find(name)!;

        foreach (var parameter in ParameterNames(function))
            Assert.False(AgentFunctionSecretGuard.ForbiddenKeys.Contains(parameter), $"{name}.{parameter} e um campo de credencial");
    }

    [Theory]
    [MemberData(nameof(AllFunctions))]
    public void EveryRequiredParameter_ShouldBeDeclaredInTheProperties(string name)
    {
        var function = Catalog.Find(name)!;
        using var schema = JsonDocument.Parse(function.ParametersJsonSchema);
        if (!schema.RootElement.TryGetProperty("required", out var required)) return;

        var properties = ParameterNames(function).ToHashSet();
        foreach (var item in required.EnumerateArray())
            Assert.Contains(item.GetString()!, properties);
    }

    [Fact]
    public void Irreversible_ShouldMarkExactlyTheFourDestructiveFunctions()
    {
        Assert.Equal(IrreversibleNames, Catalog.All.Where(f => f.Irreversible).Select(f => f.Name).OrderBy(n => n));
        Assert.DoesNotContain(Catalog.All, f => f.Irreversible && f.ReadOnly);
    }

    [Fact]
    public void OwnerOnly_ShouldBeOnlyDefinirAgenteAtivo()
    {
        Assert.Equal(new[] { "definir_agente_ativo" }, Catalog.All.Where(f => f.OwnerOnly).Select(f => f.Name));
    }

    [Fact]
    public void ReadOnly_ShouldMarkTheReads_AndNotTheWrites()
    {
        foreach (var name in new[] { "quem_sou_eu", "obter_agente", "listar_sessoes", "obter_powerbi", "obter_telegram", "listar_documentos",
                     "obter_acesso_whatsapp", "listar_contatos_whatsapp", "listar_solicitacoes_whatsapp", "obter_modelos_ia" })
            Assert.True(Catalog.Find(name)!.ReadOnly, $"{name} deveria ser ReadOnly");

        foreach (var name in new[] { "atualizar_agente", "adicionar_documento", "gerar_schema_powerbi", "atualizar_modelos_ia", "definir_agente_ativo" })
            Assert.False(Catalog.Find(name)!.ReadOnly, $"{name} nao deveria ser ReadOnly");
    }

    [Fact]
    public void RequiredFeature_ShouldFollowTheChannel()
    {
        Assert.All(Catalog.All.Where(f => f.Name.Contains("powerbi")), f => Assert.Equal(PlanFeature.PowerBI, f.RequiredFeature));
        Assert.All(Catalog.All.Where(f => f.Name.Contains("whatsapp")), f => Assert.Equal(PlanFeature.Whatsapp, f.RequiredFeature));
        Assert.All(Catalog.All.Where(f => f.Name.Contains("telegram")), f => Assert.Equal(PlanFeature.Telegram, f.RequiredFeature));

        foreach (var name in new[] { "quem_sou_eu", "obter_agente", "listar_documentos", "listar_sessoes", "obter_modelos_ia" })
            Assert.Null(Catalog.Find(name)!.RequiredFeature);
    }

    [Fact]
    public void Find_ShouldBeCaseSensitive_AndAcceptNull()
    {
        Assert.NotNull(Catalog.Find("listar_documentos"));
        Assert.Null(Catalog.Find("LISTAR_DOCUMENTOS"));
        Assert.Null(Catalog.Find(null));
        Assert.Null(Catalog.Find("nao_existe"));
    }

    [Fact]
    public void Constructor_ShouldRejectDuplicatedNames()
    {
        var a = Fake("repetida");
        var b = Fake("repetida");

        var ex = Assert.Throws<InvalidOperationException>(() => new AgentFunctionCatalog([a, b]));

        Assert.Contains("repetida", ex.Message);
    }

    [Fact]
    public void Constructor_ShouldRejectAFunctionWithoutName()
    {
        Assert.Throws<InvalidOperationException>(() => new AgentFunctionCatalog([Fake(" ")]));
    }

    [Fact]
    public void BuildAll_ShouldProduceANewCatalogEqualToTheDefault()
    {
        var built = new AgentFunctionCatalog(AgentFunctionCatalog.BuildAll());

        Assert.Equal(Catalog.All.Select(f => f.Name), built.All.Select(f => f.Name));
    }

    private static AgentFunction Fake(string name) => new()
    {
        Name = name,
        Title = "t",
        Description = "d",
        Handler = (_, _, _) => Task.FromResult<object>(new { })
    };
}
