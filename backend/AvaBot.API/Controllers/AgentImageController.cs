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

    public AgentImageController(AgentImageService imageService)
    {
        _imageService = imageService;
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
            return Ok(Result<AgentImageUploadResultInfo>.Success(new AgentImageUploadResultInfo { ImageUrl = imageUrl }, "Imagem atualizada com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "enviar a imagem");
        }
    }

    /// <summary>Remove a imagem (volta a padrao). So o dono; 200 mesmo sem imagem.</summary>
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
                return NotFound(Result<object>.Failure("Imagem nao encontrada"));

            var etag = new EntityTagHeaderValue($"\"{image.Sha256}\"");
            Response.Headers[HeaderNames.ETag] = etag.ToString();
            Response.Headers[HeaderNames.CacheControl] = CacheControlValue;

            var ifNoneMatch = Request.GetTypedHeaders().IfNoneMatch;
            if (ifNoneMatch != null && ifNoneMatch.Any(t => t.Equals(EntityTagHeaderValue.Any) || t.Compare(etag, useStrongComparison: false)))
                return StatusCode(StatusCodes.Status304NotModified);

            return File(image.Content, image.ContentType);
        }
        catch (Exception ex)
        {
            return StatusCode(500, Result<object>.Failure($"Erro ao obter a imagem: {ex.Message}"));
        }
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
