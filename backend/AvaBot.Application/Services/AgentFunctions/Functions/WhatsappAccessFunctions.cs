using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using static AvaBot.Application.Services.AgentFunctions.AgentFunctionSchema;

namespace AvaBot.Application.Services.AgentFunctions.Functions;

/// <summary>
/// Controle de acesso do WhatsApp (feature 018; antes WhatsappAccessTools): modo, frases prontas, contatos
/// autorizados e pedidos de acesso. Usa o mesmo WhatsappAccessService e os mesmos validators do painel.
/// Nenhuma funcao le ou grava o token do WhatsApp.
/// </summary>
public static class WhatsappAccessFunctions
{
    private static readonly Dictionary<string, WhatsappAccessMessage> MessageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["oferta"] = WhatsappAccessMessage.Offer,
        ["confirmacao"] = WhatsappAccessMessage.Confirmation,
        ["aguardando"] = WhatsappAccessMessage.Waiting,
        ["recusa"] = WhatsappAccessMessage.Declined
    };

    private static readonly Dictionary<string, int> StatusNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pendente"] = (int)WhatsappAccessRequestStatus.Pending,
        ["aprovada"] = (int)WhatsappAccessRequestStatus.Approved,
        ["rejeitada"] = (int)WhatsappAccessRequestStatus.Rejected
    };

    private static AgentFunctionParameter ContactId() => Long("contactId", "Id do contato (whatsappContactId).");

    private static AgentFunctionParameter RequestId() => Long("requestId", "Id da solicitacao (whatsappAccessRequestId).");

    public static IEnumerable<IAgentFunction> All()
    {
        // ------------------------------------------------------------------ Configuracao

        yield return new AgentFunction
        {
            Name = "obter_acesso_whatsapp",
            Title = "Controle de acesso do WhatsApp",
            Description = "Modo de acesso do WhatsApp do agente (1 = todos, 2 = somente contatos autorizados), as quatro frases prontas do fluxo de solicitacao (texto efetivo, se e o padrao e o texto padrao) e as quantidades de contatos e de solicitacoes pendentes.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.Whatsapp,
            Handler = async (ctx, _, _) => await ctx.Get<WhatsappAccessService>().GetConfigAsync(ctx.Agent)
        };

        yield return new AgentFunction
        {
            Name = "atualizar_acesso_whatsapp",
            Title = "Atualizar controle de acesso do WhatsApp",
            Description = "Define o modo de acesso do WhatsApp (1 = todos, 2 = somente contatos autorizados) e, opcionalmente, personaliza as frases prontas (ate 500 caracteres cada). Frases omitidas sao mantidas; para voltar ao texto padrao, liste a frase em restoreDefaults (oferta, confirmacao, aguardando, recusa). No modo 2, quem nao estiver na lista recebe so as frases prontas e nunca chega a IA.",
            Idempotent = true,
            RequiredFeature = PlanFeature.Whatsapp,
            ParametersJsonSchema = Object(
                Int("mode", "1 = todos, 2 = somente contatos autorizados.", required: true),
                String("offerMessage", "Frase de oferta (pergunta se a pessoa quer solicitar acesso, com resposta sim/nao)."),
                String("confirmationMessage", "Frase de confirmacao apos o 'sim'."),
                String("waitingMessage", "Frase enviada enquanto o pedido aguarda aprovacao."),
                String("declinedMessage", "Frase enviada apos o 'nao'."),
                StringArray("restoreDefaults", "Frases que voltam ao texto padrao: oferta, confirmacao, aguardando, recusa.")),
            Handler = async (ctx, args, ct) =>
            {
                var mode = args.RequiredInt("mode");
                var offerMessage = args.OptionalString("offerMessage");
                var confirmationMessage = args.OptionalString("confirmationMessage");
                var waitingMessage = args.OptionalString("waitingMessage");
                var declinedMessage = args.OptionalString("declinedMessage");

                var restore = new HashSet<WhatsappAccessMessage>();
                foreach (var name in args.OptionalStringArray("restoreDefaults") ?? [])
                {
                    if (!MessageNames.TryGetValue(name.Trim(), out var kind))
                        throw new InvalidOperationException($"Frase desconhecida em restoreDefaults: '{name}'. Use oferta, confirmacao, aguardando ou recusa.");
                    restore.Add(kind);
                }

                var agent = ctx.Agent;

                // Atualizacao parcial: frase omitida mantem o valor atual; restoreDefaults volta ao padrao (null).
                var info = new WhatsappAccessConfigUpdateInfo
                {
                    Mode = mode,
                    OfferMessage = Merge(WhatsappAccessMessage.Offer, offerMessage, agent.WhatsappOfferMessage),
                    ConfirmationMessage = Merge(WhatsappAccessMessage.Confirmation, confirmationMessage, agent.WhatsappConfirmationMessage),
                    WaitingMessage = Merge(WhatsappAccessMessage.Waiting, waitingMessage, agent.WhatsappWaitingMessage),
                    DeclinedMessage = Merge(WhatsappAccessMessage.Declined, declinedMessage, agent.WhatsappDeclinedMessage)
                };
                await ctx.Get<IAgentFunctionInputValidator>().ValidateAsync(info, ct);
                return await ctx.Get<WhatsappAccessService>().UpdateConfigAsync(agent, info);

                string? Merge(WhatsappAccessMessage kind, string? informed, string? current) =>
                    restore.Contains(kind) ? null : informed ?? current;
            }
        };

        // ------------------------------------------------------------------ Contatos

        yield return new AgentFunction
        {
            Name = "listar_contatos_whatsapp",
            Title = "Contatos autorizados do WhatsApp",
            Description = "Contatos autorizados a usar o agente pelo WhatsApp quando o modo e 2 (somente contatos autorizados): nome, telefone, identificador do WhatsApp e origem (1 = manual, 2 = aprovacao de pedido).",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.Whatsapp,
            Handler = async (ctx, _, _) => await ctx.Get<WhatsappAccessService>().ListContactsAsync(ctx.Agent)
        };

        yield return new AgentFunction
        {
            Name = "adicionar_contato_whatsapp",
            Title = "Autorizar contato no WhatsApp",
            Description = "Autoriza um contato (nome e telefone) a usar o agente pelo WhatsApp. O telefone pode ter qualquer formatacao; sem codigo do pais assume Brasil (55). Telefone repetido no agente e recusado (o nono digito de celulares brasileiros e ignorado na comparacao). Se houver pedido pendente desse telefone, ele fica aprovado.",
            Idempotent = false,
            RequiredFeature = PlanFeature.Whatsapp,
            ParametersJsonSchema = Object(
                String("name", "Nome do contato (ate 120 caracteres).", required: true),
                String("phone", "Telefone com DDD, com ou sem codigo do pais.", required: true)),
            Handler = async (ctx, args, ct) =>
            {
                var info = new WhatsappContactInsertInfo { Name = args.OptionalString("name") ?? string.Empty, Phone = args.OptionalString("phone") ?? string.Empty };
                await ctx.Get<IAgentFunctionInputValidator>().ValidateAsync(info, ct);
                return await ctx.Get<WhatsappAccessService>().AddContactAsync(ctx.Agent, info);
            }
        };

        yield return new AgentFunction
        {
            Name = "atualizar_contato_whatsapp",
            Title = "Editar contato autorizado",
            Description = "Altera o nome e o telefone de um contato autorizado do WhatsApp. A mudanca vale a partir da proxima mensagem recebida.",
            Idempotent = true,
            RequiredFeature = PlanFeature.Whatsapp,
            ParametersJsonSchema = Object(
                ContactId(),
                String("name", "Nome do contato (ate 120 caracteres).", required: true),
                String("phone", "Telefone com DDD, com ou sem codigo do pais.", required: true)),
            Handler = async (ctx, args, ct) =>
            {
                var contactId = args.RequiredLong("contactId");
                var info = new WhatsappContactInsertInfo { Name = args.OptionalString("name") ?? string.Empty, Phone = args.OptionalString("phone") ?? string.Empty };
                await ctx.Get<IAgentFunctionInputValidator>().ValidateAsync(info, ct);
                return await ctx.Get<WhatsappAccessService>().UpdateContactAsync(ctx.Agent, contactId, info);
            }
        };

        yield return new AgentFunction
        {
            Name = "remover_contato_whatsapp",
            Title = "Remover contato autorizado",
            Description = "Remove um contato autorizado do WhatsApp. No modo 2, a pessoa deixa de ser atendida pela IA e volta a receber a oferta de solicitacao de acesso.",
            Idempotent = true,
            Irreversible = true,
            RequiredFeature = PlanFeature.Whatsapp,
            ParametersJsonSchema = Object(ContactId()),
            Summary = async (ctx, args, _) =>
            {
                var id = args.RequiredLong("contactId");
                var contacts = await ctx.Get<WhatsappAccessService>().ListContactsAsync(ctx.Agent);
                var contact = contacts.FirstOrDefault(c => c.WhatsappContactId == id);
                var label = contact == null ? id.ToString() : string.IsNullOrWhiteSpace(contact.Phone) ? contact.Name : $"{contact.Name} ({contact.Phone})";
                return $"Remover o contato autorizado {label} do WhatsApp; no modo 2 a pessoa deixa de ser atendida pela IA.";
            },
            Handler = async (ctx, args, _) =>
            {
                await ctx.Get<WhatsappAccessService>().RemoveContactAsync(ctx.Agent, args.RequiredLong("contactId"));
                return new McpMessageInfo { Message = "Contato removido" };
            }
        };

        // ------------------------------------------------------------------ Pedidos de acesso

        yield return new AgentFunction
        {
            Name = "listar_solicitacoes_whatsapp",
            Title = "Solicitacoes de acesso do WhatsApp",
            Description = "Pedidos de acesso feitos pelo WhatsApp por pessoas fora da lista (respondendo 'sim' a oferta), mais recentes primeiro: nome de perfil, telefone (se conhecido), identificador do WhatsApp e situacao (1 = pendente, 2 = aprovada, 3 = rejeitada). Filtro opcional por status: pendente, aprovada ou rejeitada.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.Whatsapp,
            ParametersJsonSchema = Object(String("status", "Filtro: pendente, aprovada ou rejeitada. Omitido = todas.")),
            Handler = async (ctx, args, _) =>
            {
                var status = args.OptionalString("status");
                int? statusValue = null;
                if (!string.IsNullOrWhiteSpace(status))
                {
                    if (!StatusNames.TryGetValue(status.Trim(), out var parsed))
                        throw new InvalidOperationException($"Status invalido: '{status}'. Use pendente, aprovada ou rejeitada.");
                    statusValue = parsed;
                }

                return await ctx.Get<WhatsappAccessService>().ListRequestsAsync(ctx.Agent, statusValue);
            }
        };

        yield return new AgentFunction
        {
            Name = "aprovar_solicitacao_whatsapp",
            Title = "Aprovar solicitacao de acesso",
            Description = "Aprova uma solicitacao de acesso recebida pelo WhatsApp e cria o contato autorizado; a pessoa passa a ser atendida pela IA na proxima mensagem. O nome e opcional (padrao: nome de perfil do WhatsApp). Tambem aprova uma solicitacao que tinha sido rejeitada.",
            Idempotent = false,
            RequiredFeature = PlanFeature.Whatsapp,
            ParametersJsonSchema = Object(
                RequestId(),
                String("name", "Nome do contato a criar (ate 120 caracteres).")),
            Handler = async (ctx, args, ct) =>
            {
                var requestId = args.RequiredLong("requestId");
                var name = args.OptionalString("name");
                await ctx.Get<IAgentFunctionInputValidator>().ValidateAsync(new WhatsappAccessRequestApproveInfo { Name = name }, ct);
                return await ctx.Get<WhatsappAccessService>().ApproveRequestAsync(ctx.Agent, requestId, name, ctx.ActingUserId);
            }
        };

        yield return new AgentFunction
        {
            Name = "rejeitar_solicitacao_whatsapp",
            Title = "Rejeitar solicitacao de acesso",
            Description = "Rejeita uma solicitacao de acesso pendente. A pessoa nao e avisada e as proximas mensagens dela sao ignoradas em silencio, ate o usuario aprovar a solicitacao ou cadastrar o contato.",
            Idempotent = false,
            Irreversible = true,
            RequiredFeature = PlanFeature.Whatsapp,
            ParametersJsonSchema = Object(RequestId()),
            Summary = async (ctx, args, _) =>
            {
                var id = args.RequiredLong("requestId");
                var requests = await ctx.Get<WhatsappAccessService>().ListRequestsAsync(ctx.Agent, null);
                var request = requests.FirstOrDefault(r => r.WhatsappAccessRequestId == id);
                var label = request == null ? id.ToString() : request.ProfileName ?? request.Phone ?? request.WhatsappId;
                return $"Rejeitar a solicitacao de acesso de {label}; a pessoa nao e avisada e as proximas mensagens dela sao ignoradas.";
            },
            Handler = async (ctx, args, _) =>
                await ctx.Get<WhatsappAccessService>().RejectRequestAsync(ctx.Agent, args.RequiredLong("requestId"), ctx.ActingUserId)
        };
    }
}
