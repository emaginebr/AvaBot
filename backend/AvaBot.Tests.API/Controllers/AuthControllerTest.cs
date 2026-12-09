using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Recuperacao de senha de ponta a ponta (feature 025). O token so chega por email, entao aqui se
/// conferem a resposta neutra do pedido e a recusa de links invalidos.
/// Feature 036 (T027): confirmacao do e-mail por codigo. Cada teste cria a propria conta pendente; o codigo
/// so chega por e-mail, entao se conferem o bloqueio do painel, o reenvio e a recusa de um codigo errado.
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

    // ---------- Feature 036: confirmacao do e-mail ----------

    /// <summary>Cadastra uma conta nova (pendente) e devolve um cliente com o token dela.</summary>
    private async Task<IFlurlClient> RegisterPendingAccountAsync()
    {
        var anonymous = new FlurlClient(Settings.BaseUrl);
        var response = await anonymous.Request("auth/register").PostJsonAsync(new
        {
            name = "Teste 036",
            email = $"confirmacao-{Guid.NewGuid():N}@teste.avabot.net",
            password = "SenhaTeste12345"
        });
        response.StatusCode.Should().Be(201);

        var json = await response.GetJsonAsync<JsonElement>();
        var dados = json.GetProperty("dados");
        dados.GetProperty("user").GetProperty("emailVerified").GetBoolean().Should().BeFalse();

        return new FlurlClient(Settings.BaseUrl)
            .WithHeader("Authorization", $"Bearer {dados.GetProperty("token").GetString()}");
    }

    [Fact]
    public async Task PendingAccount_ShouldGet403EmailNotVerified_OnAgents()
    {
        using var client = await RegisterPendingAccountAsync();

        var response = await client.Request("agents").AllowAnyHttpStatus().GetAsync();

        response.StatusCode.Should().Be(403);
        var json = await response.GetJsonAsync<JsonElement>();
        json.GetProperty("sucesso").GetBoolean().Should().BeFalse();
        json.GetProperty("codigo").GetString().Should().Be("email_not_verified");
        json.GetProperty("mensagem").GetString().Should().Be("Confirme seu e-mail para continuar.");
    }

    [Fact]
    public async Task PendingAccount_ShouldGetMe_WithEmailVerifiedFalse()
    {
        using var client = await RegisterPendingAccountAsync();

        var response = await client.Request("auth/me").AllowAnyHttpStatus().GetAsync();

        response.StatusCode.Should().Be(200);
        var json = await response.GetJsonAsync<JsonElement>();
        json.GetProperty("dados").GetProperty("emailVerified").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Resend_ShouldReturn429_WithinSixtySecondsOfTheRegistration()
    {
        using var client = await RegisterPendingAccountAsync();

        var response = await client.Request("auth/email-verification/resend").AllowAnyHttpStatus().PostAsync();

        response.StatusCode.Should().Be(429);
        var json = await response.GetJsonAsync<JsonElement>();
        json.GetProperty("sucesso").GetBoolean().Should().BeFalse();
        json.GetProperty("mensagem").GetString().Should().Be("Aguarde para reenviar o código.");
        json.GetProperty("dados").GetProperty("resendAvailableAt").GetDateTime().Should().BeAfter(DateTime.UtcNow.AddSeconds(-5));
    }

    [Fact]
    public async Task Confirm_ShouldReturn400_WithAttemptsLeft_WhenTheCodeIsWrong()
    {
        using var client = await RegisterPendingAccountAsync();

        // A chance de acertar 000000 por acaso e de 1 em 1 milhao.
        var response = await client.Request("auth/email-verification/confirm").AllowAnyHttpStatus()
            .PostJsonAsync(new { code = "000000" });

        response.StatusCode.Should().Be(400);
        var json = await response.GetJsonAsync<JsonElement>();
        json.GetProperty("sucesso").GetBoolean().Should().BeFalse();
        json.GetProperty("mensagem").GetString().Should().Be("Código inválido ou vencido.");
        json.GetProperty("dados").GetProperty("attemptsLeft").GetInt32().Should().Be(4);
        json.GetProperty("dados").GetProperty("requiresNewCode").GetBoolean().Should().BeFalse();
    }
}
