using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Recuperacao de senha de ponta a ponta (feature 025). O token so chega por email, entao aqui se
/// conferem a resposta neutra do pedido e a recusa de links invalidos.
/// </summary>
public class AuthControllerTest : TestBase
{
    private const string NeutralMessage = "Se houver uma conta com este email, enviamos as instruções para redefinir a senha.";

    private static async Task<JsonElement> PostAnonymousAsync(string baseUrl, string path, object body)
    {
        var response = await new FlurlClient(baseUrl).Request(path).AllowAnyHttpStatus().PostJsonAsync(body);
        var json = await response.GetJsonAsync<JsonElement>();
        return json;
    }

    [Fact]
    public async Task Forgot_ShouldAnswerTheSame_ForExistingAndUnknownEmails()
    {
        var existing = await new FlurlClient(Settings.BaseUrl).Request("auth/password/forgot")
            .PostJsonAsync(new { email = Settings.Email });
        var unknown = await new FlurlClient(Settings.BaseUrl).Request("auth/password/forgot")
            .PostJsonAsync(new { email = $"ninguem-{Guid.NewGuid():N}@teste.avabot.net" });

        existing.StatusCode.Should().Be(200);
        unknown.StatusCode.Should().Be(200);
        var existingJson = await existing.GetJsonAsync<JsonElement>();
        var unknownJson = await unknown.GetJsonAsync<JsonElement>();
        existingJson.GetProperty("mensagem").GetString().Should().Be(NeutralMessage);
        unknownJson.GetProperty("mensagem").GetString().Should().Be(NeutralMessage);
    }

    [Fact]
    public async Task Forgot_ShouldRejectInvalidEmail()
    {
        var call = () => new FlurlClient(Settings.BaseUrl).Request("auth/password/forgot").PostJsonAsync(new { email = "nao-e-email" });

        (await call.Should().ThrowAsync<FlurlHttpException>()).Which.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task Reset_ShouldRejectUnknownToken()
    {
        var token = "avabot_pwd_" + new string('A', 43);

        var json = await PostAnonymousAsync(Settings.BaseUrl, "auth/password/reset", new { token, newPassword = "SenhaNova12345" });

        json.GetProperty("sucesso").GetBoolean().Should().BeFalse();
        json.GetProperty("mensagem").GetString().Should().Be("Link inválido ou expirado. Peça um novo.");
    }
}
