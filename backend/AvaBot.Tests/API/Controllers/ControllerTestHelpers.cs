using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Domain.Models;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Options;
using Moq;

namespace AvaBot.Tests.API.Controllers;

public static class ControllerTestHelpers
{
    /// <summary>Simula o usuario autenticado do token (claim sub mapeada para NameIdentifier).</summary>
    public static T WithUser<T>(this T controller, long userId) where T : ControllerBase
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
            "TestAuth");

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        return controller;
    }

    /// <summary>Requisicao sem claim de usuario (token antigo, anterior a feature 016).</summary>
    public static T WithoutUser<T>(this T controller) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };

        return controller;
    }

    /// <summary>AgentAiConfigService com dependencias falsas, para controllers e ferramentas MCP (feature 027).</summary>
    public static AgentAiConfigService AiConfigService(
        IAgentRepository<Agent>? agents = null,
        AvaBotModelsSettings? avabotModels = null) =>
        new(
            agents ?? new Mock<IAgentRepository<Agent>>().Object,
            new Mock<ISecretProtector>().Object,
            new Mock<IAiConnectionResolver>().Object,
            new Mock<IAiService>().Object,
            new Mock<ITokenQuotaService>().Object,
            Options.Create(new AiModelsSettings()),
            Options.Create(avabotModels ?? new AvaBotModelsSettings()));
}
