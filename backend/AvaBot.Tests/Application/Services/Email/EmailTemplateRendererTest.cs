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

    // ---------- Feature 031 ----------

    // Feature 032: a frase do pagamento vem no campo paymentNote (PaymentNotes).
    private const string NoChargeSentence = "Nenhuma cobrança foi feita.";
    private const string PixNote = "Pagamento confirmado por PIX em 08/12/2026 15:30.";

    [Fact]
    public void Catalog_ShouldHaveNineteenTemplates()
    {
        Assert.Equal(19, Enum.GetValues<EmailTemplate>().Length);
        Assert.Equal(19, EmailTemplateRenderer.AvailableFolders().Count());
        Assert.Equal("email-verification", EmailTemplate.EmailVerification.Folder());
        Assert.Equal("plan-changed", EmailTemplate.PlanChanged.Folder());
        Assert.Equal("tokens-purchased", EmailTemplate.TokensPurchased.Folder());
    }

    [Fact]
    public void PlanChanged_ShouldRenderTheSubjectInOneLine_AndTheNoChargeSentence()
    {
        var fields = SampleFields(EmailTemplate.PlanChanged);
        fields["changeLabel"] = "Upgrade de plano";
        fields["agentName"] = "Ava";
        fields["toPlan"] = "Business";
        fields["amountLabel"] = "R$ 990,00 por mês";
        fields["paymentNote"] = NoChargeSentence;

        var rendered = Renderer().Render(EmailTemplate.PlanChanged, fields);

        Assert.Equal("Upgrade de plano: Ava agora está no plano Business", rendered.Subject);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(NoChargeSentence), rendered.Html);
        Assert.Contains(NoChargeSentence, rendered.Text);
        Assert.DoesNotContain("A cobrança será ativada em breve", rendered.Text);
        Assert.Contains("R$ 990,00 por mês", rendered.Text);
        Assert.Contains("href=\"valor-planUrl\"", rendered.Html);
        Assert.Contains("href=\"valor-purchasesUrl\"", rendered.Html);
        Assert.Contains("Ver o plano", rendered.Html);
        Assert.Contains("Histórico de compras", rendered.Html);
    }

    [Fact]
    public void PlanChanged_ShouldRemoveLineBreaksFromTheSubject()
    {
        var fields = SampleFields(EmailTemplate.PlanChanged);
        fields["agentName"] = "Vendas\r\nBcc: alguem@x.com";

        var rendered = Renderer().Render(EmailTemplate.PlanChanged, fields);

        Assert.DoesNotContain("\r", rendered.Subject);
        Assert.DoesNotContain("\n", rendered.Subject);
    }

    [Fact]
    public void TokensPurchased_ShouldRenderTheSubjectInOneLine_AndTheNoChargeSentence()
    {
        var fields = SampleFields(EmailTemplate.TokensPurchased);
        fields["agentName"] = "Ava";
        fields["tokensLabel"] = "5.000.000 tokens";
        fields["balanceLabel"] = "6.000.000 tokens";
        fields["paymentNote"] = PixNote;

        var rendered = Renderer().Render(EmailTemplate.TokensPurchased, fields);

        Assert.Equal("Tokens adicionados ao agente Ava", rendered.Subject);
        Assert.Contains("5.000.000 tokens", rendered.Html);
        Assert.Contains("Saldo disponível agora: 6.000.000 tokens.", rendered.Text);
        Assert.Contains(PixNote, rendered.Html);
        Assert.Contains(PixNote, rendered.Text);
        Assert.DoesNotContain(NoChargeSentence, rendered.Text);
        Assert.Contains("href=\"valor-purchasesUrl\"", rendered.Html);
    }

    [Theory]
    [InlineData(EmailTemplate.PlanChanged, "featuresSummary")]
    [InlineData(EmailTemplate.TokensPurchased, "actorName")]
    public void NewTemplates_ShouldEncodeEveryDataField(EmailTemplate template, string field)
    {
        var fields = SampleFields(template);
        fields[field] = Script;

        var rendered = Renderer().Render(template, fields);

        Assert.DoesNotContain(Script, rendered.Html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", rendered.Html);
        Assert.Contains(Script, rendered.Text);
    }

    [Theory]
    [InlineData(EmailTemplate.PlanChanged)]
    [InlineData(EmailTemplate.TokensPurchased)]
    public void NewTemplates_ShouldThrow_WhenAnyRequiredFieldIsMissing(EmailTemplate template)
    {
        foreach (var field in template.RequiredFields())
        {
            var fields = SampleFields(template);
            fields.Remove(field);

            Assert.Throws<EmailTemplateException>(() => Renderer().Render(template, fields));
        }
    }

    [Fact]
    public void LinkBuilder_ShouldBuildThePlanAndPurchasesLinks()
    {
        var links = new EmailLinkBuilder(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = "https://homolog.avabot.net/"
        }).Build());

        Assert.Equal("https://homolog.avabot.net/admin/plan", links.Plan());
        Assert.Equal("https://homolog.avabot.net/admin/purchases", links.Purchases());
    }

    [Theory]
    [InlineData("990", "R$ 990,00")]
    [InlineData("9504", "R$ 9.504,00")]
    [InlineData("1234.5", "R$ 1.234,50")]
    [InlineData("0", "R$ 0,00")]
    public void FormatMoney_ShouldUsePtBr(string amount, string expected)
    {
        Assert.Equal(expected, EmailFormatting.FormatMoney(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData(5_000_000, "5.000.000")]
    [InlineData(1_000, "1.000")]
    [InlineData(999, "999")]
    [InlineData(0, "0")]
    public void FormatNumber_ShouldUseThePtBrThousandSeparator(long value, string expected)
    {
        Assert.Equal(expected, EmailFormatting.FormatNumber(value));
    }

    [Theory]
    [InlineData("20", "20")]
    [InlineData("12.5", "12,5")]
    [InlineData("20.00", "20")]
    public void FormatPercent_ShouldDropUselessDecimals(string value, string expected)
    {
        Assert.Equal(expected, EmailFormatting.FormatPercent(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void JoinList_ShouldJoinWithCommasAndE()
    {
        Assert.Equal(string.Empty, EmailFormatting.JoinList(Array.Empty<string>()));
        Assert.Equal("A", EmailFormatting.JoinList(new[] { "A" }));
        Assert.Equal("A e B", EmailFormatting.JoinList(new[] { "A", "B" }));
        Assert.Equal("A, B e C", EmailFormatting.JoinList(new[] { "A", "B", "C" }));
    }
}
