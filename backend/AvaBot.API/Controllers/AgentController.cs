using AutoMapper;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.DTO;
using AvaBot.Domain.Models;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.Application.Services.AiConfig;
using AvaBot.API.Auth;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.API.Controllers;

[Authorize]
[ApiController]
[Route("agents")]
public class AgentController : ControllerBase
{
    private readonly AgentService _agentService;
    private readonly SearchService _searchService;
    private readonly ChatService _chatService;
    private readonly AgentAiConfigService _aiConfigService;
    private readonly AgentImageService _imageService;
    private readonly IAgentPlanPolicy _planPolicy;
    private readonly IValidator<AgentInsertInfo> _insertValidator;
    private readonly IMapper _mapper;
    // Feature 033: conta congelada (plano pago vencido). Nulo so nos testes antigos.
    private readonly IAgentFreezeService? _freeze;

    public AgentController(
        AgentService agentService,
        SearchService searchService,
        ChatService chatService,
        AgentAiConfigService aiConfigService,
        AgentImageService imageService,
        IAgentPlanPolicy planPolicy,
        IValidator<AgentInsertInfo> insertValidator,
        IMapper mapper,
        IAgentFreezeService? freeze = null)
    {
        _agentService = agentService;
        _searchService = searchService;
        _chatService = chatService;
        _aiConfigService = aiConfigService;
        _imageService = imageService;
        _planPolicy = planPolicy;
        _insertValidator = insertValidator;
        _mapper = mapper;
        _freeze = freeze;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        try
        {
            var agents = await _agentService.GetAllAsync(User.GetUserId());
            var userId = User.GetUserId();
            // Feature 028: imageUrl de todos os agentes numa consulta so.
            var imageUrls = await _imageService.GetImageUrlsAsync(agents);
            var result = agents.Select(a =>
            {
                var info = ToInfoWithoutImage(a, userId);
                info.ImageUrl = imageUrls.GetValueOrDefault(a.AgentId);
                return info;
            }).ToList();
            return Ok(Result<List<AgentInfo>>.Success(result, "Agentes listados com sucesso"));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }

        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    [AllowAnonymous]
    [HttpGet("{slug}")]
    public async Task<IActionResult> GetBySlug(string slug)
    {
        try
        {
            var agent = await _agentService.GetBySlugAsync(slug);
            if (agent == null)
                return NotFound(Result<object>.Failure("Agente nao encontrado"));

            // Rota anonima: so dados publicos (nome exibido, imagem, coleta). Nunca credenciais,
            // plano, dono ou configuracao interna do agente.
            var publicInfo = _mapper.Map<AgentChatConfigInfo>(agent);
            publicInfo.DisplayName = _planPolicy.EffectiveName(agent);
            publicInfo.Name = publicInfo.DisplayName;
            publicInfo.ImageUrl = await _imageService.GetImageUrlAsync(agent);
            return Ok(Result<AgentChatConfigInfo>.Success(publicInfo));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }

        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    [AllowAnonymous]
    [HttpGet("{slug}/chat-config")]
    public async Task<IActionResult> GetChatConfig(string slug)
    {
        try
        {
            var agent = await _agentService.GetBySlugAsync(slug);
            if (agent == null)
                return NotFound(Result<object>.Failure("Agente nao encontrado"));

            // Feature 033: a conta congelada responde como o agente suspenso.
            if (agent.Status == 0 || (_freeze != null && (await _freeze.GetAsync(agent)).Frozen))
                return Ok(Result<object>.Failure("Agente temporariamente indisponivel"));

            // Feature 028: nome e imagem efetivos; nunca o plano.
            var config = _mapper.Map<AgentChatConfigInfo>(agent);
            config.DisplayName = _planPolicy.EffectiveName(agent);
            // Endpoint publico: o nome escolhido nao aparece quando o plano nao permite personalizar (FR-006).
            config.Name = config.DisplayName;
            config.ImageUrl = await _imageService.GetImageUrlAsync(agent);
            // Feature 039: cache curto so no sucesso (a aparencia nova chega em ate 1 minuto).
            Response.Headers.CacheControl = "public, max-age=60";
            return Ok(Result<AgentChatConfigInfo>.Success(config));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }

        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] AgentInsertInfo info)
    {
        try
        {
            // Feature 028: plano e ciclo obrigatorios na criacao (FR-005).
            var validation = await _insertValidator.ValidateAsync(info);
            if (!validation.IsValid)
            {
                var errors = validation.Errors.Select(e => e.ErrorMessage).Distinct().ToArray();
                return BadRequest(Result<object>.Failure(errors[0], errors));
            }

            var agent = await _agentService.CreateAsync(info, User.GetUserId());
            var created = await ToInfo(agent, User.GetUserId());
            // Feature 032: o agente nasce no Gratuito; o plano pago pedido vai para a assinatura.
            created.RequiresPayment = _agentService.RequiresPaymentFor(info);
            return Created($"/agents/{agent.Slug}", Result<AgentInfo>.Success(created, "Agente criado com sucesso"));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(Result<object>.Failure(ex.Message));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }

        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, [FromBody] AgentInsertInfo info)
    {
        try
        {
            // Feature 039: na edicao so a aparencia do widget passa pelo validator (plano e ciclo sao da criacao).
            var validation = await _insertValidator.ValidateAsync(info, options => options.IncludeProperties(
                x => x.WidgetColor, x => x.WidgetAvatarStyle, x => x.WidgetGreeting));
            if (!validation.IsValid)
            {
                var errors = validation.Errors.Select(e => e.ErrorMessage).Distinct().ToArray();
                return BadRequest(Result<object>.Failure(errors[0], errors));
            }

            var agent = await _agentService.UpdateAsync(id, info, User.GetUserId());
            if (agent == null)
                return NotFound(Result<object>.Failure("Agente nao encontrado"));

            return Ok(Result<AgentInfo>.Success(await ToInfo(agent, User.GetUserId()), "Agente atualizado com sucesso"));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(Result<object>.Failure(ex.Message));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }

        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    /// <summary>Suspende o agente: para de atender em todos os canais e mantem os dados. So o dono.</summary>
    [HttpPost("{id:long}/suspend")]
    public Task<IActionResult> Suspend(long id) =>
        ChangeStatusAsync(() => _agentService.SuspendAsync(id, User.GetUserId()), "Agente suspenso. Os dados foram mantidos");

    /// <summary>Reativa o agente suspenso. So o dono.</summary>
    [HttpPost("{id:long}/reactivate")]
    public Task<IActionResult> Reactivate(long id) =>
        ChangeStatusAsync(() => _agentService.ReactivateAsync(id, User.GetUserId()), "Agente reativado");

    private async Task<IActionResult> ChangeStatusAsync(Func<Task<Agent>> change, string message)
    {
        try
        {
            var agent = await change();
            return Ok(Result<AgentInfo>.Success(await ToInfo(agent, User.GetUserId()), message));
        }
        catch (KeyNotFoundException)
        {
            return NotFound(Result<object>.Failure("Agente nao encontrado"));
        }
        catch (AgentOwnerRequiredException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, Result<object>.Failure(ex.Message));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    [HttpGet("{id:long}/search")]
    public async Task<IActionResult> Search(long id, [FromQuery] string query, [FromQuery] int topK = 5)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(query))
                return BadRequest(Result<object>.Failure("O parametro 'query' e obrigatorio"));

            if (await _agentService.GetAccessibleByIdAsync(id, User.GetUserId()) == null)
                return NotFound(Result<object>.Failure("Agente nao encontrado"));

            var chunks = await _searchService.SearchAsync(id, query, topK);
            return Ok(Result<List<string>>.Success(chunks, $"{chunks.Count} resultado(s) encontrado(s)"));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }

        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    [HttpPost("{id:long}/test")]
    public async Task<IActionResult> TestQuestion(long id, [FromBody] AgentTestQuestionInfo info)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(info.Query))
                return BadRequest(Result<object>.Failure("O parametro 'query' e obrigatorio"));

