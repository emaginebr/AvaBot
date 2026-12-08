using AvaBot.Domain.Models;
using AvaBot.DTO;
using static AvaBot.Application.Services.AgentFunctions.AgentFunctionSchema;

namespace AvaBot.Application.Services.AgentFunctions.Functions;

/// <summary>
/// Power BI do agente (antes PowerBITools). Nunca le nem grava Directory ID, App ID ou segredo: a saida e
/// projetada para PowerBIMcpInfo e a gravacao de credencial nao existe aqui.
/// </summary>
public static class PowerBIFunctions
{
    public const string DatasetNotFoundMessage = "Dataset nao encontrado";

    public static string MissingCredentialMessage(string agentName) =>
        $"O Power BI deste agente ainda nao tem credencial. Peca ao usuario para informar Directory ID, App ID e segredo no painel, em Agentes > {agentName} > Power BI, e tente de novo.";

    private static bool HasCredential(PowerBIConfigInfo config) => config.IsConfigured && config.HasClientSecret;

    private static async Task<PowerBIConfigInfo> RequireCredentialAsync(AgentFunctionContext ctx)
    {
        var config = await ctx.Get<PowerBIService>().GetConfigAsync(ctx.Agent.Slug, ctx.ActingUserId);
        if (!HasCredential(config))
            throw new InvalidOperationException(MissingCredentialMessage(ctx.Agent.Name));
        return config;
    }

    private static async Task<PowerBIMcpInfo> ProjectAsync(AgentFunctionContext ctx)
    {
        var service = ctx.Get<PowerBIService>();
        var config = await service.GetConfigAsync(ctx.Agent.Slug, ctx.ActingUserId);
        var datasets = await service.GetDatasetsAsync(ctx.Agent.Slug, ctx.ActingUserId);

        // Copia campo a campo: tenantId, clientId e clientSecretMasked ficam de fora de proposito.
        return new PowerBIMcpInfo
        {
            Enabled = config.Enabled,
            CredentialConfigured = HasCredential(config),
            LastTestAt = config.LastTestAt,
            LastTestSuccess = config.LastTestSuccess,
            LastTestMessage = config.LastTestMessage,
            Datasets = datasets
        };
    }

    private static AgentFunctionParameter DatasetId() =>
        Long("powerBIDatasetId", "Id do dataset vinculado (powerBIDatasetId).");

