using AvaBot.Infra.Repository;
using Xunit;

namespace AvaBot.Tests.Infra.Repository;

public class KnowledgeSearchTextTest
{
    [Theory]
    [InlineData("Ação", "acao")]
    [InlineData("AÇÃO", "acao")]
    [InlineData("Horário de Atendimento", "horario de atendimento")]
    [InlineData("pão, maçã e café", "pao, maca e cafe")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize_ShouldLowercaseAndRemoveAccents(string? input, string expected)
    {
        Assert.Equal(expected, KnowledgeSearchText.Normalize(input));
    }

    [Fact]
    public void Normalize_ShouldGiveSameResult_ForAccentedAndUnaccentedText()
    {
        Assert.Equal(KnowledgeSearchText.Normalize("Informações"), KnowledgeSearchText.Normalize("informacoes"));
    }

    [Fact]
    public void BuildOrQuery_ShouldJoinNormalizedTermsWithOr()
    {
        Assert.Equal("horario | loja | abre", KnowledgeSearchText.BuildOrQuery("Horário: a loja abre?"));
    }

    [Theory]
    [InlineData("Qual o horário da loja?", "horario | loja")]
    [InlineData("Quem é presidente Quais são?", "presidente")]
    [InlineData("Quais são os membros da ABIPESCA?", "membros | abipesca")]
    [InlineData("Você tem informações sobre o BRS Aqua?", "informacoes | brs | aqua")]
    public void BuildOrQuery_ShouldDropQuestionAndLinkingWords(string input, string expected)
    {
        // Regressao: sem acento, "quais", "sao" e "quem" nao caem nas stopwords do to_tsquery e, sem
        // IDF no ts_rank, levavam trechos de FAQ ("Quais sao...") ao topo no lugar do assunto.
        Assert.Equal(expected, KnowledgeSearchText.BuildOrQuery(input));
    }

    [Fact]
    public void BuildOrQuery_ShouldKeepQuestionWords_WhenTheQuestionHasNothingElse()
    {
        Assert.Equal("quais | sao", KnowledgeSearchText.BuildOrQuery("Quais são?"));
    }

    [Fact]
    public void BuildOrQuery_ShouldRemoveDuplicateTerms()
    {
        Assert.Equal("loja | abre", KnowledgeSearchText.BuildOrQuery("loja LOJA abre loja"));
    }

    [Theory]
    [InlineData("x & b", "x | b")]
    [InlineData("!segredo:*", "segredo")]
    [InlineData("(x | y) <-> z", "x | y | z")]
    [InlineData("'; DROP TABLE avabot_agents; --", "drop | table | avabot | agents")]
    public void BuildOrQuery_ShouldStripTsQueryOperators(string input, string expected)
    {
        Assert.Equal(expected, KnowledgeSearchText.BuildOrQuery(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("?!...")]
    [InlineData(null)]
    public void BuildOrQuery_ShouldReturnNull_WhenThereAreNoTerms(string? input)
    {
        Assert.Null(KnowledgeSearchText.BuildOrQuery(input));
    }

    [Fact]
    public void BuildOrQuery_ShouldLimitNumberOfTerms()
    {
        var input = string.Join(' ', Enumerable.Range(1, 200).Select(i => $"termo{i}"));

        var query = KnowledgeSearchText.BuildOrQuery(input)!;

        Assert.Equal(KnowledgeSearchText.MaxTerms, query.Split(" | ").Length);
    }

    [Fact]
    public void BuildOrQuery_ShouldKeepNumbers()
    {
        Assert.Equal("cnpj | 12 | 345", KnowledgeSearchText.BuildOrQuery("CNPJ 12.345"));
    }
}
