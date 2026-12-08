using Microsoft.AspNetCore.Mvc;
using AvaBot.DTO;

namespace AvaBot.API.Filters;

/// <summary>
/// Rotas cujo corpo pode trazer dados de cartao ou CPF/CNPJ (feature 032, T033). Um erro de model binding nessas
/// rotas responde 400 com uma mensagem fixa, sem os erros do ModelState (que podem citar o caminho do campo e,
/// em conversores, trechos do valor enviado).
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, Inherited = true)]
public sealed class SensitivePayloadAttribute : Attribute
{
    public const string InvalidPayloadMessage = "Dados inválidos. Confira os campos e tente de novo.";

    /// <summary>
    /// Envolve o InvalidModelStateResponseFactory padrao: nas rotas marcadas, devolve o envelope Result com a
    /// mensagem fixa; nas demais, mantem o comportamento atual.
    /// </summary>
    public static Func<ActionContext, IActionResult> WrapFactory(Func<ActionContext, IActionResult> inner) => context =>
    {
        var sensitive = context.ActionDescriptor.EndpointMetadata.OfType<SensitivePayloadAttribute>().Any();
        if (!sensitive)
            return inner(context);

        return new BadRequestObjectResult(Result<object>.Failure(InvalidPayloadMessage, new[] { InvalidPayloadMessage }));
    };
}
