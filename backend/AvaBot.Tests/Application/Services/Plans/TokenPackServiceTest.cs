using Xunit;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;
using Microsoft.Extensions.Logging.Abstractions;

namespace AvaBot.Tests.Application.Services.Plans;

public class TokenPackServiceTest
{
    private const long AgentId = 12;
    private const long OwnerId = 7;
    private const long MemberId = 55;

    private readonly Mock<IAgentRepository<Agent>> _agentsMock = new();
    private readonly Mock<IAgentTokenPackRepository<AgentTokenPack>> _packsMock = new();
    private readonly Mock<IAgentTokenBalanceRepository<AgentTokenBalance>> _balancesMock = new();
    private readonly Mock<ITokenQuotaService> _quotaMock = new();
    private readonly TokenPackService _sut;

    public TokenPackServiceTest()
    {
        _sut = new TokenPackService(_agentsMock.Object, _packsMock.Object, _balancesMock.Object, _quotaMock.Object,
            ControllerTestHelpers.PlanPolicy(), NullLogger<TokenPackService>.Instance);
        _packsMock.Setup(r => r.AddAsync(It.IsAny<AgentTokenPack>())).ReturnsAsync((AgentTokenPack p) => p);
    }

    private Agent ArrangeAgent(string planKey = PlanKeys.Free, AiMode mode = AiMode.AvaBot)
    {
        var agent = new Agent { AgentId = AgentId, OwnerUserId = OwnerId, Name = "Ava", Slug = "ava", PlanKey = planKey, AiMode = mode };
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(agent);
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(agent);
        return agent;
    }

    [Theory]
    [InlineData(1_000_000)]
    [InlineData(5_000_000)]
    [InlineData(10_000_000)]
    public async Task AddAsync_ShouldCreditTheExtraBalance_AndRecordThePack(long tokens)
    {
        ArrangeAgent();
        AgentTokenPack? pack = null;
        _packsMock.Setup(r => r.AddAsync(It.IsAny<AgentTokenPack>())).Callback<AgentTokenPack>(p => pack = p)
            .ReturnsAsync((AgentTokenPack p) => p);
        var status = new TokenQuotaInfo { ExtraTokens = tokens, RemainingTokens = tokens, Status = "ok" };
        _quotaMock.Setup(q => q.GetStatusAsync(AgentId, true)).ReturnsAsync(status);

        var result = await _sut.AddAsync(AgentId, OwnerId, tokens);

        Assert.Same(status, result);
        _balancesMock.Verify(r => r.AddExtraAsync(AgentId, tokens), Times.Once);
        Assert.NotNull(pack);
        Assert.Equal(AgentId, pack!.AgentId);
        Assert.Equal(tokens, pack.Tokens);
        Assert.Equal(OwnerId, pack.AddedByUserId);
    }

    [Fact]
    public async Task AddAsync_ShouldReportTheQuotaAsNotApplied_WhenTheAgentUsesItsOwnModels()
    {
        ArrangeAgent(mode: AiMode.Own);
        _quotaMock.Setup(q => q.GetStatusAsync(AgentId, false)).ReturnsAsync(new TokenQuotaInfo { AppliesToAgent = false });

        var result = await _sut.AddAsync(AgentId, OwnerId, 1_000_000);

        Assert.False(result.AppliesToAgent);
        _balancesMock.Verify(r => r.AddExtraAsync(AgentId, 1_000_000), Times.Once);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1_000_000)]
    [InlineData(2_000_000)]
    [InlineData(999_999)]
    public async Task AddAsync_ShouldRefuseWithoutCrediting_WhenThePackIsNotInTheList(long tokens)
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _sut.AddAsync(AgentId, OwnerId, tokens));

        Assert.Equal("Escolha um pacote da lista.", ex.Message);
        _balancesMock.Verify(r => r.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
        _packsMock.Verify(r => r.AddAsync(It.IsAny<AgentTokenPack>()), Times.Never);
    }

    [Fact]
    public async Task AddAsync_ShouldRefuseWithoutCrediting_WhenTheCallerIsNotTheOwner()
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.AddAsync(AgentId, MemberId, 1_000_000));

        Assert.Equal("Só o dono do agente pode fazer isso.", ex.Message);
        _balancesMock.Verify(r => r.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
        _packsMock.Verify(r => r.AddAsync(It.IsAny<AgentTokenPack>()), Times.Never);
    }

    [Fact]
    public async Task AddAsync_ShouldThrowNotFound_WhenTheCallerIsNotAMember()
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, 99)).ReturnsAsync((Agent?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.AddAsync(AgentId, 99, 1_000_000));

        _balancesMock.Verify(r => r.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ListAsync_ShouldReturnThePacks_ForAnyMember()
    {
        ArrangeAgent();
        var now = DateTime.UtcNow;
        _packsMock.Setup(r => r.ListByAgentAsync(AgentId, TokenPackService.ListLimit)).ReturnsAsync(new List<AgentTokenPack>
        {
            new() { AgentId = AgentId, Tokens = 5_000_000, AddedBy = new User { Name = "Rodrigo" }, CreatedAt = now },
            new() { AgentId = AgentId, Tokens = 1_000_000, CreatedAt = now.AddDays(-1) }
        });

        var list = await _sut.ListAsync(AgentId, MemberId);

        Assert.Equal(2, list.Packs.Count);
        Assert.Equal(5_000_000, list.Packs[0].Tokens);
        Assert.Equal("Rodrigo", list.Packs[0].AddedBy);
        Assert.Null(list.Packs[1].AddedBy);
    }

    [Fact]
    public async Task ListAsync_ShouldThrowNotFound_WhenTheCallerIsNotAMember()
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, 99)).ReturnsAsync((Agent?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.ListAsync(AgentId, 99));
    }
}