            var agent = await _agentService.GetAccessibleByIdAsync(id, User.GetUserId());
            if (agent == null)
                return NotFound(Result<object>.Failure("Agente nao encontrado"));

            if (info.History != null)
            {
                for (var i = 0; i < info.History.Count; i++)
                {
                    var item = info.History[i];

                    if (item.Role is not ("user" or "assistant"))
                        return BadRequest(Result<object>.Failure($"Historico invalido: item {i + 1} tem role '{item.Role}' (use 'user' ou 'assistant')"));

                    if (string.IsNullOrWhiteSpace(item.Content))
                        return BadRequest(Result<object>.Failure($"Historico invalido: item {i + 1} esta vazio"));
                }
            }

            var result = await _chatService.TestMessageAsync(id, agent.SystemPrompt, info.Query, AiUsageChannel.Panel, info.History);
            return Ok(Result<AgentTestResultInfo>.Success(result));
        }
        catch (Exception ex) when (AiServiceUnavailable.Is(ex))
        {
            // Feature 027: sem saldo ou sem modelos da AvaBot configurados (contracts/api.md).
            return StatusCode(503, Result<object>.Failure(AiServiceUnavailable.Message, new[] { AiServiceUnavailable.ErrorCode(ex) }));
        }
        catch (AgentTestFailedException ex)
        {
            // O painel le so a mensagem; o relatorio de calibracao usa as rodadas concluidas em dados.
            return StatusCode(500, new Result<AgentTestResultInfo>
            {
                Sucesso = false,
                Mensagem = ex.Message,
                Dados = ex.PartialResult
            });
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }

        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    /// <summary>AgentInfo com o papel de quem pediu (feature 023), o plano e a imagem (feature 028).</summary>
    private async Task<AgentInfo> ToInfo(Agent agent, long userId)
    {
        var info = ToInfoWithoutImage(agent, userId);
        info.ImageUrl = await _imageService.GetImageUrlAsync(agent);
        return info;
    }

    private AgentInfo ToInfoWithoutImage(Agent agent, long userId)
    {
        var info = _mapper.Map<AgentInfo>(agent);
        info.IsOwner = agent.OwnerUserId == userId;
        _aiConfigService.ApplyEffective(info);
        _planPolicy.Apply(info, agent);
        return info;
    }
}
