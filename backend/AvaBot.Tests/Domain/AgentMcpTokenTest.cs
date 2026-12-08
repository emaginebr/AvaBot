using AvaBot.Domain.Models;

namespace AvaBot.Tests.Domain;

/// <summary>Token de acesso MCP do agente (feature 029, research R2): formato, tamanho, hash e prefixo legado.</summary>
public class AgentMcpTokenTest
{
    [Fact]
    public void GenerateToken_ShouldHaveThePrefix_TheExpectedLength_AndOnlyBase64UrlCharacters()
    {
        var token = AgentMcpToken.GenerateToken();

        Assert.StartsWith(AgentMcpToken.Prefix, token);
        Assert.Equal("avabot_agt_", AgentMcpToken.Prefix);
        Assert.Equal(AgentMcpToken.ExpectedLength, token.Length);
        Assert.Equal(54, token.Length);
        Assert.Matches("^avabot_agt_[A-Za-z0-9_-]{43}$", token);
        Assert.True(AgentMcpToken.HasExpectedFormat(token));
    }

    [Fact]
    public void GenerateToken_ShouldBeRandom()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => AgentMcpToken.GenerateToken()).ToHashSet();

        Assert.Equal(50, tokens.Count);
    }

    [Fact]
    public void ComputeHash_ShouldBeDeterministic_LowercaseHexSha256()
    {
        var token = AgentMcpToken.GenerateToken();

        var hash = AgentMcpToken.ComputeHash(token);

        Assert.Equal(hash, AgentMcpToken.ComputeHash(token));
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.DoesNotContain(token, hash);
        Assert.NotEqual(hash, AgentMcpToken.ComputeHash(AgentMcpToken.GenerateToken()));
    }

    [Fact]
    public void ComputeHash_ShouldMatchTheKnownSha256()
    {
        // sha256("abc")
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", AgentMcpToken.ComputeHash("abc"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("avabot_agt_curto")]
    [InlineData("eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiI3In0.assinatura-do-painel")]
    public void HasExpectedFormat_ShouldRejectWhatIsNotAnAgentToken(string? value)
    {
        Assert.False(AgentMcpToken.HasExpectedFormat(value));
    }

    [Fact]
    public void HasExpectedFormat_ShouldRejectALegacyKeyOfTheSameLength()
    {
        var legacy = AgentMcpToken.LegacyPrefix + AgentMcpToken.GenerateToken()[AgentMcpToken.Prefix.Length..];

        Assert.Equal(AgentMcpToken.ExpectedLength, legacy.Length);
        Assert.False(AgentMcpToken.HasExpectedFormat(legacy));
        Assert.True(AgentMcpToken.IsLegacyKey(legacy));
    }

    [Theory]
    [InlineData("avabot_mcp_qualquer-coisa", true)]
    [InlineData("avabot_mcp_", true)]
    [InlineData("AVABOT_MCP_x", false)]
    [InlineData("avabot_agt_x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsLegacyKey_ShouldRecognizeOnlyTheAccountKeyPrefix(string? value, bool expected)
    {
        Assert.Equal(expected, AgentMcpToken.IsLegacyKey(value));
    }

    [Fact]
    public void ExtractPrefix_ShouldReturnTheFirstEightCharactersAfterThePrefix()
    {
        var token = AgentMcpToken.GenerateToken();

        var prefix = AgentMcpToken.ExtractPrefix(token);

        Assert.Equal(AgentMcpToken.TokenPrefixLength, prefix.Length);
        Assert.Equal(token.Substring(AgentMcpToken.Prefix.Length, 8), prefix);
    }

    [Theory]
    [InlineData("avabot_agt_", "")]
    [InlineData("avabot_agt_abc", "abc")]
    [InlineData("x", "")]
    public void ExtractPrefix_ShouldTolerateShortValues(string token, string expected)
    {
        Assert.Equal(expected, AgentMcpToken.ExtractPrefix(token));
    }

    [Theory]
    [InlineData(AgentMcpToken.StatusActive, true)]
    [InlineData(AgentMcpToken.StatusRevoked, false)]
    public void IsActive_ShouldFollowTheStatus(int status, bool expected)
    {
        Assert.Equal(expected, new AgentMcpToken { Status = status }.IsActive);
    }

    [Fact]
    public void NewToken_ShouldStartActive()
    {
        Assert.True(new AgentMcpToken().IsActive);
    }
}
