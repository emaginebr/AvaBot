using Xunit;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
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
    private readonly Mock<IAgentPurchaseRepository<AgentPurchase>> _purchasesMock = new();
    private readonly Mock<IUserRepository<User>> _usersMock = new();
    private readonly Mock<IEmailNotificationService> _emailsMock = new();
    private readonly TokenPackService _sut;

    public TokenPackServiceTest()
    {
        _sut = CreateSut(null);
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).ReturnsAsync((AgentPurchase p) => p);
        _packsMock.Setup(r => r.AddAsync(It.IsAny<AgentTokenPack>())).ReturnsAsync((AgentTokenPack p) => p);
    }

    private TokenPackService CreateSut(IUnitOfWork? unitOfWork) =>
        new(_agentsMock.Object, _packsMock.Object, _balancesMock.Object, _quotaMock.Object,
            ControllerTestHelpers.PlanPolicy(), new AgentPurchaseService(_purchasesMock.Object, _agentsMock.Object),
            _usersMock.Object, _emailsMock.Object, NullLogger<TokenPackService>.Instance, unitOfWork);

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

    // ---------- Compra e email (feature 031) ----------

    private static readonly User OwnerUser = new() { UserId = OwnerId, Name = "Rodrigo", Email = "rodrigo@x.com", Status = 1 };

    [Fact]
    public async Task AddAsync_ShouldRecordThePurchase_AndEnqueueTheEmailWithTheTokensAndTheBalance()
    {
        ArrangeAgent();
        _usersMock.Setup(r => r.GetByIdAsync(OwnerId)).ReturnsAsync(OwnerUser);
        _quotaMock.Setup(q => q.GetStatusAsync(AgentId, true)).ReturnsAsync(new TokenQuotaInfo { ExtraTokens = 6_000_000 });
        AgentPurchase? saved = null;
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback<AgentPurchase>(p => saved = p)
            .ReturnsAsync((AgentPurchase p) => p);
        AgentTokenPack? pack = null;
        _packsMock.Setup(r => r.AddAsync(It.IsAny<AgentTokenPack>())).Callback<AgentTokenPack>(p => pack = p)
            .ReturnsAsync((AgentTokenPack p) => p);

        await _sut.AddAsync(AgentId, OwnerId, 5_000_000);

        Assert.NotNull(saved);
        Assert.Equal(AgentId, saved!.AgentId);
        Assert.Equal(PurchaseType.TokenPack, saved.Type);
        Assert.Equal(5_000_000, saved.Tokens);
        Assert.Null(saved.Amount);
        Assert.Equal(OwnerId, saved.UserId);
        Assert.Equal(pack!.CreatedAt, saved.CreatedAt);
        _emailsMock.Verify(e => e.EnqueueTokensPurchased(OwnerUser, It.Is<Agent>(a => a.AgentId == AgentId), 5_000_000, 6_000_000,
            "Rodrigo", saved.CreatedAt), Times.Once);
    }

    [Fact]
    public async Task AddAsync_ShouldUseTheLoadedOwner_WithoutQueryingTheUsers()
    {
        var agent = ArrangeAgent();
        agent.Owner = OwnerUser;
        _quotaMock.Setup(q => q.GetStatusAsync(AgentId, true)).ReturnsAsync(new TokenQuotaInfo { ExtraTokens = 1_000_000 });

        await _sut.AddAsync(AgentId, OwnerId, 1_000_000);

        _usersMock.Verify(r => r.GetByIdAsync(It.IsAny<long>()), Times.Never);
        _emailsMock.Verify(e => e.EnqueueTokensPurchased(OwnerUser, agent, 1_000_000, 1_000_000, "Rodrigo", It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task AddAsync_ShouldEnqueueTheEmailOnlyAfterSavingEverything()
    {
        ArrangeAgent();
        _usersMock.Setup(r => r.GetByIdAsync(OwnerId)).ReturnsAsync(OwnerUser);
        var calls = new List<string>();
        _balancesMock.Setup(r => r.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>())).Callback(() => calls.Add("balance"));
        _packsMock.Setup(r => r.AddAsync(It.IsAny<AgentTokenPack>())).Callback(() => calls.Add("pack"))
            .ReturnsAsync((AgentTokenPack p) => p);
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback(() => calls.Add("purchase"))
            .ReturnsAsync((AgentPurchase p) => p);
        _quotaMock.Setup(q => q.GetStatusAsync(AgentId, true)).ReturnsAsync(new TokenQuotaInfo { ExtraTokens = 1_000_000 });
        _emailsMock.Setup(e => e.EnqueueTokensPurchased(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<long>(), It.IsAny<long>(),
            It.IsAny<string>(), It.IsAny<DateTime>())).Callback(() => calls.Add("email"));

        await _sut.AddAsync(AgentId, OwnerId, 1_000_000);

        Assert.Equal(new[] { "balance", "pack", "purchase", "email" }, calls);
    }

    [Fact]
    public async Task AddAsync_ShouldFailWithoutEmail_WhenThePurchaseCannotBeSaved()
    {
        ArrangeAgent();
        _usersMock.Setup(r => r.GetByIdAsync(OwnerId)).ReturnsAsync(OwnerUser);
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).ThrowsAsync(new InvalidOperationException("banco fora"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.AddAsync(AgentId, OwnerId, 1_000_000));

        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AddAsync_ShouldStillCredit_WhenTheEmailFails()
    {
        ArrangeAgent();
        _usersMock.Setup(r => r.GetByIdAsync(OwnerId)).ReturnsAsync(OwnerUser);
        var status = new TokenQuotaInfo { ExtraTokens = 1_000_000 };
        _quotaMock.Setup(q => q.GetStatusAsync(AgentId, true)).ReturnsAsync(status);
        _emailsMock.Setup(e => e.EnqueueTokensPurchased(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<long>(), It.IsAny<long>(),
            It.IsAny<string>(), It.IsAny<DateTime>())).Throws(new InvalidOperationException("fila cheia"));

        var result = await _sut.AddAsync(AgentId, OwnerId, 1_000_000);

        Assert.Same(status, result);
        _balancesMock.Verify(r => r.AddExtraAsync(AgentId, 1_000_000), Times.Once);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Once);
    }

    [Fact]
    public async Task AddAsync_ShouldNotRecordNorEmail_WhenThePackIsRefused()
    {
        ArrangeAgent();

        await Assert.ThrowsAsync<ArgumentException>(() => _sut.AddAsync(AgentId, OwnerId, 2_000_000));
        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.AddAsync(AgentId, MemberId, 1_000_000));

        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    // ---------- Transacao (feature 031, research R6) ----------

    private static Mock<IUnitOfWork> TransactionMock(List<string> calls)
    {
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()))
            .Returns(async (Func<Task> work) =>
            {
                calls.Add("begin");
                await work();
                calls.Add("commit");
            });
        return uow;
    }

    private void TrackWrites(List<string> calls)
    {
        _usersMock.Setup(r => r.GetByIdAsync(OwnerId)).ReturnsAsync(OwnerUser);
        _balancesMock.Setup(r => r.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>())).Callback(() => calls.Add("balance"));
        _packsMock.Setup(r => r.AddAsync(It.IsAny<AgentTokenPack>())).Callback(() => calls.Add("pack"))
            .ReturnsAsync((AgentTokenPack p) => p);
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback(() => calls.Add("purchase"))
            .ReturnsAsync((AgentPurchase p) => p);
        _quotaMock.Setup(q => q.GetStatusAsync(AgentId, true)).ReturnsAsync(new TokenQuotaInfo { ExtraTokens = 1_000_000 });
        _emailsMock.Setup(e => e.EnqueueTokensPurchased(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<long>(), It.IsAny<long>(),
            It.IsAny<string>(), It.IsAny<DateTime>())).Callback(() => calls.Add("email"));
    }

    [Fact]
    public async Task AddAsync_ShouldSaveEverythingInsideOneTransaction_AndEnqueueTheEmailAfterTheCommit()
    {
        ArrangeAgent();
        var calls = new List<string>();
        TrackWrites(calls);
        var uow = TransactionMock(calls);

        var result = await CreateSut(uow.Object).AddAsync(AgentId, OwnerId, 1_000_000);

        Assert.Equal(1_000_000, result.ExtraTokens);
        Assert.Equal(new[] { "begin", "balance", "pack", "purchase", "commit", "email" }, calls);
        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Once);
    }

    [Fact]
    public async Task AddAsync_ShouldPropagateThePurchaseErrorThroughTheTransaction_WithoutEmail()
    {
        ArrangeAgent();
        var calls = new List<string>();
        TrackWrites(calls);
        var failure = new InvalidOperationException("banco fora");
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback(() => calls.Add("purchase")).ThrowsAsync(failure);
        var uow = TransactionMock(calls);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSut(uow.Object).AddAsync(AgentId, OwnerId, 1_000_000));

        Assert.Same(failure, ex);
        Assert.Equal(new[] { "begin", "balance", "pack", "purchase" }, calls);
        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Once);
        _quotaMock.Verify(q => q.GetStatusAsync(It.IsAny<long>(), It.IsAny<bool>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AddAsync_ShouldNotEnqueueTheEmail_WhenTheCommitFails()
    {
        ArrangeAgent();
        var calls = new List<string>();
        TrackWrites(calls);
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()))
            .Returns(async (Func<Task> work) =>
            {
                await work();
                throw new InvalidOperationException("commit falhou");
            });

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSut(uow.Object).AddAsync(AgentId, OwnerId, 1_000_000));

        Assert.DoesNotContain("email", calls);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2_000_000)]
    public async Task AddAsync_ShouldNotOpenATransaction_WhenThePackIsInvalid(long tokens)
    {
        ArrangeAgent();
        var uow = new Mock<IUnitOfWork>();

        await Assert.ThrowsAsync<ArgumentException>(() => CreateSut(uow.Object).AddAsync(AgentId, OwnerId, tokens));

        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Never);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AddAsync_ShouldNotOpenATransaction_WhenTheCallerIsNotTheOwner()
    {
        ArrangeAgent();
        var uow = new Mock<IUnitOfWork>();

        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => CreateSut(uow.Object).AddAsync(AgentId, MemberId, 1_000_000));

        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Never);
    }
}
