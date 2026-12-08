using AvaBot.DTO;
using static AvaBot.Application.Services.AgentFunctions.AgentFunctionSchema;

namespace AvaBot.Application.Services.AgentFunctions.Functions;

/// <summary>Conversas, logs de consulta BI e pergunta de teste (antes ConversationTools).</summary>
public static class ConversationFunctions
{
    public const string QuestionRequiredMessage = "O parametro 'question' e obrigatorio";

    public static IEnumerable<IAgentFunction> All()
    {
        yield return new AgentFunction
        {
            Name = "listar_sessoes",
            Title = "Listar sessoes de conversa",
            Description = "Lista as sessoes de conversa do agente, mais recentes primeiro, paginadas: data de inicio e fim, canal (web ou telegram), dados coletados do visitante e quantidade de mensagens. Use listar_mensagens com o chatSessionId para ler a conversa. Devolve { items, total, page, maxPage }.",
            ReadOnly = true,
            Idempotent = true,
            ParametersJsonSchema = Object(
                Int("page", "Pagina, a partir de 1 (padrao 1).", 1),
                Int("pageSize", "Itens por pagina (padrao 20, maximo 100).", SessionQueryService.DefaultSessionPageSize)),
            Handler = async (ctx, args, _) => await ctx.Get<SessionQueryService>().GetSessionsAsync(
                ctx.AgentId, ctx.ActingUserId, args.Int("page", 1), args.Int("pageSize", SessionQueryService.DefaultSessionPageSize))
        };

        yield return new AgentFunction
        {
            Name = "listar_mensagens",
            Title = "Listar mensagens de uma sessao",
            Description = "Mensagens de uma sessao de conversa do agente em ordem cronologica, paginadas, com papel (visitante ou agente), conteudo e horario. Sessao de outro agente responde 'Sessao nao encontrada'.",
            ReadOnly = true,
            Idempotent = true,
            ParametersJsonSchema = Object(
                Long("sessionId", "Id da sessao (chatSessionId de listar_sessoes)."),
                Int("page", "Pagina, a partir de 1 (padrao 1).", 1),
                Int("pageSize", "Itens por pagina (padrao 50, maximo 200).", SessionQueryService.DefaultMessagePageSize)),
            Handler = async (ctx, args, _) =>
            {
                var sessionId = args.RequiredLong("sessionId");
                var sessionQuery = ctx.Get<SessionQueryService>();

                // FR-004: so sessoes do agente do contexto.
                if (await sessionQuery.GetSessionAgentIdAsync(sessionId) != ctx.AgentId)
                    throw new KeyNotFoundException(SessionQueryService.SessionNotFoundMessage);

                return await sessionQuery.GetMessagesAsync(sessionId, ctx.ActingUserId,
                    args.Int("page", 1), args.Int("pageSize", SessionQueryService.DefaultMessagePageSize));
            }
        };

        yield return new AgentFunction
        {
            Name = "listar_consultas_bi",
            Title = "Listar consultas Power BI",
            Description = "Logs das consultas Power BI executadas pelo agente, mais recentes primeiro, paginados: pergunta do visitante, dataset, consulta DAX gerada, duracao, linhas retornadas, situacao e erro. Inclui as consultas feitas por perguntas de teste. Filtre por status = success, error ou timeout para ver so um tipo.",
            ReadOnly = true,
            Idempotent = true,
            ParametersJsonSchema = Object(
                Int("page", "Pagina, a partir de 1 (padrao 1).", 1),
                Int("pageSize", "Itens por pagina (padrao 20, maximo 100).", 20),
                String("status", "Filtro de situacao: success, error ou timeout. Vazio traz todas.")),
            Handler = async (ctx, args, _) =>
            {
                var parsed = PowerBIQueryStatusParser.ParseOrThrow(args.OptionalString("status"));
                return await ctx.Get<PowerBIService>().GetQueryLogsAsync(
                    ctx.Agent.Slug, ctx.ActingUserId, args.Int("page", 1), args.Int("pageSize", 20), parsed);
            }
        };

        yield return new AgentFunction
        {
            Name = "testar_agente",
            Title = "Fazer uma pergunta de teste ao agente",
            Description = "Faz uma pergunta de teste ao agente, igual ao teste do painel, e devolve a resposta com o rastro completo: texto buscado na base, consultas Power BI executadas e as rodadas do modelo. Nao cria sessao nem mensagem no historico de conversas, mas as consultas Power BI do teste entram no log de consultas do agente. Aceita um historico opcional de mensagens anteriores (role user ou assistant). Usa a chave de API ja configurada no agente ou no servidor.",
            ReadOnly = true,
            Idempotent = false,
            // Evita o agente conversar consigo mesmo dentro do chat do painel (spec, edge cases).
            AvailableToPanel = false,
            ParametersJsonSchema = Object(
                String("question", "Pergunta do visitante.", required: true),
                Of<List<AgentTestMessageInfo>>("history", "Mensagens anteriores da conversa, em ordem, cada uma com role (user ou assistant) e content.")),
            Handler = async (ctx, args, _) =>
            {
                var question = args.OptionalString("question");
                if (string.IsNullOrWhiteSpace(question))
                    throw new ArgumentException(QuestionRequiredMessage);

                var history = args.Optional<List<AgentTestMessageInfo>>("history");
                ValidateHistory(history);

                return await ctx.Get<ChatService>().TestMessageAsync(ctx.AgentId, ctx.Agent.SystemPrompt, question, AiUsageChannel.Mcp, history);
            }
        };
    }

    // Mesmas mensagens de AgentController.TestQuestion (FR-018).
    public static void ValidateHistory(List<AgentTestMessageInfo>? history)
    {
        if (history == null) return;

        for (var i = 0; i < history.Count; i++)
        {
            var item = history[i];

            if (item.Role is not ("user" or "assistant"))
                throw new ArgumentException($"Historico invalido: item {i + 1} tem role '{item.Role}' (use 'user' ou 'assistant')");

            if (string.IsNullOrWhiteSpace(item.Content))
                throw new ArgumentException($"Historico invalido: item {i + 1} esta vazio");
        }
    }
}
