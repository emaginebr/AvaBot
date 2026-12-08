using AutoMapper;
using AvaBot.DTO;
using static AvaBot.Application.Services.AgentFunctions.AgentFunctionSchema;

namespace AvaBot.Application.Services.AgentFunctions.Functions;

/// <summary>Base de conhecimento (antes KnowledgeTools). So texto; upload binario fica no painel.</summary>
public static class KnowledgeFunctions
{
    public const string DocumentNotFoundMessage = "Documento nao encontrado";

    // O painel chama o arquivo de "Arquivo"; para o assistente e um documento.
    private static async Task<T> TranslateAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (KnowledgeFileNotFoundException)
        {
            throw new KeyNotFoundException(DocumentNotFoundMessage);
        }
    }

    public static IEnumerable<IAgentFunction> All()
    {
        yield return new AgentFunction
        {
            Name = "listar_documentos",
            Title = "Listar documentos da base",
            Description = "Lista os documentos da base de conhecimento do agente: nome, tamanho em bytes, situacao de processamento (0 processando, 1 pronto, 2 erro), mensagem de erro e datas.",
            ReadOnly = true,
            Idempotent = true,
            Handler = async (ctx, _, _) =>
            {
                var files = await ctx.Get<KnowledgeFileService>().ListAsync(ctx.AgentId, ctx.ActingUserId);
                return ctx.Get<IMapper>().Map<List<KnowledgeFileInfo>>(files);
            }
        };

        yield return new AgentFunction
        {
            Name = "adicionar_documento",
            Title = "Adicionar documento a base",
            Description = "Adiciona um documento de texto (Markdown) a base de conhecimento do agente, a partir de um nome e do conteudo. Limite de 10 MB; .md e acrescentado ao nome se faltar. O documento e processado em segundo plano: consulte listar_documentos ate a situacao ficar pronta.",
            Idempotent = false,
            ParametersJsonSchema = Object(
                String("fileName", "Nome do documento, por exemplo politica-de-trocas.md.", required: true),
                String("content", "Conteudo do documento em texto (Markdown), ate 10 MB.", required: true)),
            Handler = async (ctx, args, _) =>
            {
                var fileName = args.RequiredString("fileName");
                var content = args.RequiredString("content");
                var file = await ctx.Get<KnowledgeFileService>().AddTextAsync(ctx.AgentId, ctx.ActingUserId, fileName, content);
                return ctx.Get<IMapper>().Map<KnowledgeFileInfo>(file);
            }
        };

        yield return new AgentFunction
        {
            Name = "reprocessar_documento",
            Title = "Reprocessar documento",
            Description = "Pede o reprocessamento de um documento da base (util quando a situacao e erro). Volta a 'processando' e roda em segundo plano.",
            Idempotent = true,
            ParametersJsonSchema = Object(Long("knowledgeFileId", "Id do documento (knowledgeFileId).")),
            Handler = (ctx, args, _) => TranslateAsync<object>(async () =>
            {
                var file = await ctx.Get<KnowledgeFileService>().ReprocessAsync(ctx.AgentId, ctx.ActingUserId, args.RequiredLong("knowledgeFileId"));
                return ctx.Get<IMapper>().Map<KnowledgeFileInfo>(file);
            })
        };

        yield return new AgentFunction
        {
            Name = "remover_documento",
            Title = "Remover documento da base",
            Description = "Remove um documento da base de conhecimento do agente; ele deixa de ser usado nas respostas. Nao ha como desfazer.",
            Idempotent = false,
            Irreversible = true,
            ParametersJsonSchema = Object(Long("knowledgeFileId", "Id do documento (knowledgeFileId).")),
            Summary = async (ctx, args, _) =>
            {
                var id = args.RequiredLong("knowledgeFileId");
                var files = await ctx.Get<KnowledgeFileService>().ListAsync(ctx.AgentId, ctx.ActingUserId);
                var name = files.FirstOrDefault(f => f.KnowledgeFileId == id)?.FileName;
                return name == null
                    ? $"Remover o documento {id} da base de conhecimento (nao ha como desfazer)."
                    : $"Remover o documento {name} da base de conhecimento (nao ha como desfazer).";
            },
            Handler = (ctx, args, _) => TranslateAsync<object>(async () =>
            {
                await ctx.Get<KnowledgeFileService>().DeleteAsync(ctx.AgentId, ctx.ActingUserId, args.RequiredLong("knowledgeFileId"));
                return new McpMessageInfo { Message = "Documento removido" };
            })
        };
    }
}
