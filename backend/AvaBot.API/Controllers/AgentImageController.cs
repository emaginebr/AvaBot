using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Imagem do agente (feature 028, research R6): envio e remocao pelo dono, leitura publica com ETag.
/// Feature 030: escolha de imagem pronta pelo dono, lista da galeria e previa publica das imagens prontas.
/// Sem imagem ou sem customBranding no plano, o cliente usa a imagem padrao.
/// </summary>
[Authorize]
[ApiController]
public class AgentImageController : ControllerBase
{
    /// <summary>Corpo maximo do multipart: a imagem (2 MB) mais cabecalhos e fronteiras.</summary>
    public const long MaxRequestBytes = AgentImage.MaxSizeBytes + 64 * 1024;
    public const string CacheControlValue = "public, max-age=300";

    private readonly AgentImageService _imageService;
    private readonly AgentImagePresetCatalog _presets;
    private readonly IValidator<AgentImagePresetSelectInfo> _presetValidator;

    public AgentImageController(
        AgentImageService imageService,
        AgentImagePresetCatalog presets,
        IValidator<AgentImagePresetSelectInfo> presetValidator)
    {
        _imageService = imageService;
        _presets = presets;
        _presetValidator = presetValidator;
    }

    /// <summary>Envia ou substitui a imagem (PNG, JPG ou WebP ate 2 MB, campo "file"). So o dono.</summary>
    [HttpPut("agents/{id:long}/image")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = AgentImage.MaxSizeBytes)]
    public async Task<IActionResult> Upload(long id)
    {
        try
        {
            if (!Request.HasFormContentType)
                return BadRequest(Result<object>.Failure(AgentImageService.InvalidTypeMessage));

            IFormCollection form;
            try
            {
                form = await Request.ReadFormAsync(HttpContext.RequestAborted);
            }
            catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
            {
                // Corpo ou arquivo acima do limite da rota.
                return BadRequest(Result<object>.Failure(AgentImageService.TooLargeMessage));
            }

            var file = form.Files.GetFile("file");
            if (file == null || file.Length == 0)
                return BadRequest(Result<object>.Failure(AgentImageService.InvalidTypeMessage));
            if (file.Length > AgentImage.MaxSizeBytes)
                return BadRequest(Result<object>.Failure(AgentImageService.TooLargeMessage));

            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, HttpContext.RequestAborted);

            var imageUrl = await _imageService.UploadAsync(id, User.GetUserId(), buffer.ToArray());
            return Ok(Result<AgentImageUploadResultInfo>.Success(
                new AgentImageUploadResultInfo { ImageUrl = imageUrl, ImagePreset = null }, "Imagem atualizada com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "enviar a imagem");
        }
    }

    /// <summary>
    /// Escolhe uma imagem pronta (feature 030) e descarta a imagem propria. So o dono e com customBranding;
    /// chave vazia, desconhecida ou retirada: 400 "Imagem não encontrada.".
    /// </summary>
    [HttpPut("agents/{id:long}/image/preset")]
    public async Task<IActionResult> SelectPreset(long id, [FromBody] AgentImagePresetSelectInfo info)
    {
        try
        {
            var validation = await _presetValidator.ValidateAsync(info ?? new AgentImagePresetSelectInfo());
            if (!validation.IsValid)
            {
                var errors = validation.Errors.Select(e => e.ErrorMessage).ToArray();
                return BadRequest(Result<object>.Failure(errors[0], errors));
            }

            var result = await _imageService.SelectPresetAsync(id, User.GetUserId(), info!.Preset);
            return Ok(Result<AgentImageUploadResultInfo>.Success(result, "Imagem atualizada com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "escolher a imagem");
        }
    }

    /// <summary>Remove a imagem propria e a escolha de imagem pronta (volta a padrao). So o dono; 200 mesmo sem imagem.</summary>
    [HttpDelete("agents/{id:long}/image")]
    public async Task<IActionResult> Delete(long id)
    {
        try
        {
            await _imageService.DeleteAsync(id, User.GetUserId());
            return Ok(Result<AgentImageUploadResultInfo>.Success(new AgentImageUploadResultInfo { ImageUrl = null }, "Imagem removida"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "remover a imagem");
        }
    }

    /// <summary>Bytes da imagem do agente, com ETag e cache de 5 minutos. Sem imagem: 404.</summary>
    [AllowAnonymous]
    [HttpGet("agents/{slug}/image")]
    public async Task<IActionResult> Get(string slug)
    {
        try
        {
            var image = await _imageService.GetPublicAsync(slug);
            if (image == null)
                return NotFound(Result<object>.Failure(AgentImageService.PresetNotFoundMessage));

            return ServeImage(image.Content, image.ContentType, image.Sha256);
        }
        catch (Exception ex)
        {
            return StatusCode(500, Result<object>.Failure($"Erro ao obter a imagem: {ex.Message}"));
        }
    }

    /// <summary>Imagens prontas da galeria (feature 030): so as ativas, na ordem.</summary>
    [HttpGet("agent-image-presets")]
    public IActionResult ListPresets()
    {
        try
        {
            var presets = _presets.ListActive()
                .Select(p => new AgentImagePresetInfo
                {
                    Key = p.Key,
                    Name = p.Name,
                    ImageUrl = AgentImagePresetCatalog.BuildPreviewUrl(p)
                })
                .ToList();
            return Ok(Result<List<AgentImagePresetInfo>>.Success(presets));
        }
        catch (Exception ex)
        {
            return StatusCode(500, Result<object>.Failure($"Erro ao listar as imagens: {ex.Message}"));
        }
    }

    /// <summary>Previa de uma imagem pronta (feature 030), inclusive retirada, com ETag e cache de 5 minutos.</summary>
    [AllowAnonymous]
    [HttpGet("agent-image-presets/{key}/image")]
    public IActionResult GetPresetImage(string key)
    {
        try
        {
            var preset = _presets.Find(key);
            if (preset == null)
                return NotFound(Result<object>.Failure(AgentImageService.PresetNotFoundMessage));

            return ServeImage(preset.Content, preset.ContentType, preset.Sha256);
        }
        catch (Exception ex)
        {
            return StatusCode(500, Result<object>.Failure($"Erro ao obter a imagem: {ex.Message}"));
        }
    }

    /// <summary>Bytes com ETag (SHA-256) e cache de 5 minutos; If-None-Match igual devolve 304.</summary>
    private IActionResult ServeImage(byte[] content, string contentType, string sha256)
    {
        var etag = new EntityTagHeaderValue($"\"{sha256}\"");
        Response.Headers[HeaderNames.ETag] = etag.ToString();
        Response.Headers[HeaderNames.CacheControl] = CacheControlValue;

        var ifNoneMatch = Request.GetTypedHeaders().IfNoneMatch;
        if (ifNoneMatch != null && ifNoneMatch.Any(t => t.Equals(EntityTagHeaderValue.Any) || t.Compare(etag, useStrongComparison: false)))
            return StatusCode(StatusCodes.Status304NotModified);

        return File(content, contentType);
    }

    private IActionResult Failure(Exception ex, string action) => ex switch
    {
        AgentOwnerRequiredException owner => StatusCode(StatusCodes.Status403Forbidden, Result<object>.Failure(owner.Message)),
        KeyNotFoundException => NotFound(Result<object>.Failure("Agente nao encontrado")),
        UnauthorizedAccessException => Unauthorized(Result<object>.Failure("Credenciais invalidas")),
        ArgumentException argument => BadRequest(Result<object>.Failure(argument.Message, new[] { argument.Message })),
        _ => StatusCode(500, Result<object>.Failure($"Erro ao {action}."))
    };
}
