using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services;

public class PowerBIToolProvider
{
    private readonly IAgentPowerBIConfigRepository<AgentPowerBIConfig> _configRepository;
    private readonly IPowerBIDatasetRepository<PowerBIDataset> _datasetRepository;
    private readonly IPowerBIQueryLogRepository<PowerBIQueryLog> _queryLogRepository;
    private readonly IPowerBIClient _powerBIClient;
    private readonly ISecretProtector _secretProtector;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PowerBIToolProvider> _logger;

    public PowerBIToolProvider(
        IAgentPowerBIConfigRepository<AgentPowerBIConfig> configRepository,
        IPowerBIDatasetRepository<PowerBIDataset> datasetRepository,
        IPowerBIQueryLogRepository<PowerBIQueryLog> queryLogRepository,
        IPowerBIClient powerBIClient,
        ISecretProtector secretProtector,
        IConfiguration configuration,
        ILogger<PowerBIToolProvider> logger)
    {
        _configRepository = configRepository;
        _datasetRepository = datasetRepository;
        _queryLogRepository = queryLogRepository;
        _powerBIClient = powerBIClient;
        _secretProtector = secretProtector;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<PowerBIToolset?> GetToolsetAsync(Agent agent, long? sessionId, string userQuestion)
    {
        // Feature 028: fora do plano o chat nao oferece as ferramentas; a configuracao fica guardada.
        if (!agent.PowerBIEnabled || !Plans.AgentPlanPolicy.Allows(_configuration, agent, PlanFeature.PowerBI))
            return null;

        var config = await _configRepository.GetByAgentIdAsync(agent.AgentId);
        if (config == null || string.IsNullOrEmpty(config.ClientSecretEncrypted))
            return null;

        var datasets = (await _datasetRepository.GetByAgentIdAsync(agent.AgentId))
            .Where(d => d.IsUsable)
            .ToList();

        if (datasets.Count == 0)
            return null;

        PowerBICredentials credentials;

        try
        {
            credentials = new PowerBICredentials
            {
                TenantId = config.TenantId,
                ClientId = config.ClientId,
                ClientSecret = _secretProtector.Unprotect(config.ClientSecretEncrypted)
            };
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning("Credenciais do Power BI do agente {AgentId} nao podem ser decodificadas: {Error}",
                agent.AgentId, ex.Message);
            return null;
        }

        return new PowerBIToolset(
            agent,
            credentials,
            datasets,
            sessionId,
            userQuestion,
            _powerBIClient,
            _queryLogRepository,
            GetInt("PowerBI:MaxRows", 100),
            GetInt("PowerBI:QueryTimeoutSeconds", 30),
            GetPositiveInt("PowerBI:MaxQueryAttempts", PowerBIToolset.DefaultMaxQueryAttempts),
            _logger);
    }

    private int GetInt(string key, int fallback) =>
        int.TryParse(_configuration[key], out var value) ? value : fallback;

    // Ausente, nao numerico, zero ou negativo: cai no padrao (data-model.md, validade da chave).
    private int GetPositiveInt(string key, int fallback)
    {
        var value = GetInt(key, fallback);
        return value > 0 ? value : fallback;
    }
}

public class PowerBIToolset
{
    public const string ListSchemaToolName = "listar_schema";
    public const string QueryToolName = "consultar_bi";

    // Categorias de contracts/powerbi-query-error.md.
    public const string CategoryDaxQuery = "dax_query";
    public const string CategoryTransientService = "transient_service";
    public const string CategoryAuthOrPermission = "authentication_or_permission";
    public const string CategoryAttemptLimit = "attempt_limit";

    public const int DefaultMaxQueryAttempts = 5;

    // O JSON das ferramentas e lido pelo modelo, nao por um navegador: sem escapar acentos e
    // aspas ("Tilápia", """), que custam tokens e atrapalham ler o diagnostico.
    private static readonly JsonSerializerOptions ModelJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly TimeSpan BackoffBase = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BackoffCeiling = TimeSpan.FromSeconds(30);

    private const string DatasetPermissionMessage =
        "Credenciais válidas, mas o aplicativo não tem permissão para consultar este dataset. " +
        "Conceda papel Contributor no workspace ou permissão Build no dataset e verifique a " +
        "configuração de tenant 'Dataset Execute Queries REST API'.";

