using AvaBot.Application.Services.AiConfig;
using AvaBot.DTO;
using static AvaBot.Application.Services.AgentFunctions.AgentFunctionSchema;

namespace AvaBot.Application.Services.AgentFunctions.Functions;

/// <summary>
/// Modelos de IA do agente (feature 027; antes AiModelTools). A chave de API nunca passa por aqui: o
/// guarda de segredos recusa o campo e o servico ignora qualquer chave.
/// </summary>
public static class AiModelFunctions
{
    public static IEnumerable<IAgentFunction> All()
    {
        yield return new AgentFunction
        {
            Name = "obter_modelos_ia",
            Title = "Obter modelos de IA",
            Description = "Configuracao de IA do agente: prompt de sistema, modo (avabot = modelos da AvaBot, own = modelos proprios), provedor (openai, qwen, claude), modelo, tipo de URL do Qwen (openai ou anthropic), URL, se ha chave salva (nunca o valor) e o saldo de tokens do mes (a cota so bloqueia no modo avabot).",
            ReadOnly = true,
            Idempotent = true,
            Handler = async (ctx, _, _) => await ctx.Get<AgentAiConfigService>().GetAsync(ctx.AgentId, ctx.ActingUserId)
        };

        yield return new AgentFunction
        {
            Name = "atualizar_modelos_ia",
            Title = "Atualizar modelos de IA",
            Description = "Atualiza o prompt de sistema e o modelo de IA do agente. Informe so o que muda. mode: avabot ou own. Com own, informe provider (openai, qwen, claude) e model; no Qwen, apiFormat (openai ou anthropic) e, se quiser, baseUrl https. Nao aceita chave de API: mudar para modelos proprios exige chave ja salva do mesmo provedor; sem ela, o usuario informa a chave no painel, em Modelos de IA.",
            Idempotent = true,
            ParametersJsonSchema = Object(
                String("systemPrompt", "Novo prompt de sistema (ate 20.000 caracteres)."),
                String("mode", "avabot (modelos da AvaBot) ou own (modelos proprios)."),
                String("provider", "Provedor no modo own: openai, qwen ou claude."),
                String("model", "Modelo da lista do provedor (veja obter_modelos_ia)."),
                String("apiFormat", "So Qwen: openai (compativel com OpenAI) ou anthropic (compativel com Claude)."),
                String("baseUrl", "So Qwen: URL https propria; vazio usa a padrao.")),
            Handler = async (ctx, args, ct) =>
            {
                var info = new AgentAiConfigUpdateInfo
                {
                    SystemPrompt = args.OptionalString("systemPrompt"),
                    Mode = args.OptionalString("mode"),
                    Provider = args.OptionalString("provider"),
                    Model = args.OptionalString("model"),
                    ApiFormat = args.OptionalString("apiFormat"),
                    BaseUrl = args.OptionalString("baseUrl"),
                    ApiKey = null,
                    RemoveApiKey = false
                };
                await ctx.Get<IAgentFunctionInputValidator>().ValidateAsync(info, ct);
                return await ctx.Get<AgentAiConfigService>().UpdateAsync(ctx.AgentId, info, ctx.ActingUserId, allowKey: false);
            }
        };
    }
}
