using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Servidor MCP em /mcp com o token do agente (feature 029), usando o cliente do proprio SDK. O setup cria um
/// agente Max pelo painel e um token para ele; o Dispose revoga os tokens. As ferramentas nao recebem agentId:
/// o agente e o do token. Precisa da API no ar e de um usuario em AvaBot.Tests.API/appsettings.json.
/// </summary>
public class McpServerTest : TestBase
{
    private const string TokenName = "McpServerTest";
    private const string InvalidTokenMessage = "Token inválido ou revogado.";
    private const string LegacyKeyMessage = "Esta chave não vale mais: o MCP agora é por agente. Crie um token na área MCP do agente.";

    private static readonly string[] SecretFieldNames =
    [
        "openAIApiKey", "removeOpenAIApiKey", "apiKey", "telegramBotToken", "telegramWebhookSecret", "whatsappToken",
        "tenantId", "directoryId", "clientId", "appId", "clientSecret", "secret", "token", "password", "senha"
    ];

    private static readonly string[] ExpectedTools =
    [
        "quem_sou_eu", "obter_agente", "atualizar_agente",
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

    private AgentResponse _agent = new();
    private McpTokenCreatedResponse _token = new();
    private McpClient? _client;
    private readonly List<(long AgentId, long TokenId)> _tokens = new();

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        _agent = await McpTokenApi.CreateAgentAsync(Api, "max");
        _token = await CreateTokenAsync(_agent.AgentId, TokenName);
    }

    public override async Task DisposeAsync()
    {
        if (_client != null) await _client.DisposeAsync();
        foreach (var (agentId, tokenId) in _tokens)
        {
            try { await Api($"agents/{agentId}/mcp-tokens/{tokenId}").DeleteAsync(); } catch { /* ja revogado */ }
        }
        await base.DisposeAsync();
    }

    private async Task<McpTokenCreatedResponse> CreateTokenAsync(long agentId, string name)
    {
        var created = await McpTokenApi.CreateTokenAsync(Api, agentId, name);
        _tokens.Add((agentId, created.AgentMcpTokenId));
        return created;
    }

    private Uri McpEndpoint => new($"{Settings.BaseUrl.TrimEnd('/')}/mcp");

