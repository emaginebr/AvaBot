using AvaBot.Application.Services.Chat;
using AutoMapper;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using static AvaBot.Application.Services.AgentFunctions.AgentFunctionSchema;

namespace AvaBot.Application.Services.AgentFunctions.Functions;

/// <summary>
/// Funcoes do proprio agente (antes AgentTools e AccountTools). Sairam listar_agentes e criar_agente
/// (FR-005): o token opera um unico agente. definir_agente_ativo e so do dono e fica fora do token (FR-008).
/// Nenhuma aceita chave de API ou token: o guarda de segredos recusa a chamada antes daqui.
/// </summary>
public static class AgentInfoFunctions
{
    public const string NotFoundMessage = "Agente nao encontrado";

    public static IEnumerable<IAgentFunction> All()
    {
        yield return new AgentFunction
        {
            Name = "quem_sou_eu",
            Title = "Quem sou eu",
            Description = "Devolve o agente do AvaBot que voce esta operando (id, nome, slug, plano e recursos do plano) e quem age: o nome do token de acesso usado ou, na conversa do painel, a pessoa logada. Nao recebe parametros.",
            ReadOnly = true,
            Idempotent = true,
            Handler = (ctx, _, _) =>
            {
                var policy = ctx.Get<IAgentPlanPolicy>();
                var plan = policy.Get(ctx.Agent);
                var info = new AgentFunctionIdentityInfo
                {
                    Agente = new AgentFunctionIdentityAgentInfo
                    {
                        Id = ctx.Agent.AgentId,
                        Nome = policy.EffectiveName(ctx.Agent),
                        Slug = ctx.Agent.Slug,
                        Plano = new AgentMcpPlanInfo { Key = ctx.Agent.PlanKey, Nome = plan.Name },
                        Recursos = AgentPlanPolicy.ToFeatures(plan)
                    },
                    Token = ctx.Source == AgentFunctionSource.Token
                        ? new AgentFunctionIdentityTokenInfo { Nome = ctx.TokenName ?? string.Empty }
                        : null,
                    Usuario = ctx.Source == AgentFunctionSource.Panel
                        ? new AgentFunctionIdentityUserInfo { Id = ctx.ActingUserId, Nome = ctx.UserName ?? string.Empty }
                        : null
                };
                return Task.FromResult<object>(info);
            }
        };

        yield return new AgentFunction
        {
            Name = "obter_agente",
            Title = "Obter agente",
            Description = "Detalhes do agente: nome, slug, descricao, prompt de sistema, modo e modelo de IA, situacao, opcoes de coleta, nome do bot do Telegram, teto diario do canal publico (dailyCapPercent, nulo = padrao de 10%), limites do atendimento em uso (chatLimits, so leitura) e indicadores de credenciais (configurada ou nao, nunca o valor).",
            ReadOnly = true,
            Idempotent = true,
            Handler = (ctx, _, _) => Task.FromResult<object>(Effective(ctx, ctx.Get<IMapper>().Map<AgentMcpInfo>(ctx.Agent), ctx.Agent))
        };

        yield return new AgentFunction
        {
            Name = "atualizar_agente",
            Title = "Atualizar agente",
            Description = "Atualizacao parcial do agente: informe so os campos que mudam (nome, descricao, opcoes de coleta, nome do bot do Telegram); os demais sao mantidos. Prompt de sistema e modelo ficam em atualizar_modelos_ia. Renomear regenera o slug. Nao aceita chave de API nem tokens; esses campos sao recusados e nada e gravado. Credenciais, situacao (ativo/inativo) e Power BI nao sao alterados por esta funcao.",
            Idempotent = true,
            ParametersJsonSchema = Object(
                String("name", "Novo nome (ate 260 caracteres)."),
                String("description", "Nova descricao."),
                Bool("collectName", "Pedir o nome do visitante."),
                Bool("collectEmail", "Pedir o e-mail do visitante."),
                Bool("collectPhone", "Pedir o telefone do visitante."),
                String("telegramBotName", "Nome de exibicao do bot do Telegram (nao e o token).")),
            Handler = async (ctx, args, _) =>
            {
                var info = new AgentProfileUpdateInfo
                {
                    Name = args.OptionalString("name"),
                    Description = args.OptionalString("description"),
                    CollectName = args.OptionalBool("collectName"),
                    CollectEmail = args.OptionalBool("collectEmail"),
                    CollectPhone = args.OptionalBool("collectPhone"),
                    TelegramBotName = args.OptionalString("telegramBotName")
                };
                var agent = await ctx.Get<AgentService>().UpdateProfileAsync(ctx.AgentId, info, ctx.ActingUserId);
                return Effective(ctx, ctx.Get<IMapper>().Map<AgentMcpInfo>(agent), agent);
            }
        };

        yield return new AgentFunction
        {
            Name = "definir_agente_ativo",
            Title = "Suspender ou reativar agente",
            Description = "Suspende (active = false) ou reativa (active = true) o agente. So o dono do agente pode; para os demais membros a funcao devolve erro. Um agente suspenso deixa de atender no site, no widget, no Telegram e no WhatsApp, mas mantem documentos, conversas, configuracoes e membros. Agentes nao sao excluidos.",
            Idempotent = true,
            OwnerOnly = true,
            // FR-008: o token nao representa uma pessoa; suspender e reativar ficam no painel.
            AvailableToToken = false,
            ParametersJsonSchema = Object(Bool("active", "true para reativar, false para suspender.", required: true)),
            Handler = async (ctx, args, _) =>
            {
                var active = args.RequiredBool("active");
                var agent = await ctx.Get<AgentService>().SetActiveAsync(ctx.AgentId, active, ctx.ActingUserId);
                return Effective(ctx, ctx.Get<IMapper>().Map<AgentMcpInfo>(agent), agent);
            }
        };
    }

    private static T Effective<T>(AgentFunctionContext ctx, T info, Agent agent) where T : AgentMcpSummaryInfo
    {
        ctx.Get<AgentAiConfigService>().ApplyEffective(info);
        ctx.Get<IAgentPlanPolicy>().Apply(info, agent);
        if (info is AgentMcpInfo details)
            details.ChatLimits = ctx.Get<AgentChatLimits>().Describe(agent);
        return info;
    }
}
