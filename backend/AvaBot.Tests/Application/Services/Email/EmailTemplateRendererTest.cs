using Microsoft.Extensions.Configuration;
using Xunit;
using AvaBot.Application.Services.Email;

namespace AvaBot.Tests.Application.Services.Email;

/// <summary>
/// Teste de contrato dos modelos de email (feature 025, US6): cada modelo do enum existe, usa todos os
/// campos obrigatorios, nao deixa {{ sobrando e codifica os dados no HTML.
/// </summary>
public class EmailTemplateRendererTest
{
    private const string Script = "<script>alert(1)</script>";

    private static EmailTemplateRenderer Renderer(string subjectPrefix = "")
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = "https://homolog.avabot.net/",
            ["Email:SubjectPrefix"] = subjectPrefix
        }).Build();
        return new EmailTemplateRenderer(config, new EmailLinkBuilder(config));
    }

    /// <summary>Valores de exemplo, distintos entre si, para conferir que cada campo aparece.</summary>
    private static Dictionary<string, string> SampleFields(EmailTemplate template) =>
        template.RequiredFields().ToDictionary(f => f, f => $"valor-{f}");

    public static IEnumerable<object[]> AllTemplates() =>
        Enum.GetValues<EmailTemplate>().Select(t => new object[] { t });

    [Theory]
    [MemberData(nameof(AllTemplates))]
    public void Render_ShouldFillEveryRequiredField_InHtmlAndText(EmailTemplate template)
    {
        var rendered = Renderer().Render(template, SampleFields(template));

        Assert.False(string.IsNullOrWhiteSpace(rendered.Subject));
        foreach (var part in new[] { rendered.Subject, rendered.Html, rendered.Text })
        {
            Assert.DoesNotContain("{{", part);
            Assert.DoesNotContain("}}", part);
        }

        foreach (var field in template.RequiredFields())
        {
            Assert.Contains($"valor-{field}", rendered.Html);
            Assert.Contains($"valor-{field}", rendered.Text);
        }

        Assert.Contains("https://homolog.avabot.net", rendered.Html);
        Assert.Contains("<title>", rendered.Html);
        Assert.DoesNotContain("\n", rendered.Subject);
    }

    [Theory]
    [MemberData(nameof(AllTemplates))]
    public void Render_ShouldEncodeDataInHtml_AndKeepItRawInText(EmailTemplate template)
    {
        var fields = SampleFields(template);
        var nameField = template.RequiredFields().First(f => !f.EndsWith("Url"));
        fields[nameField] = Script;

        var rendered = Renderer().Render(template, fields);

        Assert.DoesNotContain(Script, rendered.Html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", rendered.Html);
        Assert.Contains(Script, rendered.Text);
    }

    [Theory]
    [MemberData(nameof(AllTemplates))]
    public void Render_ShouldThrow_WhenARequiredFieldIsMissing(EmailTemplate template)
    {
        var fields = SampleFields(template);
        fields.Remove(template.RequiredFields()[0]);

        Assert.Throws<EmailTemplateException>(() => Renderer().Render(template, fields));
    }

    [Fact]
    public void Render_ShouldApplySubjectPrefix_AndRemoveLineBreaksFromSubject()
    {
        var fields = SampleFields(EmailTemplate.AgentSuspended);
        fields["agentName"] = "Vendas\r\nBcc: alguem@x.com";

        var rendered = Renderer("[Homologação] ").Render(EmailTemplate.AgentSuspended, fields);

        Assert.StartsWith("[Homologação] O agente Vendas", rendered.Subject);
        Assert.DoesNotContain("\r", rendered.Subject);
        Assert.DoesNotContain("\n", rendered.Subject);
    }

    [Fact]
    public void EveryTemplateFolder_ShouldMatchAnEnumValue()
    {
        var expected = Enum.GetValues<EmailTemplate>().Select(t => t.Folder()).OrderBy(f => f).ToList();
        var available = EmailTemplateRenderer.AvailableFolders().OrderBy(f => f).ToList();

        Assert.Equal(expected, available);
    }

    [Fact]
    public void Render_ShouldNotEncodeTheLayoutContent()
    {
        var rendered = Renderer().Render(EmailTemplate.Welcome, SampleFields(EmailTemplate.Welcome));

        // O corpo HTML entra cru na moldura (senao as tags apareceriam como texto).
        Assert.Contains("<p style=", rendered.Html);
        Assert.DoesNotContain("&lt;p", rendered.Html);
    }

    [Fact]
    public void LinkBuilder_ShouldPutResetTokenInFragment()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = "https://homolog.avabot.net/"
        }).Build();
        var links = new EmailLinkBuilder(config);

        Assert.Equal("https://homolog.avabot.net/redefinir-senha#avabot_pwd_abc", links.PasswordReset("avabot_pwd_abc"));
        Assert.Equal("https://homolog.avabot.net/convite/avabot_inv_abc", links.Invite("avabot_inv_abc"));
    }

    [Fact]
    public void LinkBuilder_ShouldDefaultToProduction()
    {
        var links = new EmailLinkBuilder(new ConfigurationBuilder().Build());

        Assert.Equal("https://avabot.net/admin", links.Panel());
    }

    [Fact]
    public void FormatDateTime_ShouldUseBrasiliaTime()
    {
        var formatted = EmailFormatting.FormatDateTime(new DateTime(2026, 12, 6, 17, 30, 0, DateTimeKind.Utc));

        Assert.Equal("06/12/2026 às 14:30", formatted);
    }

    [Theory]
    [InlineData("rodrigo@exemplo.com", "r***@exemplo.com")]
    [InlineData("sem-arroba", "***")]
    [InlineData("", "(vazio)")]
    public void MaskEmail_ShouldHideTheLocalPart(string email, string expected)
    {
        Assert.Equal(expected, EmailFormatting.MaskEmail(email));
    }
}