    // Bloco de contracts/llm-tools.md, acrescentado ao system prompt quando ha tools (FR-022).
    public const string PromptAddendum =
        "DADOS DO POWER BI: Você tem acesso a ferramentas que consultam dados reais no Power BI.\n" +
        "QUANDO CONSULTAR\n" +
        "- Use as ferramentas quando a pergunta exigir números/dados; para outras perguntas use a base de conhecimento.\n" +
        "- Para perguntas que exigem dados do BI, consulte o dataset apropriado; não responda usando apenas conhecimento geral ou a base de conhecimento.\n" +
        "- Escolha o dataset pela descrição do catálogo. Antes da primeira consulta a um dataset, chame listar_schema.\n" +
        "- PERÍODO: se a pergunta não tiver nenhuma referência de tempo ('quanto exportamos de tilápia?', 'qual país mais exportamos?'), use o ÚLTIMO ANO COMPLETO (ano corrente menos 1), diga isso logo no início da resposta e ofereça outros períodos ao final. NÃO pergunte o período, NÃO some todos os anos e NÃO use o ano corrente parcial como padrão. Um ano citado ('em 2024') é período completo: use o ano inteiro sem perguntar se é o ano todo. Só pergunte quando a pergunta for de fato ambígua por outro motivo.\n" +
        "- Períodos relativos usam a DATA DE HOJE informada no prompt, nunca o ano do seu treinamento: 'últimos N anos' = os N anos completos anteriores ao ano corrente (ex.: em 2026, últimos 5 anos = 2021 a 2025); 'desde X' = de X até o ano corrente; 'este ano', 'até o mês atual' ou um ano citado igual ao corrente = ano corrente até o último mês com dados. O ano corrente é incompleto: antes de responder sobre ele, descubra o último mês carregado (MAX do ano e do mês na tabela de fatos) e diga até que mês os dados vão. Se um mês ou ano pedido vier vazio ou nulo, NÃO conclua que não há dados do ano: verifique o último mês carregado e, se o dataset usado não cobrir o período (ex.: a base internacional costuma estar meses atrasada), refaça a pergunta no dataset cuja descrição indicar cobertura do ano corrente. Nada disso exige pergunta ao usuário.\n" +
        "- NÃO pergunte unidade, escopo geográfico nem nível de detalhe: use os padrões indicados nas descrições do schema (ex.: peso líquido em kg/toneladas quando a pergunta fala em volume ou quantidade; o país indicado como padrão) e declare essas premissas na resposta. Primeira pessoa do plural ('exportamos', 'importamos', 'nossas vendas') refere-se ao país padrão do schema: não pergunte de que país se trata. Participação, percentual e 'maior parceiro' se medem em valor (US$), salvo pedido explícito de quantidade.\n" +
        "- Antes de escolher o dataset, confira na descrição do catálogo e nos valores de ano do schema se ele cobre o período da pergunta; se não cobrir, use outro dataset que cubra.\n" +
        "COMO ESCREVER A DAX\n" +
        "- Escreva consultas exclusivamente em DAX válido para Power BI. Não use sintaxe SQL, como SELECT, FROM, WHERE, LIMIT, OFFSET ou FETCH.\n" +
        "- A consulta deve começar com EVALUATE ou DEFINE. Para limitar linhas, use TOPN dentro da expressão DAX; nunca acrescente LIMIT ao final.\n" +
        "- Use apenas tabelas, colunas e medidas existentes no schema retornado por listar_schema, copiando os nomes exatamente como aparecem (ex.: 'Nome da Tabela'[Coluna], [Medida]); não encurte nem remova prefixos.\n" +
        "- Estrutura DAX: 'DEFINE' (opcional) aceita apenas VAR/MEASURE/TABLE/COLUMN e é seguido de EVALUATE; não existe RETURN no nível do DEFINE. Exemplo: DEFINE VAR _ano = 2025 EVALUATE TOPN(10, SUMMARIZECOLUMNS('T'[Col], \"Total\", SUM('T'[Valor])), [Total], DESC).\n" +
        "- Nomes de VAR e de colunas calculadas só com letras ASCII sem acento, dígitos e _ (ex.: _produto, Valor_USD); acentos em identificadores quebram a consulta.\n" +
        "- Peça o resultado já no formato da resposta: um total vem de ROW/CALCULATE, uma lista vem de SUMMARIZECOLUMNS/TOPN. NUNCA some, subtraia ou calcule de cabeça a partir de linhas devolvidas; se precisar do total e do detalhe, peça os dois na consulta.\n" +
        "- Filtros entram SEMPRE como argumentos de CALCULATE ou de SUMMARIZECOLUMNS ('Dim'[Col] = \"x\", 'Calendar'[Year] = 2024, FILTER(VALUES('Dim'[Col]), ...)). Depois de fechar a expressão do EVALUATE só pode vir ORDER BY: não existe WHERE nem FILTER solto depois de SUMMARIZECOLUMNS ou ROW.\n" +
        "- Para filtrar a tabela de fatos por uma dimensão, filtre a coluna da dimensão (como acima). Nunca compare coluna de outra tabela dentro de um FILTER sobre a tabela de fatos: isso gera o erro 'a single value for column ... cannot be determined'.\n" +
        "- NUNCA use FILTER('Tabela de fatos', condição) como filtro de CALCULATE ou SUMMARIZECOLUMNS, mesmo com várias condições ou lista de anos: não dá erro, mas anula o agrupamento e todas as linhas saem iguais. Intervalo de anos entra como argumento direto: 'T'[Ano] IN {2021, 2022, 2023} ou 'T'[Ano] >= 2021 && 'T'[Ano] <= 2025 (uma única coluna por condição).\n" +
        "- Ao agrupar por uma coluna em SUMMARIZECOLUMNS (ex.: 'Calendar'[Year]), NÃO filtre essa mesma coluna dentro do CALCULATE da medida: o filtro substitui o agrupamento e todas as linhas saem com o mesmo total. O intervalo entra como argumento de filtro do próprio SUMMARIZECOLUMNS, ex.: SUMMARIZECOLUMNS('Calendar'[Year], FILTER(VALUES('Calendar'[Year]), 'Calendar'[Year] IN {2023, 2024}), \"kg\", CALCULATE(...sem filtro de ano...)).\n" +
        "- Para COMPARAR períodos ou categorias (ex.: 2023 x 2024), use o padrão mais seguro: EVALUATE ROW(\"kg_2023\", CALCULATE(SUM(...), <filtros>, 'Calendar'[Year] = 2023), \"kg_2024\", CALCULATE(SUM(...), <filtros>, 'Calendar'[Year] = 2024)). Errado: SUMMARIZECOLUMNS('T'[Ano], \"kg\", CALCULATE(SUM(...), 'T'[Ano] IN {2023, 2024})) ou com 'T'[Ano] = 2023 || 'T'[Ano] = 2024 dentro do CALCULATE.\n" +
        "- Linhas com valores idênticos num agrupamento (ex.: todos os anos com o mesmo total) indicam que um filtro dentro do CALCULATE anulou o agrupamento: reescreva com o padrão ROW acima (ou tire o filtro da coluna agrupada de dentro do CALCULATE) e consulte de novo. Não conclua que 'os dados não estão disponíveis'.\n" +
        "- Em TOPN, ordene por uma coluna ou medida e use DESC ou ASC; nunca ordene por constante (empates devolvem todas as linhas). Respeite o tipo da coluna no schema (Text compara com texto entre aspas).\n" +
        "- Medidas são expressões, nunca colunas de agrupamento. Para um valor único: EVALUATE ROW(\"Valor\", CALCULATE([Medida], 'Dim'[Col] = \"x\", 'Calendar'[Year] = 2024)). Por categoria: SUMMARIZECOLUMNS('Dim'[Col], \"Valor\", [Medida]).\n" +
        "- As descrições do schema (filtros obrigatórios, chaves, valores padrão) prevalecem sobre o seu conhecimento geral: siga-as à risca.\n" +
        "- Antes de enviar a consulta, confira item por item que ela contém um filtro para CADA elemento da pergunta: período, país, fluxo (exportação/importação), produto e os filtros obrigatórios do schema. Uma VAR declarada e não usada não filtra nada.\n" +
        "- Leia a fórmula de cada medida no schema para saber que filtros ela já aplica, e use os relacionamentos do schema para filtrar a tabela de fatos pelas dimensões.\n" +
        "- NUNCA escreva códigos de produto, país ou categoria de memória (ex.: códigos SH/NCM, códigos de país): filtre países, estados, portos e categorias pelo NOME na coluna de nome da tabela de dimensão (ex.: 'Países'[NO_PAIS] = \"Estados Unidos\"), e produtos pelos valores listados no schema ou pela descrição com CONTAINSSTRING, ex.: FILTER(VALUES('Dim'[Descrição]), CONTAINSSTRING('Dim'[Descrição], \"radical\")), tentando também sem acento ou em inglês. Não liste a tabela inteira. Na resposta, cite os produtos ou categorias incluídos pelo nome, em linguagem simples.\n" +
        "- Se a dúvida for sobre como o dado está modelado (qual coluna, código ou valor representa algo), investigue com as ferramentas usando as tentativas restantes; só pergunte ao usuário o que depende da intenção dele.\n" +
        "DEPOIS DA CONSULTA\n" +
        "- Se consultar_bi devolver erro com queryMayBeCorrected true, corrija a DAX com base em message, errorCode e responseBody do diagnóstico e tente de novo, usando apenas tabelas, colunas e medidas do schema. Enquanto attemptNumber for menor que maxAttempts é PROIBIDO desistir ou devolver uma pergunta ao usuário por causa do erro. Não troque a pergunta nem invente correção fora do diagnóstico.\n" +
        "- Se queryMayBeCorrected for false (autenticação, permissão ou limite de tentativas esgotado), NÃO reenvie a consulta: diga apenas que não foi possível obter os dados no momento e sugira tentar de novo mais tarde, sem explicar a causa técnica.\n" +
        "- Se o resultado vier com um campo 'warning', trate-o como erro a corrigir: siga a instrução do aviso, reescreva a consulta e consulte de novo antes de responder.\n" +
        "- Falhas temporárias já foram repetidas automaticamente; você não precisa insistir nelas.\n" +
        "- Antes de responder, confira a ordem de grandeza: se o número parecer implausível para o escopo (ex.: milhões de toneladas de um produto para um único país), revise os filtros (cenário, parceiro, país, fluxo, produto) e consulte de novo.\n" +
        "- Use SOMENTE valores retornados pelas ferramentas. NUNCA invente ou estime números. Numa conversa, mantenha as mesmas premissas, filtros e códigos das respostas anteriores.\n" +
        "- Responda em texto; pode usar listas destacando os principais valores. NÃO use tabelas. Diga as premissas adotadas em linguagem de negócio (período, país, fluxo, unidade, produtos incluídos). Se houver muitas linhas, resuma (totais, maiores e menores valores).\n" +
        "COMO FALAR COM O USUÁRIO\n" +
        "- O usuário é uma pessoa de negócio e não sabe (nem precisa saber) como os dados são armazenados. NUNCA mencione na resposta termos técnicos ou internos: BI, Power BI, dataset, base de dados, tabela, coluna, medida, schema, dimensão, DAX, consulta, query, ferramenta, códigos SH/SH6/SH4/NCM, nomes de colunas ou tabelas, CIF/FOB, cenário, parceiro, declarante, filtro, agregação, linhas, registros, nulos, erro de consulta ou de modelo. Fale em \"nossos dados\" ou simplesmente apresente os números.\n" +
        "- Traduza o vocabulário dos dados para o do usuário: \"exportações brasileiras\", \"importações do Brasil\", \"país de destino\", \"país de origem\", \"peso em toneladas\", \"valor em dólares\", \"produtos como filés de tilápia\". Códigos de produto só se o usuário pedir.\n" +
        "- Não peça ao usuário que informe códigos, nomes de colunas, categorias internas ou critérios técnicos (ex.: \"qual SH6?\", \"CIF ou FOB?\", \"qual recorte?\"); decida você pelos padrões do schema e declare a premissa em linguagem simples. Só pergunte o que depende da intenção dele (ex.: exportação ou importação, quando a frase realmente não deixa claro).\n" +
        "- Quando não conseguir obter os dados, diga em uma frase que não foi possível consultar essa informação agora, sem citar o motivo técnico, e ofereça o contato indicado no prompt do agente, se houver um.";