    private async Task<McpClient> ConnectAsync(string? token = null)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = McpEndpoint,
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token ?? _token.Token}" }
        });
        return await McpClient.CreateAsync(transport);
    }

    private async Task<McpClient> ClientAsync() => _client ??= await ConnectAsync();

    private static string Text(CallToolResult result) =>
        string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));

    private static JsonElement Structured(CallToolResult result)
    {
        result.StructuredContent.Should().NotBeNull();
        return result.StructuredContent!.Value;
    }

    private async Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?>? args = null)
    {
        var client = await ClientAsync();
        return await client.CallToolAsync(tool, args);
    }

    /// <summary>POST JSON-RPC bruto em /mcp, para conferir o 401 do contrato sem o cliente do SDK.</summary>
    private async Task<IFlurlResponse> RawToolsListAsync(string? bearer)
    {
        using var client = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();
        var request = client.Request("mcp")
            .WithHeader("Accept", "application/json, text/event-stream");
        if (bearer != null) request = request.WithHeader("Authorization", $"Bearer {bearer}");
        return await request.PostJsonAsync(new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } });
    }

    // ---------- Conexao e identidade ----------

    [Fact]
    public async Task Initialize_ShouldAnnounceAvabot_WithSingleAgentInstructions()
    {
        var client = await ClientAsync();

        client.ServerInfo.Name.Should().Be("avabot");
        client.ServerInstructions.Should().Contain("um unico agente");
    }

    [Fact]
    public async Task ToolsList_ShouldExposeTheAgentFunctions_WithoutAgentIdOrSecrets()
    {
        var client = await ClientAsync();
        var tools = await client.ListToolsAsync();

        tools.Select(t => t.Name).Should().BeEquivalentTo(ExpectedTools);
        tools.Select(t => t.Name).Should().NotContain(["listar_agentes", "criar_agente", "definir_agente_ativo"]);

        foreach (var tool in tools)
        {
            var schema = tool.ProtocolTool.InputSchema.GetRawText();
            schema.Should().NotContain("\"agentId\"", $"a ferramenta {tool.Name} nao recebe agente");
            foreach (var secret in SecretFieldNames)
                schema.Should().NotContain($"\"{secret}\"", $"a ferramenta {tool.Name} nao pode aceitar {secret}");
        }

        var destructive = tools.Where(t => t.ProtocolTool.Annotations?.DestructiveHint == true).Select(t => t.Name);
        destructive.Should().BeEquivalentTo(["desvincular_dataset_powerbi", "rejeitar_solicitacao_whatsapp", "remover_contato_whatsapp", "remover_documento"]);
    }

    [Fact]
    public async Task QuemSouEu_ShouldDescribeTheTokenAgent_AndTheToken()
    {
        var result = await CallAsync("quem_sou_eu");

        result.IsError.Should().NotBe(true, Text(result));
        var dados = Structured(result);
        dados.GetProperty("agente").GetProperty("id").GetInt64().Should().Be(_agent.AgentId);
        dados.GetProperty("agente").GetProperty("slug").GetString().Should().Be(_agent.Slug);
        dados.GetProperty("agente").GetProperty("plano").GetProperty("key").GetString().Should().Be("max");
        dados.GetProperty("token").GetProperty("nome").GetString().Should().Be(TokenName);
        Text(result).Should().NotContain(_token.Token);
    }

    [Fact]
    public async Task Calls_ShouldBeRecordedInTheUsageLog_WithTheTokenAsAuthor()
    {
        await CallAsync("quem_sou_eu");

        var page = (await Api($"agents/{_agent.AgentId}/mcp-logs").GetJsonAsync<ApiResult<McpLogPageResponse>>()).Dados!;

        page.Items.Should().Contain(i => i.FunctionName == "quem_sou_eu" && i.Source == "token" && i.Author == TokenName && i.Success);
    }

    [Fact]
    public async Task ObterAgente_ShouldIgnoreAnAgentIdArgument_AndReturnTheTokenAgent()
    {
        var other = await McpTokenApi.CreateAgentAsync(Api, "max");

        var result = await CallAsync("obter_agente", new() { ["agentId"] = other.AgentId });

        result.IsError.Should().NotBe(true, Text(result));
        Structured(result).GetProperty("agentId").GetInt64().Should().Be(_agent.AgentId);
    }

    [Fact]
    public async Task TokenOfAnotherAgent_ShouldSeeOnlyItsOwnDocuments()
    {
        var added = await CallAsync("adicionar_documento", new() { ["fileName"] = "isolamento", ["content"] = "# So do agente A" });
        added.IsError.Should().NotBe(true, Text(added));
        var fileId = Structured(added).GetProperty("knowledgeFileId").GetInt64();

        var otherAgent = await McpTokenApi.CreateAgentAsync(Api, "business");
        var otherToken = await CreateTokenAsync(otherAgent.AgentId, "Outro agente");
        await using var otherClient = await ConnectAsync(otherToken.Token);

        var list = await otherClient.CallToolAsync("listar_documentos");
        Structured(list).EnumerateArray().Select(d => d.GetProperty("knowledgeFileId").GetInt64()).Should().NotContain(fileId);

        var remove = await otherClient.CallToolAsync("remover_documento", new Dictionary<string, object?> { ["knowledgeFileId"] = fileId });
        remove.IsError.Should().BeTrue();
        Text(remove).Should().Be("Documento nao encontrado");
    }

    // ---------- Autenticacao ----------

    [Fact]
    public async Task RevokedToken_ShouldBeRefused_OnTheNextCall()
    {
        var created = await CreateTokenAsync(_agent.AgentId, "Para revogar");

        var before = await RawToolsListAsync(created.Token);
        before.StatusCode.Should().Be(200);

        await Api($"agents/{_agent.AgentId}/mcp-tokens/{created.AgentMcpTokenId}").DeleteAsync();

        var after = await RawToolsListAsync(created.Token);
        after.StatusCode.Should().Be(401);
        (await after.GetJsonAsync<ApiResult<object>>()).Mensagem.Should().Be(InvalidTokenMessage);
    }

    [Fact]
    public async Task LegacyAccountKey_ShouldGet401_WithTheGuidance()
    {
        var response = await RawToolsListAsync("avabot_mcp_AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_abcd");

        response.StatusCode.Should().Be(401);
        var body = await response.GetJsonAsync<ApiResult<object>>();
        body.Sucesso.Should().BeFalse();
        body.Mensagem.Should().Be(LegacyKeyMessage);
    }

    [Fact]
    public async Task TamperedToken_ShouldGetTheSame401_AsARevokedOne()
    {
        var last = _token.Token[^1] == 'A' ? 'B' : 'A';
        var tampered = _token.Token[..^1] + last;

        var response = await RawToolsListAsync(tampered);

        response.StatusCode.Should().Be(401);
        response.Headers.FirstOrDefault("WWW-Authenticate").Should().Contain("Bearer");
        (await response.GetJsonAsync<ApiResult<object>>()).Mensagem.Should().Be(InvalidTokenMessage);
    }

    [Fact]
    public async Task PanelJwt_ShouldNotAuthenticateMcp()
    {
        var login = await new FlurlClient(Settings.BaseUrl).Request("auth/login")
            .PostJsonAsync(new { email = Settings.Email, password = Settings.Password });
        var jwt = (await login.GetJsonAsync<JsonElement>()).GetProperty("dados").GetProperty("token").GetString();

        var response = await RawToolsListAsync(jwt);

        response.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task MissingHeader_ShouldGet401()
    {
        var response = await RawToolsListAsync(null);

        response.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task GetOnMcp_ShouldBeMethodNotAllowed_InStatelessMode()
    {
        using var client = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();
        var response = await client.Request("mcp")
            .WithHeader("Authorization", $"Bearer {_token.Token}")
            .WithHeader("Accept", "text/event-stream")
            .GetAsync();

        response.StatusCode.Should().Be(405);
    }

    // ---------- Agente ----------

    [Fact]
    public async Task Agent_GetAndUpdate_ShouldOperateTheTokenAgent()
    {
        var get = Structured(await CallAsync("obter_agente"));
        get.GetProperty("agentId").GetInt64().Should().Be(_agent.AgentId);
        get.GetProperty("hasAiApiKey").GetBoolean().Should().BeFalse();
        get.TryGetProperty("telegramBotToken", out _).Should().BeFalse();

        var updated = Structured(await CallAsync("atualizar_agente", new() { ["description"] = "Descricao nova" }));
        updated.GetProperty("description").GetString().Should().Be("Descricao nova");

        // Feature 027: o prompt fica em atualizar_modelos_ia.
        var ai = Structured(await CallAsync("atualizar_modelos_ia", new() { ["systemPrompt"] = "Tom mais formal." }));
        ai.GetProperty("systemPrompt").GetString().Should().Be("Tom mais formal.");

        // O painel ve o mesmo agente, com os mesmos dados.
        var panel = await (await Api($"agents/{_agent.AgentId}/ai-config").GetAsync()).GetJsonAsync<ApiResult<AiConfigResponse>>();
        panel.Dados!.SystemPrompt.Should().Be("Tom mais formal.");
    }

    [Fact]
    public async Task AtualizarAgente_WithASecretField_ShouldBeRefused_AndChangeNothing()
    {
        var refused = await CallAsync("atualizar_agente", new()
        {
            ["description"] = "NAO DEVE SER GRAVADO",
            ["openAIApiKey"] = "sk-teste"
        });

        refused.IsError.Should().BeTrue();
        Text(refused).Should().Contain("Credenciais").And.Contain("'openAIApiKey'").And.Contain("Nenhum campo desta chamada foi gravado");

        var after = Structured(await CallAsync("obter_agente"));
        after.GetProperty("description").GetString().Should().NotBe("NAO DEVE SER GRAVADO");
        after.GetProperty("hasAiApiKey").GetBoolean().Should().BeFalse();
    }

    // ---------- Conversas, logs e teste ----------

    [Fact]
    public async Task ListarSessoes_OfANewAgent_ShouldReturnAnEmptyPage()
    {
        var result = await CallAsync("listar_sessoes");

        result.IsError.Should().NotBe(true, Text(result));
        var page = Structured(result);
        page.GetProperty("items").GetArrayLength().Should().Be(0);
        page.GetProperty("total").GetInt32().Should().Be(0);
        page.GetProperty("page").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task ListarMensagens_OfAnUnknownSession_ShouldAnswerSessionNotFound()
    {
        var result = await CallAsync("listar_mensagens", new() { ["sessionId"] = 999999999 });

        result.IsError.Should().BeTrue();
        Text(result).Should().Be("Sessao nao encontrada");
    }

    [Fact]
    public async Task ListarConsultasBi_ShouldFilterByStatus_AndRejectAnUnknownOne()
    {
        var result = await CallAsync("listar_consultas_bi", new() { ["status"] = "error" });

        result.IsError.Should().NotBe(true, Text(result));
        Structured(result).GetProperty("items").GetArrayLength().Should().Be(0);

        var invalid = await CallAsync("listar_consultas_bi", new() { ["status"] = "falha" });
        invalid.IsError.Should().BeTrue();
        Text(invalid).Should().Be("Status invalido. Use success, error ou timeout");
    }

    [Fact]
    public async Task TestarAgente_ShouldAnswer_OrFailWithAReadableMessage()
    {
        var result = await CallAsync("testar_agente", new() { ["question"] = "Voces trocam produtos?" });

        if (result.IsError == true)
            Text(result).Should().NotContain("Erro interno ao executar");
        else
            Structured(result).TryGetProperty("assistantResponse", out _).Should().BeTrue();

        var invalidHistory = await CallAsync("testar_agente", new()
        {
            ["question"] = "Oi",
            ["history"] = new[] { new { role = "system", content = "x" } }
        });
        invalidHistory.IsError.Should().BeTrue();
        Text(invalidHistory).Should().Contain("Historico invalido: item 1 tem role 'system'");
    }

    // ---------- Power BI e canais ----------

    [Fact]
    public async Task ObterPowerBI_OfANewAgent_ShouldHaveNoCredentialAndNoSecretFields()
    {
        var result = await CallAsync("obter_powerbi");

        result.IsError.Should().NotBe(true, Text(result));
        var info = Structured(result);
        info.GetProperty("credentialConfigured").GetBoolean().Should().BeFalse();
        info.TryGetProperty("tenantId", out _).Should().BeFalse();
        info.TryGetProperty("clientId", out _).Should().BeFalse();
        info.TryGetProperty("clientSecretMasked", out _).Should().BeFalse();

        var enable = await CallAsync("definir_powerbi_ativo", new() { ["enabled"] = true });
        enable.IsError.Should().BeTrue();
        Text(enable).Should().Contain("credencial").And.Contain("painel");

        var tampered = await CallAsync("obter_powerbi", new() { ["tenantId"] = "1234" });
        tampered.IsError.Should().BeTrue();
        Text(tampered).Should().Contain("'tenantId'");
    }

    [Fact]
    public async Task Telegram_WithoutToken_ShouldReportNotConfigured_AndGuideOnWebhook()
    {
        var status = await CallAsync("obter_telegram");
        status.IsError.Should().NotBe(true, Text(status));
        Structured(status).GetProperty("botConfigured").GetBoolean().Should().BeFalse();

        var webhook = await CallAsync("registrar_webhook_telegram");
        webhook.IsError.Should().BeTrue();
        Text(webhook).Should().Contain("token").And.Contain("painel");
    }

    [Fact]
    public async Task ObterWhatsapp_ShouldAnswer_WithStatusOrAReadableError()
    {
        var result = await CallAsync("obter_whatsapp");

        if (result.IsError == true)
            Text(result).Should().StartWith("Nao foi possivel consultar o WhatsApp");
        else
            Structured(result).TryGetProperty("isConnected", out _).Should().BeTrue();
    }

    // ---------- Base de conhecimento ----------

    [Fact]
    public async Task KnowledgeLifecycle_AddListRemove_WithoutAgentId()
    {
        var added = await CallAsync("adicionar_documento", new()
        {
            ["fileName"] = "politica",
            ["content"] = "# Politica de trocas\n\nTrocas em ate 30 dias com nota fiscal."
        });
        added.IsError.Should().NotBe(true, Text(added));
        var doc = Structured(added);
        doc.GetProperty("fileName").GetString().Should().Be("politica.md");
        var fileId = doc.GetProperty("knowledgeFileId").GetInt64();

        var list = Structured(await CallAsync("listar_documentos"));
        list.EnumerateArray().Select(d => d.GetProperty("knowledgeFileId").GetInt64()).Should().Contain(fileId);

        // Pelo token nao ha confirmacao: o cliente MCP tem a propria aprovacao (destructiveHint).
        var removed = await CallAsync("remover_documento", new() { ["knowledgeFileId"] = fileId });
        removed.IsError.Should().NotBe(true, Text(removed));

        var after = Structured(await CallAsync("listar_documentos"));
        after.EnumerateArray().Select(d => d.GetProperty("knowledgeFileId").GetInt64()).Should().NotContain(fileId);

        var missing = await CallAsync("remover_documento", new() { ["knowledgeFileId"] = 999999999 });
        missing.IsError.Should().BeTrue();
        Text(missing).Should().Be("Documento nao encontrado");
    }
}
