using Microsoft.Extensions.DependencyInjection;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Tests.Application.Services.AgentFunctions.Functions;

/// <summary>Controle de acesso do WhatsApp (antes WhatsappAccessToolsTest): mesmo service e validators do painel.</summary>
public class WhatsappAccessFunctionsTest
{
    private const long AgentId = WhatsappAccessTestContext.AgentId;
    private readonly AgentFunctionTestContext _ctx = new();
    private readonly WhatsappAccessTestContext _wa = new();
    private readonly Agent _agent = WhatsappAccessTestContext.RestrictedAgent();

    public WhatsappAccessFunctionsTest()
    {
        _ctx.Services.AddSingleton(_wa.Service);
        _ctx.Arrange(_agent, memberToo: true);
    }

    private Task<AgentFunctionResult> RunAsync(string name, object? args = null,
        AgentFunctionSource source = AgentFunctionSource.Token, long? actingUserId = null) =>
        _ctx.RunAsync(name, args, source, actingUserId, AgentId);

    [Fact]
    public async Task ForeignAgent_ShouldAnswerNotFound()
    {
        var result = await _ctx.RunAsync("listar_contatos_whatsapp", agentId: 99);

        Assert.Equal("Agente nao encontrado", AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task ObterAcesso_ShouldNotExposeTheWhatsappToken()
    {
        _agent.WhatsappToken = "WPP-TOKEN-SECRETO";

        var json = AgentFunctionTestContext.Json(await RunAsync("obter_acesso_whatsapp"));

        Assert.Contains("\"mode\":2", json);
        Assert.DoesNotContain("WPP-TOKEN-SECRETO", json);
    }

    [Fact]
    public async Task AtualizarAcesso_ShouldKeepOmittedMessages_AndRestoreOnlyTheListedOnes()
    {
        _agent.WhatsappOfferMessage = "Oferta personalizada";
        _agent.WhatsappWaitingMessage = "Espera personalizada";

        var result = await RunAsync("atualizar_acesso_whatsapp",
            new { mode = 2, confirmationMessage = "Nova confirmacao", restoreDefaults = new[] { "oferta" } });

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Null(_agent.WhatsappOfferMessage);
        Assert.Equal("Nova confirmacao", _agent.WhatsappConfirmationMessage);
        Assert.Equal("Espera personalizada", _agent.WhatsappWaitingMessage);
    }

    [Fact]
    public async Task AtualizarAcesso_UnknownMessageName_ShouldFail()
    {
        var result = await RunAsync("atualizar_acesso_whatsapp", new { mode = 2, restoreDefaults = new[] { "boas-vindas" } });

        Assert.Contains("boas-vindas", AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task AtualizarAcesso_InvalidMode_ShouldFail_WithoutSaving()
    {
        var result = await RunAsync("atualizar_acesso_whatsapp", new { mode = 5 });

        Assert.False(result.Success);
        _wa.Agents.Verify(a => a.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task AtualizarAcesso_ShouldRequireTheMode()
    {
        var result = await RunAsync("atualizar_acesso_whatsapp", new { confirmationMessage = "x" });

        Assert.Equal(AgentFunctionArgs.RequiredMessage("mode"), AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task AdicionarContato_InvalidPhone_ShouldFail()
    {
        var result = await RunAsync("adicionar_contato_whatsapp", new { name = "Ana", phone = "123" });

        Assert.Contains("Telefone invalido", AgentFunctionTestContext.Error(result));
        Assert.Empty(_wa.CreatedContacts);
    }

    [Fact]
    public async Task ListarSolicitacoes_ShouldTranslateTheTextualStatus()
    {
        _wa.Requests.Setup(r => r.GetByAgentAsync(AgentId, 1)).ReturnsAsync(new List<WhatsappAccessRequest>());

        var ok = await RunAsync("listar_solicitacoes_whatsapp", new { status = "Pendente" });
        var invalid = await RunAsync("listar_solicitacoes_whatsapp", new { status = "aberta" });

        Assert.True(ok.Success, ok.ErrorMessage);
        _wa.Requests.Verify(r => r.GetByAgentAsync(AgentId, 1), Times.Once);
        Assert.Contains("aberta", AgentFunctionTestContext.Error(invalid));
    }

    [Fact]
    public async Task ApproveAndReject_ByToken_ShouldUseTheOwnerAsDecider()
    {
        var pending = new WhatsappAccessRequest { WhatsappAccessRequestId = 3, AgentId = AgentId, WhatsappId = "1@lid", Status = WhatsappAccessRequestStatus.Pending };
        var other = new WhatsappAccessRequest { WhatsappAccessRequestId = 4, AgentId = AgentId, WhatsappId = "2@lid", Status = WhatsappAccessRequestStatus.Pending };
        _wa.Requests.Setup(r => r.GetByIdAsync(3, AgentId)).ReturnsAsync(pending);
        _wa.Requests.Setup(r => r.GetByIdAsync(4, AgentId)).ReturnsAsync(other);

        var approved = await RunAsync("aprovar_solicitacao_whatsapp", new { requestId = 3, name = "Maria" });
        var rejected = await RunAsync("rejeitar_solicitacao_whatsapp", new { requestId = 4 });

        Assert.True(approved.Success, approved.ErrorMessage);
        Assert.True(rejected.Success, rejected.ErrorMessage);
        Assert.Equal(AgentFunctionTestContext.OwnerId, pending.DecidedByUserId);
        Assert.Equal(AgentFunctionTestContext.OwnerId, other.DecidedByUserId);
        Assert.Equal(WhatsappAccessRequestStatus.Rejected, other.Status);
    }

    [Fact]
    public async Task Approve_InThePanel_ShouldUseThePersonAsDecider()
    {
        var pending = new WhatsappAccessRequest { WhatsappAccessRequestId = 3, AgentId = AgentId, WhatsappId = "1@lid", Status = WhatsappAccessRequestStatus.Pending };
        _wa.Requests.Setup(r => r.GetByIdAsync(3, AgentId)).ReturnsAsync(pending);

        var result = await RunAsync("aprovar_solicitacao_whatsapp", new { requestId = 3 }, AgentFunctionSource.Panel, AgentFunctionTestContext.MemberId);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(AgentFunctionTestContext.MemberId, pending.DecidedByUserId);
    }

    [Fact]
    public async Task RemoverContato_ShouldConfirm()
    {
        _wa.Contacts.Setup(c => c.GetByIdAsync(5, AgentId)).ReturnsAsync(new WhatsappContact { WhatsappContactId = 5, AgentId = AgentId, Name = "Ana" });

        var json = AgentFunctionTestContext.Json(await RunAsync("remover_contato_whatsapp", new { contactId = 5 }));

        Assert.Contains("Contato removido", json);
    }

    [Fact]
    public async Task ObterAcesso_ShouldRefuseWithThePlanMessage_WhenThePlanHasNoMcp()
    {
        _agent.PlanKey = PlanKeys.Pro;

        var result = await RunAsync("obter_acesso_whatsapp");

        Assert.Contains("não inclui o MCP", AgentFunctionTestContext.Error(result));
    }
}