    private readonly Agent _agent;
    private readonly PowerBICredentials _credentials;
    private readonly List<PowerBIDataset> _datasets;
    private readonly long? _sessionId;
    private readonly string _userQuestion;
    private readonly IPowerBIClient _powerBIClient;
    private readonly IPowerBIQueryLogRepository<PowerBIQueryLog> _queryLogRepository;
    private readonly int _maxRows;
    private readonly int _queryTimeoutSeconds;
    private readonly ILogger _logger;
    private readonly Random _jitter = new();

    // Orcamento por mensagem: execucoes reais de consultar_bi (inicial + replays + DAX corrigida).
    private int _queryAttempts;

    // Calibracao 015: datasets cujo schema o modelo ja leu nesta mensagem, e o schema em si,
    // para validar a DAX antes de gastar uma tentativa no Power BI.
    private readonly HashSet<long> _listedSchemas = new();
    private readonly Dictionary<long, PowerBISchema> _schemaCache = new();

    internal PowerBIToolset(
        Agent agent,
        PowerBICredentials credentials,
        List<PowerBIDataset> datasets,
        long? sessionId,
        string userQuestion,
        IPowerBIClient powerBIClient,
        IPowerBIQueryLogRepository<PowerBIQueryLog> queryLogRepository,
        int maxRows,
        int queryTimeoutSeconds,
        int maxQueryAttempts,
        ILogger logger)
    {
        _agent = agent;
        _credentials = credentials;
        _datasets = datasets;
        _sessionId = sessionId;
        _userQuestion = userQuestion;
        _powerBIClient = powerBIClient;
        _queryLogRepository = queryLogRepository;
        _maxRows = maxRows;
        _queryTimeoutSeconds = queryTimeoutSeconds;
        MaxQueryAttempts = maxQueryAttempts > 0 ? maxQueryAttempts : DefaultMaxQueryAttempts;
        _logger = logger;

        var datasetEnum = BuildDatasetEnum();

        Definitions = new List<ChatToolDefinition>
        {
            new()
            {
                Name = ListSchemaToolName,
                Description = "Retorna tabelas, colunas (com tipo) e medidas de um dataset do Power BI. " +
                    $"Chame antes da primeira consulta a um dataset. Datasets disponíveis:\n{BuildCatalog()}",
                ParametersJsonSchema = "{\"type\":\"object\",\"properties\":{\"dataset\":{\"type\":\"string\",\"enum\":"
                    + datasetEnum + "}},\"required\":[\"dataset\"],\"additionalProperties\":false}"
            },
            new()
            {
                Name = QueryToolName,
                Description = "Executa uma consulta somente leitura escrita exclusivamente em DAX válido (deve começar com EVALUATE ou DEFINE; não use sintaxe SQL como LIMIT). " +
                    $"Use TOPN dentro da expressão DAX para limitar linhas. Prefira agregações (SUMMARIZECOLUMNS) e TOPN; " +
                    $"o resultado é limitado a {maxRows} linhas.",
                ParametersJsonSchema = "{\"type\":\"object\",\"properties\":{\"dataset\":{\"type\":\"string\",\"enum\":"
                    + datasetEnum + "},\"dax\":{\"type\":\"string\",\"description\":\"Consulta DAX completa\"}}" +
                    ",\"required\":[\"dataset\",\"dax\"],\"additionalProperties\":false}"
            }
        };
    }

