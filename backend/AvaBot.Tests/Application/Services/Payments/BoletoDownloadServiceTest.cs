using System.Net;
using Moq;
using AvaBot.Application.Services.Payments;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 038 (contracts/api.md secao 1, research R1): PDF do boleto baixado pela API. Membros baixam; quem nao e
/// membro recebe NotFound; compra sem boleto, NoBoleto; pagamento desligado, cobranca sem PDF, arquivo recusado e
/// falha do provedor, Unavailable. Nenhum log leva a URL do PDF.
/// </summary>
public class BoletoDownloadServiceTest
{
    private const string BankSlipUrl = "https://sandbox.asaas.com/b/pdf/segredo-do-boleto";
    private static readonly byte[] PdfContent = "%PDF-1.4 boleto"u8.ToArray();

    private readonly PaymentTestContext _ctx = new();

    private BoletoDownloadService Sut => _ctx.BoletoDownload;

    private AgentPurchase SeedBoleto(string? paymentId = "pay_boleto") =>
        _ctx.SeedTokenPurchase(method: PaymentMethod.Boleto, paymentId: paymentId);

    private void RemoteBoleto(string? bankSlipUrl = BankSlipUrl, string id = "pay_boleto")
    {
        var payment = Payment(id, AsaasPaymentStatus.PENDING, billingType: AsaasBillingType.BOLETO);
        payment.BankSlipUrl = bankSlipUrl;
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(payment);
    }

    private void DownloadReturns(byte[]? bytes) =>
        _ctx.AsaasMock.Setup(a => a.DownloadBankSlipAsync(BankSlipUrl, It.IsAny<CancellationToken>())).ReturnsAsync(bytes);

    private void AssertNoUrlInLogs()
    {
        Assert.DoesNotContain(BankSlipUrl, _ctx.Logs.All);
        Assert.DoesNotContain("segredo-do-boleto", _ctx.Logs.All);
    }

    [Theory]
    [InlineData(OwnerId)]
    [InlineData(MemberId)]
    public async Task Download_ShouldReturnThePdf_ToAMember(long userId)
    {
        var purchase = SeedBoleto();
        RemoteBoleto();
        DownloadReturns(PdfContent);

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, userId);

        Assert.Equal(BoletoDownloadStatus.Ok, result.Status);
        Assert.Equal(PdfContent, result.Content);
        Assert.Equal($"boleto-{purchase.AgentPurchaseId}.pdf", result.FileName);
        Assert.Equal(result.FileName, BoletoDownloadService.FileNameFor(purchase.AgentPurchaseId));
        _ctx.AsaasMock.Verify(a => a.DownloadBankSlipAsync(BankSlipUrl, It.IsAny<CancellationToken>()), Times.Once);
        AssertNoUrlInLogs();
    }

    [Fact]
    public async Task Download_ShouldReturnNotFound_ToANonMember_WithoutCallingTheProvider()
    {
        var purchase = SeedBoleto();
        RemoteBoleto();
        DownloadReturns(PdfContent);

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, 999);

        Assert.Equal(BoletoDownloadStatus.NotFound, result.Status);
        Assert.Null(result.Content);
        _ctx.AsaasMock.Verify(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _ctx.AsaasMock.Verify(a => a.DownloadBankSlipAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Download_ShouldReturnNotFound_ForAnUnknownPurchase()
    {
        var result = await Sut.DownloadAsync(424242, OwnerId);

        Assert.Equal(BoletoDownloadStatus.NotFound, result.Status);
    }

    [Theory]
    [InlineData(PaymentMethod.Pix)]
    [InlineData(PaymentMethod.CreditCard)]
    public async Task Download_ShouldReturnNoBoleto_ForAnotherPaymentMethod(PaymentMethod method)
    {
        var purchase = _ctx.SeedTokenPurchase(method: method);

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.NoBoleto, result.Status);
        _ctx.AsaasMock.Verify(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Download_ShouldReturnNoBoleto_ForABoletoWithoutCharge(string? paymentId)
    {
        var purchase = SeedBoleto(paymentId);

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.NoBoleto, result.Status);
    }

    [Fact]
    public async Task Download_ShouldBeUnavailable_WhenPaymentIsDisabled()
    {
        var ctx = new PaymentTestContext(asaasConfigured: false);
        var purchase = ctx.SeedTokenPurchase(method: PaymentMethod.Boleto, paymentId: "pay_boleto");

        var result = await ctx.BoletoDownload.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.Unavailable, result.Status);
        ctx.AsaasMock.Verify(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Download_ShouldBeUnavailable_WhenTheChargeHasNoPdf(string? bankSlipUrl)
    {
        var purchase = SeedBoleto();
        RemoteBoleto(bankSlipUrl);

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.Unavailable, result.Status);
        _ctx.AsaasMock.Verify(a => a.DownloadBankSlipAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Download_ShouldBeUnavailable_WhenTheChargeIsNotFound()
    {
        var purchase = SeedBoleto();
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_boleto", It.IsAny<CancellationToken>())).ReturnsAsync((AsaasPaymentInfo?)null);

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task Download_ShouldBeUnavailable_WhenTheFileIsRefused()
    {
        var purchase = SeedBoleto();
        RemoteBoleto();
        DownloadReturns(null);

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.Unavailable, result.Status);
        Assert.Null(result.Content);
        Assert.Contains(_ctx.Logs.Entries, e => e.Text.Contains(purchase.AgentPurchaseId.ToString()) && e.Text.Contains("pay_boleto"));
        AssertNoUrlInLogs();
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData((HttpStatusCode)429)]
    public async Task Download_ShouldBeUnavailable_WhenTheDownloadFails(HttpStatusCode status)
    {
        var purchase = SeedBoleto();
        RemoteBoleto();
        _ctx.AsaasMock.Setup(a => a.DownloadBankSlipAsync(BankSlipUrl, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException($"falha em {BankSlipUrl}", status));

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.Unavailable, result.Status);
        AssertNoUrlInLogs();
    }

    [Fact]
    public async Task Download_ShouldBeUnavailable_WhenReadingTheChargeFails()
    {
        var purchase = SeedBoleto();
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_boleto", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas indisponível no momento."));

        var result = await Sut.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task Download_WithTheRealAdapter_ShouldNeverLogTheUrl()
    {
        var purchase = SeedBoleto();
        var http = _ctx.UseRealAsaas((request, _) => request.RequestUri!.AbsolutePath.StartsWith("/v3/payments/")
            ? FakeHttpHandler.Ok($$"""{"id":"pay_boleto","status":"PENDING","billingType":"BOLETO","value":24.75,"bankSlipUrl":"{{BankSlipUrl}}"}""")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(PdfContent) });

        var ok = await _ctx.BoletoDownload.DownloadAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal(BoletoDownloadStatus.Ok, ok.Status);
        Assert.Equal(PdfContent, ok.Content);
        Assert.Equal(2, http.Requests.Count);
        Assert.False(http.Requests[1].Request.Headers.Contains("access_token"));
        AssertNoUrlInLogs();
    }

    [Fact]
    public void Messages_ShouldMatchTheContract()
    {
        Assert.Equal("Esta compra não tem boleto.", BoletoDownloadService.NoBoletoMessage);
        Assert.Equal("Boleto indisponível no momento. Tente de novo em instantes.", BoletoDownloadService.UnavailableMessage);
        Assert.Equal("boleto_unavailable", BoletoDownloadService.UnavailableErrorCode);
        Assert.Equal("boleto-7.pdf", BoletoDownloadService.FileNameFor(7));
    }
}
