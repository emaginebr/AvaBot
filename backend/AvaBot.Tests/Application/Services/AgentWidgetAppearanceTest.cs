using Xunit;
using AvaBot.Application.Services;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Tests.Application.Services;

/// <summary>Aparencia do widget do agente (feature 039, T014).</summary>
public class AgentWidgetAppearanceTest
{
    private static Agent ConfiguredAgent() => new()
    {
        AgentId = 1,
        WidgetColor = "#0f766e",
        WidgetAvatarStyle = AgentWidgetAvatarStyle.Round,
        WidgetAllowClose = true,
        WidgetGreeting = "Oi! Quer ajuda?"
    };

    [Fact]
    public void Defaults_ShouldMatchTheDataModel()
    {
        Assert.Equal("#3668fc", AgentWidgetAppearance.DefaultColor);
        Assert.Equal("Olá! Como posso ajudar?", AgentWidgetAppearance.DefaultGreeting);
        Assert.Equal(120, AgentWidgetAppearance.MaxGreetingLength);
    }

    [Fact]
    public void NewAgent_ShouldStartWithTheDefaultAppearance()
    {
        var agent = new Agent();

        Assert.Null(agent.WidgetColor);
        Assert.Equal(AgentWidgetAvatarStyle.Large, agent.WidgetAvatarStyle);
        Assert.False(agent.WidgetAllowClose);
        Assert.Null(agent.WidgetGreeting);
    }

    // ---------- Apply ----------

    [Fact]
    public void Apply_ShouldKeepTheCurrentValues_WhenAllFieldsAreNull()
    {
        var agent = ConfiguredAgent();

        AgentWidgetAppearance.Apply(agent, new AgentInsertInfo { Name = "X" });

        Assert.Equal("#0f766e", agent.WidgetColor);
        Assert.Equal(AgentWidgetAvatarStyle.Round, agent.WidgetAvatarStyle);
        Assert.True(agent.WidgetAllowClose);
        Assert.Equal("Oi! Quer ajuda?", agent.WidgetGreeting);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Apply_ShouldResetColorAndGreetingToNull_WhenEmpty(string empty)
    {
        var agent = ConfiguredAgent();

        AgentWidgetAppearance.Apply(agent, new AgentInsertInfo { WidgetColor = empty, WidgetGreeting = empty });

        Assert.Null(agent.WidgetColor);
        Assert.Null(agent.WidgetGreeting);
        // Os demais campos nao vieram: continuam como estavam.
        Assert.Equal(AgentWidgetAvatarStyle.Round, agent.WidgetAvatarStyle);
        Assert.True(agent.WidgetAllowClose);
    }

    [Theory]
    [InlineData("#3668FC", "#3668fc")]
    [InlineData("#0F766E", "#0f766e")]
    [InlineData(" #AbCdEf ", "#abcdef")]
    public void Apply_ShouldStoreTheColorInLowerCase(string input, string expected)
    {
        var agent = new Agent();

        AgentWidgetAppearance.Apply(agent, new AgentInsertInfo { WidgetColor = input });

        Assert.Equal(expected, agent.WidgetColor);
    }

    [Fact]
    public void Apply_ShouldTrimTheGreeting()
    {
        var agent = new Agent();

        AgentWidgetAppearance.Apply(agent, new AgentInsertInfo { WidgetGreeting = "  Oi! Quer ajuda com seu pedido?  " });

        Assert.Equal("Oi! Quer ajuda com seu pedido?", agent.WidgetGreeting);
    }

    [Theory]
    [InlineData(1, AgentWidgetAvatarStyle.Large)]
    [InlineData(2, AgentWidgetAvatarStyle.Small)]
    [InlineData(3, AgentWidgetAvatarStyle.Round)]
    public void Apply_ShouldStoreTheAvatarStyle(int style, AgentWidgetAvatarStyle expected)
    {
        var agent = new Agent();

        AgentWidgetAppearance.Apply(agent, new AgentInsertInfo { WidgetAvatarStyle = style });

        Assert.Equal(expected, agent.WidgetAvatarStyle);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Apply_ShouldStoreAllowClose_WhenInformed(bool allowClose)
    {
        var agent = new Agent { WidgetAllowClose = !allowClose };

        AgentWidgetAppearance.Apply(agent, new AgentInsertInfo { WidgetAllowClose = allowClose });

        Assert.Equal(allowClose, agent.WidgetAllowClose);
    }

    [Fact]
    public void Apply_ShouldStoreAllFourFields()
    {
        var agent = new Agent();

        AgentWidgetAppearance.Apply(agent, new AgentInsertInfo
        {
            WidgetColor = "#0F766E",
            WidgetAvatarStyle = 3,
            WidgetAllowClose = true,
            WidgetGreeting = "Oi! Quer ajuda com seu pedido?"
        });

        Assert.Equal("#0f766e", agent.WidgetColor);
        Assert.Equal(AgentWidgetAvatarStyle.Round, agent.WidgetAvatarStyle);
        Assert.True(agent.WidgetAllowClose);
        Assert.Equal("Oi! Quer ajuda com seu pedido?", agent.WidgetGreeting);
    }

    // ---------- Resolve / ToStyleKey ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ResolveColor_ShouldReturnTheDefault_WhenNullOrEmpty(string? color)
    {
        Assert.Equal(AgentWidgetAppearance.DefaultColor, AgentWidgetAppearance.ResolveColor(color));
    }

    [Fact]
    public void ResolveColor_ShouldReturnTheStoredColor()
    {
        Assert.Equal("#0f766e", AgentWidgetAppearance.ResolveColor("#0f766e"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ResolveGreeting_ShouldReturnTheDefault_WhenNullOrEmpty(string? greeting)
    {
        Assert.Equal(AgentWidgetAppearance.DefaultGreeting, AgentWidgetAppearance.ResolveGreeting(greeting));
    }

    [Fact]
    public void ResolveGreeting_ShouldReturnTheStoredGreeting()
    {
        Assert.Equal("Oi! Quer ajuda?", AgentWidgetAppearance.ResolveGreeting("Oi! Quer ajuda?"));
    }

    [Theory]
    [InlineData(AgentWidgetAvatarStyle.Large, "large")]
    [InlineData(AgentWidgetAvatarStyle.Small, "small")]
    [InlineData(AgentWidgetAvatarStyle.Round, "round")]
    public void ToStyleKey_ShouldReturnThePublicKey(AgentWidgetAvatarStyle style, string expected)
    {
        Assert.Equal(expected, AgentWidgetAppearance.ToStyleKey(style));
    }
}