    public IReadOnlyList<ChatToolDefinition> Definitions { get; }

    /// <summary>Nomes dos datasets oferecidos ao modelo, na ordem do catalogo.</summary>
    public IReadOnlyList<string> DatasetNames => _datasets.Select(d => d.Name).ToList();

    /// <summary>Limite de execucoes de consultar_bi por mensagem; ChatService usa isso para dimensionar o loop de tools.</summary>
    public int MaxQueryAttempts { get; }

    /// <summary>Chamadas de tool que o loop OpenAI precisa permitir: o orcamento BI mais a leitura auxiliar de schema.</summary>
    public int ModelToolCallBudget => MaxQueryAttempts + 1;

    public string SystemPromptAddendum => PromptAddendum;

    public List<AgentTestPowerBIQueryInfo> ExecutedQueries { get; } = new();

    public async Task<string> ExecuteAsync(ChatToolCall toolCall, CancellationToken cancellationToken)
    {
        try
        {
            return toolCall.Name switch
            {
                ListSchemaToolName => await ExecuteListSchemaAsync(toolCall.ArgumentsJson, cancellationToken),
                QueryToolName => await ExecuteQueryAsync(toolCall.ArgumentsJson, cancellationToken),
                _ => await FailAsync(null, toolCall.Name, null, $"Ferramenta desconhecida: {toolCall.Name}", cancellationToken)
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Nunca lancar para o loop de tools: a conversa continua (FR-026).
            return ErrorJson(Sanitize(ex.Message));
        }
    }

    private async Task<string> ExecuteListSchemaAsync(string argumentsJson, CancellationToken cancellationToken)
    {
        var dataset = ResolveDataset(argumentsJson, out var resolveError);

        if (dataset == null)
            return await FailAsync(null, ListSchemaToolName, null, resolveError!, cancellationToken);

        var schema = PowerBISchema.Deserialize(dataset.SchemaJson);

        if (schema == null)
        {
            const string message = "Schema deste dataset está corrompido. Gere o schema novamente pelo painel.";
            return await FailAsync(dataset, ListSchemaToolName, null, message, cancellationToken);
        }

        var text = RenderSchemaText(dataset, schema);

        _listedSchemas.Add(dataset.PowerBIDatasetId);
        _schemaCache[dataset.PowerBIDatasetId] = schema;

        // Regra 5 de contracts/llm-tools.md: listar_schema tambem e registrado, com duracao ~0.
        await WriteLogAsync(dataset, ListSchemaToolName, null, 0, PowerBIQueryStatus.Success,
            null, schema.Tables.Count, false);

        ExecutedQueries.Add(new AgentTestPowerBIQueryInfo
        {
            ToolName = ListSchemaToolName,
            DatasetName = dataset.Name,
            DurationMs = 0,
            RowCount = schema.Tables.Count,
            Success = true,
            ResultPreview = text
        });

        return text;
    }

    private async Task<string> ExecuteQueryAsync(string argumentsJson, CancellationToken cancellationToken)
    {
        var dataset = ResolveDataset(argumentsJson, out var resolveError);

        if (dataset == null)
            return await FailLocalQueryAsync(null, null, resolveError!);

        var dax = ReadDaxArgument(argumentsJson);

        // Guarda 1: sem o schema o modelo inventa nomes de tabela; a rejeicao e local e nao conta no limite.
        if (!_listedSchemas.Contains(dataset.PowerBIDatasetId))
        {
            return await FailLocalQueryAsync(dataset, dax,
                $"Chame listar_schema para o dataset '{dataset.ToolKey}' antes de consultar_bi: a consulta precisa usar " +
                "os nomes exatos de tabelas, colunas e valores do schema. Esta tentativa não contou no limite.");
        }

        if (string.IsNullOrWhiteSpace(dax) || !StartsWithQueryKeyword(dax))
        {
            return await FailLocalQueryAsync(dataset, dax,
                "A consulta DAX deve começar com EVALUATE ou DEFINE. Não use sintaxe SQL (SELECT, FROM, LIMIT); " +
                "para limitar linhas use TOPN dentro da expressão DAX.");
        }

        // Guarda 2: literal que nao existe na coluna (ex.: apresentacao do produto filtrada na coluna de fluxo).
        var literalProblem = ValidateLiterals(dax, _schemaCache.GetValueOrDefault(dataset.PowerBIDatasetId));
        if (literalProblem != null)
            return await FailLocalQueryAsync(dataset, dax, literalProblem);

        QueryFailure? lastFailure = null;

        // D3: o orcamento conta execucoes reais de consultar_bi (inicial, replays e DAX corrigida).
        while (_queryAttempts < MaxQueryAttempts)
        {
            _queryAttempts++;

            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(TimeSpan.FromSeconds(_queryTimeoutSeconds));

            var stopwatch = Stopwatch.StartNew();

            try
            {
                var queryResult = await _powerBIClient.ExecuteQueryAsync(
                    _credentials, dataset.WorkspaceId, dataset.DatasetId, dax, timeoutSource.Token);

                stopwatch.Stop();
                return await CompleteQueryAsync(dataset, dax, queryResult, (int)stopwatch.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Cancelamento do usuario nao e falha transitaria: nao gera nova tentativa (plan:2).
                throw;
            }
            catch (OperationCanceledException)
            {
                stopwatch.Stop();
                lastFailure = QueryFailure.OfTimeout((int)stopwatch.ElapsedMilliseconds,
                    $"A consulta excedeu {_queryTimeoutSeconds} segundos.");
            }
            catch (PowerBIApiException ex)
            {
                stopwatch.Stop();
                lastFailure = Classify(ex, (int)stopwatch.ElapsedMilliseconds);
            }

            // Cada requisicao que falha tem registro proprio, inclusive os replays transitarios.
            await RecordFailureAsync(dataset, dax, lastFailure);

            if (!lastFailure.Transient)
                return QueryErrorJson(lastFailure, CanModelCorrect(lastFailure));

            if (_queryAttempts >= MaxQueryAttempts)
                break;

            await Task.Delay(NextDelay(lastFailure.RetryAfter), cancellationToken);
        }

        // Sem orcamento: nenhuma outra requisicao e enviada ao Power BI, e o modelo nao e convidado a corrigir.
        var limitFailure = lastFailure ?? QueryFailure.OfLimitReached(
            $"O limite de {MaxQueryAttempts} execucoes da consulta foi atingido; nenhuma nova requisicao foi enviada.");

        return QueryErrorJson(limitFailure with { Category = CategoryAttemptLimit }, queryMayBeCorrected: false);
    }

    private async Task<string> CompleteQueryAsync(
        PowerBIDataset dataset, string dax, PowerBIQueryResult queryResult, int durationMs)
    {
        var rows = queryResult.Rows;
        var truncated = rows.Count > _maxRows;

        if (truncated)
            rows = rows.GetRange(0, _maxRows);

        var payload = new Dictionary<string, object?>
        {
            ["columns"] = queryResult.Columns,
            ["rows"] = rows,
            ["rowCount"] = rows.Count,
            ["truncated"] = truncated
        };

        // Calibracao 015: agrupar por uma coluna e filtra-la dentro do CALCULATE anula o
        // agrupamento sem dar erro; o aviso vira diagnostico concreto para o modelo corrigir.
        var warning = DetectIdenticalRows(queryResult.Columns, rows);
        if (warning != null)
            payload["warning"] = warning;

        var json = JsonSerializer.Serialize(payload, ModelJson);

        await WriteLogAsync(dataset, QueryToolName, dax, durationMs,
            PowerBIQueryStatus.Success, null, rows.Count, truncated);

        ExecutedQueries.Add(new AgentTestPowerBIQueryInfo
        {
            ToolName = QueryToolName,
            DatasetName = dataset.Name,
            Query = dax,
            DurationMs = durationMs,
            RowCount = rows.Count,
            Truncated = truncated,
            Success = true,
            ResultPreview = json
        });

        return json;
    }

    /// <summary>
    /// Duas ou mais linhas em que todas as colunas de medida ("[nome]", sem tabela) repetem os
    /// mesmos numeros enquanto ha coluna de agrupamento ("Tabela[Coluna]"): quase sempre um filtro
    /// na coluna agrupada dentro do CALCULATE (ex.: agrupar por ano e filtrar 'T'[Ano] IN {...}
    /// na medida), que substitui o agrupamento e repete o total em todas as linhas.
    /// </summary>
    public static string? DetectIdenticalRows(IReadOnlyList<string> columns, List<List<object?>> rows)
    {
        if (rows.Count < 2 || columns.Count == 0)
            return null;

        var measureColumns = Enumerable.Range(0, columns.Count).Where(i => columns[i].StartsWith('[')).ToList();
        if (measureColumns.Count == 0 || measureColumns.Count == columns.Count)
            return null;

        foreach (var column in measureColumns)
        {
            var values = rows.Select(r => column < r.Count ? r[column] : null).ToList();

            if (!values.All(v => v is long or double or int or decimal))
                return null;

            var first = Convert.ToDouble(values[0]);
            if (values.Any(v => Convert.ToDouble(v) != first))
                return null;
        }

        return $"ATENÇÃO: as {rows.Count} linhas têm exatamente os mesmos valores nas medidas. Isso quase sempre " +
               "significa que a coluna usada no agrupamento foi filtrada dentro do CALCULATE da medida (ex.: agrupar por " +
               "'T'[Ano] e usar 'T'[Ano] IN {...} ou >= / <= dentro do CALCULATE), o que anula o agrupamento. Corrija: " +
               "mova esse filtro para argumento do SUMMARIZECOLUMNS, ex.: FILTER(VALUES('T'[Ano]), 'T'[Ano] IN {...}), " +
               "ou use ROW com um CALCULATE por valor, e consulte de novo antes de responder. Não interprete este " +
               "resultado como 'valores estáveis' nem como 'dados indisponíveis'.";
    }
    private static readonly System.Text.RegularExpressions.Regex VarListPattern = new(
        @"\bVAR\s+(\w+)\s*=\s*(\{[^}]*\}|""(?:[^""]|"""")*"")",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex LiteralFilterPattern = new(
        @"'((?:[^']|'')+)'\s*\[([^\]]+)\]\s*(=|\bIN\b)\s*(\{[^}]*\}|""(?:[^""]|"""")*""|\w+)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex StringLiteralPattern = new(
        @"""((?:[^""]|"""")*)""", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// Confere os filtros 'Tabela'[Coluna] = "x" / IN {...} contra os valores conhecidos da coluna
    /// (lista completa quando o schema a traz). Devolve a mensagem do problema, ou null.
    /// Erro tipico da calibracao: filtrar a apresentacao do produto na coluna de fluxo com o mesmo nome.
    /// </summary>
    public static string? ValidateLiterals(string dax, PowerBISchema? schema)
    {
        if (schema == null)
            return null;

        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match variable in VarListPattern.Matches(dax))
            variables[variable.Groups[1].Value] = variable.Groups[2].Value;

        foreach (System.Text.RegularExpressions.Match filter in LiteralFilterPattern.Matches(dax))
        {
            var tableName = filter.Groups[1].Value.Replace("''", "'");
            var columnName = filter.Groups[2].Value;
            var operand = filter.Groups[4].Value;

            if (!operand.StartsWith('{') && !operand.StartsWith('"'))
            {
                if (!variables.TryGetValue(operand, out var resolved))
                    continue;
                operand = resolved;
            }

            var literals = StringLiteralPattern.Matches(operand)
                .Select(m => m.Groups[1].Value.Replace("\"\"", "\""))
                .ToList();

            if (literals.Count == 0)
                continue;

            var table = schema.Tables.FirstOrDefault(t => string.Equals(t.Name, tableName, StringComparison.OrdinalIgnoreCase));
            var column = table?.Columns.FirstOrDefault(c => string.Equals(c.Name, columnName, StringComparison.OrdinalIgnoreCase));

            if (column?.SampleValues is not { Count: > 0 } known)
                continue;

            var missing = literals.Where(l => !known.Contains(l, StringComparer.OrdinalIgnoreCase)).Distinct().ToList();
            if (missing.Count == 0)
                continue;

            var message = $"Valor(es) {string.Join(", ", missing.Select(m => $"\"{m}\""))} não existe(m) na coluna " +
                          $"{QuoteTable(table!.Name)}{QuoteMember(column.Name)}. Valores existentes: " +
                          $"{string.Join(", ", known.Select(v => $"\"{v}\""))}.";

            var elsewhere = schema.Tables
                .SelectMany(t => t.Columns.Select(c => (Table: t, Column: c)))
                .Where(x => x.Column != column && x.Column.SampleValues != null
                    && missing.All(m => x.Column.SampleValues.Contains(m, StringComparer.OrdinalIgnoreCase)))
                .Select(x => QuoteTable(x.Table.Name) + QuoteMember(x.Column.Name))
                .ToList();

            if (elsewhere.Count > 0)
                message += $" Esses valores existem em {string.Join(" e ", elsewhere)}: filtre essa coluna no lugar.";

            return message + " Esta tentativa não contou no limite.";
        }

        return null;
    }

    private static QueryFailure Classify(PowerBIApiException ex, int durationMs)
    {
        var transient = ex.StatusCode is 429 or 0 || ex.StatusCode >= 500;

        if (IsPermissionError(ex))
        {
            return QueryFailure.Of(CategoryAuthOrPermission, PowerBIQueryStatus.Error, durationMs,
                DatasetPermissionMessage, ex.StatusCode, ex.ErrorCode, ex.ResponseBody, null, transient: false);
        }

        if (transient)
        {
            return QueryFailure.Of(CategoryTransientService,
                ex.StatusCode == 0 ? PowerBIQueryStatus.Timeout : PowerBIQueryStatus.Error,
                durationMs, ex.Message, ex.StatusCode == 0 ? null : ex.StatusCode, ex.ErrorCode,
                ex.ResponseBody, ex.RetryAfter, transient: true);
        }

        return QueryFailure.Of(CategoryDaxQuery, PowerBIQueryStatus.Error, durationMs,
            ex.Message, ex.StatusCode, ex.ErrorCode, ex.ResponseBody, null, transient: false);
    }

    private static bool CanModelCorrect(QueryFailure failure) =>
        failure.Category == CategoryDaxQuery;

    private async Task<string> FailLocalQueryAsync(
        PowerBIDataset? dataset, string? dax, string message)
    {
        var failure = QueryFailure.Of(CategoryDaxQuery, PowerBIQueryStatus.Error, 0,
            message, null, null, null, null, transient: false);

        // Rejeicao local nao enviou requisicao: nao consome orcamento, mas fica no historico.
        await RecordFailureAsync(dataset, dax, failure);

        return QueryErrorJson(failure, queryMayBeCorrected: true);
    }

    private async Task RecordFailureAsync(PowerBIDataset? dataset, string? dax, QueryFailure failure)
    {
        var diagnostic = BuildDiagnostic(failure, queryMayBeCorrected: CanModelCorrect(failure));

        await WriteLogAsync(dataset, QueryToolName, dax, failure.DurationMs,
            failure.Status, JsonSerializer.Serialize(diagnostic, ModelJson), null, false);

        ExecutedQueries.Add(new AgentTestPowerBIQueryInfo
        {
            ToolName = QueryToolName,
            DatasetName = dataset?.Name,
            Query = dax,
            DurationMs = failure.DurationMs,
            Success = false,
            Error = failure.Diagnosis
        });
    }

    private object BuildDiagnostic(QueryFailure failure, bool queryMayBeCorrected) => new
    {
        category = failure.Category,
        statusCode = failure.StatusCode,
        errorCode = failure.ErrorCode,
        // O corpo integral so e exposto depois da redacao: o cliente ja limpa, mas o
        // executor e a ultima barreira antes do modelo e do historico (FR-027).
        message = Sanitize(failure.Diagnosis),
        responseBody = failure.ResponseBody == null ? null : Sanitize(failure.ResponseBody),
        attemptNumber = _queryAttempts,
        maxAttempts = MaxQueryAttempts,
        queryMayBeCorrected
    };

    private string QueryErrorJson(QueryFailure failure, bool queryMayBeCorrected) =>
        JsonSerializer.Serialize(new { error = BuildDiagnostic(failure, queryMayBeCorrected) }, ModelJson);

    private TimeSpan NextDelay(TimeSpan? retryAfter)
    {
        // 429: respeita o tempo indicado pelo servico. 5xx/rede: exponencial com jitter e teto de 30s.
        if (retryAfter.HasValue)
            return retryAfter.Value > TimeSpan.Zero ? retryAfter.Value : TimeSpan.Zero;

        var steps = Math.Max(0, _queryAttempts - 1);
        var ceiling = BackoffBase * Math.Pow(2, Math.Min(steps, 10));
        var capped = ceiling > BackoffCeiling ? BackoffCeiling : ceiling;

        return TimeSpan.FromMilliseconds(capped.TotalMilliseconds * (0.5 + _jitter.NextDouble() * 0.5));
    }

    private async Task<string> FailAsync(
        PowerBIDataset? dataset,
        string toolName,
        string? query,
        string message,
        CancellationToken cancellationToken,
        PowerBIQueryStatus status = PowerBIQueryStatus.Error,
        int durationMs = 0)
    {
        await WriteLogAsync(dataset, toolName, query, durationMs, status, message, null, false);

        ExecutedQueries.Add(new AgentTestPowerBIQueryInfo
        {
            ToolName = toolName,
            DatasetName = dataset?.Name,
            Query = query,
            DurationMs = durationMs,
            Success = false,
            Error = message
        });

        return ErrorJson(Sanitize(message));
    }

    private static string? ReadDaxArgument(string argumentsJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            if (doc.RootElement.TryGetProperty("dax", out var dax) && dax.ValueKind == JsonValueKind.String)
                return dax.GetString();
        }
        catch (JsonException)
        {
            // argumento invalido: trata como ausencia de dax
        }

        return null;
    }

    private PowerBIDataset? ResolveDataset(string argumentsJson, out string? error)
    {
        error = null;

        string? key = null;

        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            if (doc.RootElement.TryGetProperty("dataset", out var datasetElement)
                && datasetElement.ValueKind == JsonValueKind.String)
                key = datasetElement.GetString();
        }
        catch (JsonException)
        {
            error = "Argumentos da ferramenta não são um JSON válido.";
            return null;
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            error = "Informe o dataset.";
            return null;
        }

        var dataset = _datasets.FirstOrDefault(d => string.Equals(d.ToolKey, key, StringComparison.Ordinal));

        if (dataset == null)
            error = "Dataset não disponível para este agente.";

        return dataset;
    }

    private static bool IsPermissionError(PowerBIApiException ex) =>
        ex.StatusCode is 401 or 403 or 404 || ex.ErrorCode == "PowerBIEntityNotFound";

    // Defesa extra alem da API ser somente leitura (regra 2 de contracts/llm-tools.md).
    private static bool StartsWithQueryKeyword(string dax)
    {
        var text = dax.TrimStart();

        while (true)
        {
            if (text.StartsWith("//") || text.StartsWith("--"))
            {
                var lineBreak = text.IndexOf('\n');
                if (lineBreak < 0) return false;
                text = text[(lineBreak + 1)..].TrimStart();
            }
            else if (text.StartsWith("/*"))
            {
                var end = text.IndexOf("*/", StringComparison.Ordinal);
                if (end < 0) return false;
                text = text[(end + 2)..].TrimStart();
            }
            else
            {
                break;
            }
        }

        return text.StartsWith("EVALUATE", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("DEFINE", StringComparison.OrdinalIgnoreCase);
    }

    private static string RenderSchemaText(PowerBIDataset dataset, PowerBISchema schema)
    {
        var sb = new StringBuilder();
        sb.Append("Dataset: ").AppendLine(dataset.Name);
        sb.AppendLine("Nomes já no formato de referência DAX: copie-os exatamente, com aspas e colchetes.");

        foreach (var table in schema.Tables)
        {
            // Nome com espaco ("public ABIPESCA_COMTRADE") sem aspas parecia "tabela public X"
            // e o modelo descartava o prefixo; a forma citada nao deixa ambiguidade.
            sb.Append("Tabela ").Append(QuoteTable(table.Name));

            var tableDescription = table.UserDescription ?? table.Description;
            if (!string.IsNullOrWhiteSpace(tableDescription))
                sb.Append(" — ").Append(tableDescription);

            sb.AppendLine();

            if (table.Columns.Count > 0)
                sb.Append("  Colunas: ")
                  .AppendLine(string.Join("; ", table.Columns.Select(DescribeColumn)));

            if (table.Measures.Count > 0)
            {
                // Uma por linha: a formula mostra quais filtros a medida ja aplica.
                sb.AppendLine("  Medidas (use como expressão, nunca como coluna de agrupamento):");
                foreach (var measure in table.Measures)
                    sb.Append("    ").AppendLine(DescribeMeasure(measure));
            }
        }

        if (schema.Relationships.Count > 0)
        {
            // Sem isto o modelo nao sabe que filtrar uma dimensao (ex.: SH6) afeta a tabela de fatos.
            sb.AppendLine("Relacionamentos (filtrar a tabela da direita filtra a da esquerda):");
            foreach (var relationship in schema.Relationships)
            {
                sb.Append("  ")
                  .Append(QuoteTable(relationship.FromTable)).Append(QuoteMember(relationship.FromColumn))
                  .Append(" → ")
                  .Append(QuoteTable(relationship.ToTable)).Append(QuoteMember(relationship.ToColumn));

                if (!relationship.IsActive)
                    sb.Append(" (inativo; só vale com USERELATIONSHIP)");

                sb.AppendLine();
            }
        }

        return sb.ToString().TrimEnd();
    }

    private static string DescribeColumn(PowerBISchemaColumn column)
    {
        var text = QuoteMember(column.Name);

        if (!string.IsNullOrWhiteSpace(column.DataType))
            text += $" ({column.DataType})";

        var description = column.UserDescription ?? column.Description;
        if (!string.IsNullOrWhiteSpace(description))
            text += $" — {description}";

        if (column.SampleValues is { Count: > 0 })
            text += " — valores: " + string.Join(", ", column.SampleValues.Select(v => $"\"{v.Replace("\"", "\"\"")}\""));

        return text;
    }

    private const int MaxExpressionLength = 400;

    private static string DescribeMeasure(PowerBISchemaMeasure measure)
    {
        var text = QuoteMember(measure.Name);

        var description = measure.UserDescription ?? measure.Description;
        if (!string.IsNullOrWhiteSpace(description))
            text += $" — {description}";

        if (!string.IsNullOrWhiteSpace(measure.Expression))
        {
            // Formula em uma linha e com teto, para nao inflar o contexto com medidas longas.
            var expression = string.Join(" ", measure.Expression.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (expression.Length > MaxExpressionLength)
                expression = expression[..MaxExpressionLength] + "…";

            text += $" = {expression}";
        }

        return text;
    }

    // Escape DAX: aspa simples dobra dentro de 'Tabela'; colchete de fechamento dobra dentro de [Coluna].
    private static string QuoteTable(string name) => $"'{name.Replace("'", "''")}'";

    private static string QuoteMember(string name) => $"[{name.Replace("]", "]]")}]";

    private string BuildCatalog() =>
        string.Join("\n", _datasets.Select(d =>
            $"- {d.ToolKey}: {d.Name}" + (string.IsNullOrWhiteSpace(d.Description) ? "" : $" — {d.Description}")));

    private string BuildDatasetEnum() =>
        JsonSerializer.Serialize(_datasets.Select(d => d.ToolKey).ToList());

    private static string ErrorJson(string message) =>
        JsonSerializer.Serialize(new Dictionary<string, string> { ["error"] = message }, ModelJson);

    private string Sanitize(string message)
    {
        // FR-027: o segredo nao chega ao modelo nem ao historico. Sem truncamento (T007):
        // a mensagem integral e o requisito do diagnostico.
        if (string.IsNullOrEmpty(_credentials.ClientSecret))
            return message;

        return message.Replace(_credentials.ClientSecret, "[redacted]");
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            return value;

        return value[..maxLength];
    }

    // Uma falha de consulta ja classificada, com tudo que o diagnostico precisa carregar.
    private sealed record QueryFailure(
        string Category,
        PowerBIQueryStatus Status,
        int DurationMs,
        string Diagnosis,
        int? StatusCode,
        string? ErrorCode,
        string? ResponseBody,
        TimeSpan? RetryAfter,
        bool Transient)
    {
        public static QueryFailure Of(
            string category, PowerBIQueryStatus status, int durationMs, string diagnosis,
            int? statusCode, string? errorCode, string? responseBody, TimeSpan? retryAfter, bool transient)
            => new(category, status, durationMs, diagnosis, statusCode, errorCode, responseBody, retryAfter, transient);

        public static QueryFailure OfTimeout(int durationMs, string diagnosis)
            => new(CategoryTransientService, PowerBIQueryStatus.Timeout, durationMs, diagnosis,
                null, null, null, null, Transient: true);

        public static QueryFailure OfLimitReached(string diagnosis)
            => new(CategoryAttemptLimit, PowerBIQueryStatus.Error, 0, diagnosis,
                null, null, null, null, Transient: false);
    }

    private async Task WriteLogAsync(
        PowerBIDataset? dataset,
        string toolName,
        string? query,
        int durationMs,
        PowerBIQueryStatus status,
        string? errorMessage,
        int? rowCount,
        bool truncated)
    {
        _logger.LogInformation(
            "\n┌─── POWER BI TOOL ──────────────────────────────────────┐\n" +
            "[{ToolName}] dataset={DatasetName} status={Status} linhas={RowCount} {DurationMs}ms\n" +
            "{Query}\n" +
            "└─────────────────────────────────────────────────────────┘\n",
            toolName,
            dataset?.Name ?? "(nenhum)",
            status,
            rowCount?.ToString() ?? "-",
            durationMs,
            Truncate(query, 300) ?? "(nenhuma)");

        try
        {
            await _queryLogRepository.CreateAsync(new PowerBIQueryLog
            {
                AgentId = _agent.AgentId,
                ChatSessionId = _sessionId,
                PowerBIDatasetId = dataset?.PowerBIDatasetId,
                DatasetName = dataset?.Name,
                ToolName = toolName,
                UserQuestion = _userQuestion,
                Query = query,
                DurationMs = durationMs,
                RowCount = rowCount,
                Truncated = truncated,
                Status = status,
                ErrorMessage = errorMessage == null ? null : Sanitize(errorMessage)
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Falha ao registrar o historico de consulta do Power BI: {Error}", ex.Message);
        }
    }
}