    public static IEnumerable<IAgentFunction> All()
    {
        yield return new AgentFunction
        {
            Name = "obter_powerbi",
            Title = "Situacao do Power BI",
            Description = "Situacao do Power BI do agente: ligado ou nao, credencial configurada ou nao, resultado do ultimo teste de conexao e os datasets vinculados com o status do schema. Nunca devolve Directory ID, App ID ou segredo; a credencial so pode ser informada pelo usuario no painel.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            Handler = async (ctx, _, _) => await ProjectAsync(ctx)
        };

        yield return new AgentFunction
        {
            Name = "definir_powerbi_ativo",
            Title = "Ligar ou desligar o Power BI",
            Description = "Liga (enabled = true) ou desliga (enabled = false) o Power BI do agente. Ligar exige credencial informada pelo usuario no painel e ao menos um dataset com schema gerado.",
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            ParametersJsonSchema = Object(Bool("enabled", "true para ligar, false para desligar.", required: true)),
            Handler = async (ctx, args, _) =>
            {
                var enabled = args.RequiredBool("enabled");
                if (enabled)
                    await RequireCredentialAsync(ctx);

                await ctx.Get<PowerBIService>().SetEnabledAsync(ctx.Agent.Slug, ctx.ActingUserId, enabled);
                return await ProjectAsync(ctx);
            }
        };

        yield return new AgentFunction
        {
            Name = "testar_conexao_powerbi",
            Title = "Testar a conexao com o Power BI",
            Description = "Roda o teste de conexao do Power BI com a credencial salva pelo usuario e devolve o resultado por etapa (autenticacao, workspaces, consulta), igual ao painel. Grava o resultado como ultimo teste.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            Handler = async (ctx, _, _) =>
            {
                await RequireCredentialAsync(ctx);
                return await ctx.Get<PowerBIService>().TestConnectionAsync(ctx.Agent.Slug, ctx.ActingUserId);
            }
        };

        yield return new AgentFunction
        {
            Name = "listar_workspaces_powerbi",
            Title = "Listar workspaces do Power BI",
            Description = "Lista os workspaces que a credencial do agente enxerga no Power BI, cada um com os datasets disponiveis (workspaceId, datasetId, nome). Use vincular_dataset_powerbi com esses ids.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            Handler = async (ctx, _, _) =>
            {
                await RequireCredentialAsync(ctx);
                return await ctx.Get<PowerBIService>().ListWorkspacesAsync(ctx.Agent.Slug, ctx.ActingUserId);
            }
        };

        yield return new AgentFunction
        {
            Name = "listar_datasets_powerbi",
            Title = "Listar datasets vinculados",
            Description = "Lista os datasets ja vinculados ao agente, com nome, descricao, status do schema e contagens de tabelas, colunas e medidas.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            Handler = async (ctx, _, _) => await ctx.Get<PowerBIService>().GetDatasetsAsync(ctx.Agent.Slug, ctx.ActingUserId)
        };

        yield return new AgentFunction
        {
            Name = "vincular_dataset_powerbi",
            Title = "Vincular dataset",
            Description = "Vincula um dataset do Power BI ao agente, com nome e descricao de exibicao. Depois use gerar_schema_powerbi para o agente poder consulta-lo.",
            Idempotent = false,
            RequiredFeature = PlanFeature.PowerBI,
            ParametersJsonSchema = Object(
                String("workspaceId", "Id do workspace (de listar_workspaces_powerbi).", required: true),
                String("datasetId", "Id do dataset no Power BI (de listar_workspaces_powerbi).", required: true),
                String("name", "Nome de exibicao do dataset (ate 120 caracteres).", required: true),
                String("description", "Descricao do que o dataset contem, usada pelo agente para escolher o dataset certo.")),
            Handler = async (ctx, args, ct) =>
            {
                var info = new PowerBIDatasetInsertInfo
                {
                    WorkspaceId = args.RequiredString("workspaceId"),
                    DatasetId = args.RequiredString("datasetId"),
                    Name = args.RequiredString("name"),
                    Description = args.OptionalString("description")
                };

                await RequireCredentialAsync(ctx);
                await ctx.Get<IAgentFunctionInputValidator>().ValidateAsync(info, ct);
                return await ctx.Get<PowerBIService>().CreateDatasetAsync(ctx.Agent.Slug, ctx.ActingUserId, info);
            }
        };

        yield return new AgentFunction
        {
            Name = "atualizar_dataset_powerbi",
            Title = "Atualizar dataset",
            Description = "Altera o nome e/ou a descricao de um dataset vinculado; campo ausente mantem o valor. Workspace e dataset do Power BI nao mudam.",
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            ParametersJsonSchema = Object(
                DatasetId(),
                String("name", "Novo nome de exibicao."),
                String("description", "Nova descricao.")),
            Handler = async (ctx, args, _) =>
            {
                var powerBIDatasetId = args.RequiredLong("powerBIDatasetId");
                var name = args.OptionalString("name");
                var description = args.OptionalString("description");

                var service = ctx.Get<PowerBIService>();
                var datasets = await service.GetDatasetsAsync(ctx.Agent.Slug, ctx.ActingUserId);
                var current = datasets.FirstOrDefault(d => d.PowerBIDatasetId == powerBIDatasetId)
                    ?? throw new KeyNotFoundException(DatasetNotFoundMessage);

                var info = new PowerBIDatasetInsertInfo
                {
                    WorkspaceId = current.WorkspaceId,
                    DatasetId = current.DatasetId,
                    Name = name ?? current.Name,
                    Description = description ?? current.Description
                };

                return await service.UpdateDatasetAsync(ctx.Agent.Slug, ctx.ActingUserId, powerBIDatasetId, info);
            }
        };

        yield return new AgentFunction
        {
            Name = "desvincular_dataset_powerbi",
            Title = "Desvincular dataset",
            Description = "Remove o vinculo de um dataset com o agente (o dataset continua existindo no Power BI). Se nao sobrar dataset utilizavel, o Power BI do agente e desligado.",
            Idempotent = false,
            Irreversible = true,
            RequiredFeature = PlanFeature.PowerBI,
            ParametersJsonSchema = Object(DatasetId()),
            Summary = async (ctx, args, _) =>
            {
                var id = args.RequiredLong("powerBIDatasetId");
                var datasets = await ctx.Get<PowerBIService>().GetDatasetsAsync(ctx.Agent.Slug, ctx.ActingUserId);
                var name = datasets.FirstOrDefault(d => d.PowerBIDatasetId == id)?.Name;
                return $"Desvincular o dataset {name ?? id.ToString()} do Power BI do agente (o vinculo, a descricao e o schema gravados se perdem).";
            },
            Handler = async (ctx, args, _) =>
            {
                var message = await ctx.Get<PowerBIService>().DeleteDatasetAsync(ctx.Agent.Slug, ctx.ActingUserId, args.RequiredLong("powerBIDatasetId"));
                return new McpMessageInfo { Message = message };
            }
        };

        yield return new AgentFunction
        {
            Name = "gerar_schema_powerbi",
            Title = "Gerar schema do dataset",
            Description = "Le tabelas, colunas e medidas do dataset no Power BI e grava o schema que o agente usa para montar consultas. Preserva as descricoes ja escritas pelo usuario. Pode levar ate um minuto.",
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            ParametersJsonSchema = Object(DatasetId()),
            Handler = async (ctx, args, _) =>
            {
                var powerBIDatasetId = args.RequiredLong("powerBIDatasetId");
                await RequireCredentialAsync(ctx);
                return await ctx.Get<PowerBIService>().GenerateSchemaAsync(ctx.Agent.Slug, ctx.ActingUserId, powerBIDatasetId);
            }
        };

        yield return new AgentFunction
        {
            Name = "obter_schema_powerbi",
            Title = "Obter schema do dataset",
            Description = "Devolve o schema gravado de um dataset: tabelas, colunas (com tipo) e medidas, cada uma com a descricao vinda do Power BI e a descricao escrita pelo usuario.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            ParametersJsonSchema = Object(DatasetId()),
            Handler = async (ctx, args, _) =>
                await ctx.Get<PowerBIService>().GetSchemaAsync(ctx.Agent.Slug, ctx.ActingUserId, args.RequiredLong("powerBIDatasetId"))
        };

        yield return new AgentFunction
        {
            Name = "descrever_schema_powerbi",
            Title = "Descrever tabelas, colunas e medidas",
            Description = "Grava descricoes em portugues para tabelas, colunas e medidas do schema de um dataset, para o agente entender os dados. Cada item tem kind (table, column ou measure), table (nome da tabela), name (nome da coluna ou medida; vazio para tabela) e userDescription (texto, ou vazio para apagar). Devolve o schema atualizado.",
            Idempotent = true,
            RequiredFeature = PlanFeature.PowerBI,
            ParametersJsonSchema = Object(
                DatasetId(),
                Of<List<PowerBISchemaDescriptionItemInfo>>("items", "Lista de descricoes: { kind: table|column|measure, table, name?, userDescription }.", required: true)),
            Handler = async (ctx, args, _) =>
            {
                var powerBIDatasetId = args.RequiredLong("powerBIDatasetId");
                var items = args.Optional<List<PowerBISchemaDescriptionItemInfo>>("items");
                var update = new PowerBISchemaDescriptionUpdateInfo { Items = items ?? new List<PowerBISchemaDescriptionItemInfo>() };
                return await ctx.Get<PowerBIService>().UpdateSchemaDescriptionsAsync(ctx.Agent.Slug, ctx.ActingUserId, powerBIDatasetId, update);
            }
        };
    }
}
