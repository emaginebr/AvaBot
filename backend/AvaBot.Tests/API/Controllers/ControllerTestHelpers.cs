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

    /// <summary>Politica de plano com o catalogo inicial (feature 028).</summary>
    public static AvaBot.Application.Services.Plans.IAgentPlanPolicy PlanPolicy() =>
        new AvaBot.Application.Services.Plans.AgentPlanPolicy(
            Options.Create(PlansSettings.CreateDefault()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AvaBot.Application.Services.Plans.AgentPlanPolicy>.Instance);

    /// <summary>AgentImageService com repositorio de imagens vazio (feature 028).</summary>
    public static AvaBot.Application.Services.Plans.AgentImageService ImageService(IAgentRepository<Agent>? agents = null)
    {
        var images = new Mock<IAgentImageRepository<AgentImage>>();
        images.Setup(i => i.GetHashesAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new Dictionary<long, string>());
        return new(agents ?? new Mock<IAgentRepository<Agent>>().Object, images.Object, PlanPolicy(),
            AvaBot.Application.Services.Plans.AgentImagePresetCatalog.Default);
    }

    /// <summary>AgentService real sobre o repositorio de agentes dado (feature 028/029).</summary>
    public static AvaBot.Application.Services.AgentService AgentService(IAgentRepository<Agent> agents, AutoMapper.IMapper? mapper = null) =>
        new(agents, new Mock<ISecretProtector>().Object, mapper ?? new Mock<AutoMapper.IMapper>().Object,
            Mock.Of<AvaBot.Application.Services.Email.IEmailNotificationService>(), Options.Create(new AvaBotModelsSettings()),
            PlanPolicy(), Mock.Of<IAgentPlanChangeRepository<AgentPlanChange>>());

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
