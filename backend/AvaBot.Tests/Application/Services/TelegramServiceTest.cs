using Microsoft.Extensions.Configuration;
using Xunit;
using AvaBot.Application.Services;

namespace AvaBot.Tests.Application.Services;

/// <summary>
/// Endereço do webhook do Telegram por ambiente (feature 024): vem de Telegram:WebhookBaseUrl, para
/// que um bot configurado em homologação não registre o webhook em produção.
/// </summary>
public class TelegramServiceTest
{
    private static IConfiguration Config(string? webhookBaseUrl)
    {
        var values = new Dictionary<string, string?>();
        if (webhookBaseUrl is not null) values["Telegram:WebhookBaseUrl"] = webhookBaseUrl;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void BuildWebhookUrl_ShouldUseTheConfiguredBaseUrl()
    {
        var url = TelegramService.BuildWebhookUrl(Config("https://homolog.avabot.net/api/telegram"), "slug-x");

        Assert.Equal("https://homolog.avabot.net/api/telegram/slug-x/webhook", url);
    }

    [Fact]
    public void BuildWebhookUrl_ShouldKeepTheProductionUrl_WhenNotConfigured()
    {
        var url = TelegramService.BuildWebhookUrl(Config(null), "slug-x");

        Assert.Equal("https://avabot.net/api/telegram/slug-x/webhook", url);
    }

    [Fact]
    public void BuildWebhookUrl_ShouldIgnoreTrailingSlash()
    {
        var url = TelegramService.BuildWebhookUrl(Config("https://homolog.avabot.net/api/telegram/"), "slug-x");

        Assert.Equal("https://homolog.avabot.net/api/telegram/slug-x/webhook", url);
    }
}
