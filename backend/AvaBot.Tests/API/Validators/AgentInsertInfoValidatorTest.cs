using Xunit;
using AvaBot.API.Validators;
using AvaBot.DTO;

namespace AvaBot.Tests.API.Validators;

public class AgentInsertInfoValidatorTest
{
    private readonly AgentInsertInfoValidator _sut;

    public AgentInsertInfoValidatorTest()
    {
        _sut = new AgentInsertInfoValidator();
    }

    [Fact]
    public void Validate_ShouldPass_WhenAllFieldsValid()
    {
        var info = new AgentInsertInfo
        {
            Name = "Test Agent",
            Description = "Agente de teste"
        };

        var result = _sut.Validate(info);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Validate_ShouldFail_WhenNameIsEmpty(string? name)
    {
        var info = new AgentInsertInfo { Name = name! };

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Name");
    }

    [Fact]
    public void Validate_ShouldFail_WhenNameExceedsMaxLength()
    {
        var info = new AgentInsertInfo
        {
            Name = new string('a', 261)
        };

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Name");
    }

    [Fact]
    public void Validate_ShouldPass_WithOnlyTheName()
    {
        // Feature 027: o prompt saiu do cadastro; o agente nasce com o prompt padrao.
        var info = new AgentInsertInfo { Name = "Agent" };

        var result = _sut.Validate(info);

        Assert.True(result.IsValid);
    }
}
