using Microsoft.Extensions.DependencyInjection;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Application.Services.AgentFunctions.Functions;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.AgentFunctions.Functions;

/// <summary>Base de conhecimento do agente (antes KnowledgeTools): so documentos do agente do contexto.</summary>
public class KnowledgeFunctionsTest
{
    private const long AgentId = AgentFunctionTestContext.AgentId;
    private readonly AgentFunctionTestContext _ctx = new();
    private readonly Mock<IKnowledgeFileRepository<KnowledgeFile>> _fileRepoMock = new();
    private readonly Mock<IKnowledgeChunkRepository> _chunkRepoMock = new();

    public KnowledgeFunctionsTest()
    {
        _ctx.Services.AddSingleton(new KnowledgeFileService(_ctx.Agents.Object, _fileRepoMock.Object, _chunkRepoMock.Object,
            new Mock<IServiceScopeFactory>().Object));
        _ctx.Arrange();

        _fileRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync(new List<KnowledgeFile>
        {
            new() { KnowledgeFileId = 1, AgentId = AgentId, FileName = "politica.md", FileSize = 10 }
        });
        _fileRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new KnowledgeFile { KnowledgeFileId = 1, AgentId = AgentId, FileName = "politica.md" });
        _fileRepoMock.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(new KnowledgeFile { KnowledgeFileId = 2, AgentId = 99, FileName = "alheio.md" });
    }

    [Fact]
    public async Task ListarDocumentos_ShouldListTheDocumentsOfTheContextAgent()
    {
        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("listar_documentos"));

        Assert.Contains("politica.md", json);
        _fileRepoMock.Verify(r => r.GetByAgentIdAsync(AgentId), Times.Once);
    }

    [Fact]
    public async Task AdicionarDocumento_ShouldAppendMd_AndCreateItOnTheContextAgent()
    {
        KnowledgeFile? created = null;
        _fileRepoMock.Setup(r => r.CreateAsync(It.IsAny<KnowledgeFile>()))
            .Callback<KnowledgeFile>(f => created = f)
            .ReturnsAsync((KnowledgeFile f) => { f.KnowledgeFileId = 30; return f; });

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("adicionar_documento", new { fileName = "trocas", content = "# Trocas" }));

        Assert.NotNull(created);
        Assert.Equal(AgentId, created!.AgentId);
        Assert.Equal("trocas.md", created.FileName);
        Assert.Contains("\"knowledgeFileId\":30", json);
    }

    [Fact]
    public async Task AdicionarDocumento_ShouldRequireTheContent()
    {
        var result = await _ctx.RunAsync("adicionar_documento", new { fileName = "trocas.md" });

        Assert.Equal(AgentFunctionArgs.RequiredMessage("content"), AgentFunctionTestContext.Error(result));
        _fileRepoMock.Verify(r => r.CreateAsync(It.IsAny<KnowledgeFile>()), Times.Never);
    }

    [Fact]
    public async Task RemoverDocumento_ShouldAnswerNotFound_ForADocumentOfAnotherAgent()
    {
        var result = await _ctx.RunAsync("remover_documento", new { knowledgeFileId = 2 });

        Assert.Equal(KnowledgeFunctions.DocumentNotFoundMessage, AgentFunctionTestContext.Error(result));
        _fileRepoMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task RemoverDocumento_ByToken_ShouldRemoveDirectly()
    {
        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("remover_documento", new { knowledgeFileId = 1 }));

        Assert.Contains("Documento removido", json);
        _chunkRepoMock.Verify(r => r.DeleteChunksByFileIdAsync(1), Times.Once);
        _fileRepoMock.Verify(r => r.DeleteAsync(1), Times.Once);
    }

    [Fact]
    public async Task ReprocessarDocumento_ShouldAnswerNotFound_ForAnUnknownDocument()
    {
        var result = await _ctx.RunAsync("reprocessar_documento", new { knowledgeFileId = 404 });

        Assert.Equal(KnowledgeFunctions.DocumentNotFoundMessage, AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task RemoverDocumento_Summary_ShouldNameTheDocument()
    {
        var function = _ctx.Function("remover_documento");

        var summary = await function.DescribeAsync(_ctx.Context(), AgentFunctionTestContext.Args(new { knowledgeFileId = 1 }), CancellationToken.None);

        Assert.Contains("politica.md", summary);
    }

    [Fact]
    public async Task RemoverDocumento_Summary_ShouldFallBackToTheTitle_WhenTheIdIsMissing()
    {
        var function = _ctx.Function("remover_documento");

        var summary = await function.DescribeAsync(_ctx.Context(), AgentFunctionTestContext.Args(null), CancellationToken.None);

        Assert.Equal(function.Title, summary);
    }
}
