using Moq;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>Feature 032 (research R11): CPF/CNPJ do pagador e cliente do Asaas reaproveitado.</summary>
public class PaymentCustomerServiceTest
{
    private readonly PaymentTestContext _ctx = new();
    private PaymentCustomerService Sut => _ctx.Customers;

    [Fact]
    public async Task GetProfile_ShouldReturnTheMaskedDocument()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;

        var profile = await Sut.GetProfileAsync(PaymentTestContext.OwnerId);

        Assert.Equal("***.982.247-**", profile.CpfCnpj);
        Assert.True(profile.HasCpfCnpj);
    }

    [Fact]
    public async Task GetProfile_ShouldReportNoDocument()
    {
        var profile = await Sut.GetProfileAsync(PaymentTestContext.OwnerId);

        Assert.Null(profile.CpfCnpj);
        Assert.False(profile.HasCpfCnpj);
    }

    [Fact]
    public async Task GetProfile_ShouldThrowUnauthorized_ForAnUnknownUser()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Sut.GetProfileAsync(999));
    }

    [Fact]
    public async Task UpdateProfile_ShouldStoreDigits_ForgetTheCustomer_AndLogMasked()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCnpj;
        _ctx.Owner.GatewayCustomerId = "cus_old";

        var profile = await Sut.UpdateProfileAsync(PaymentTestContext.OwnerId, "529.982.247-25");

        Assert.Equal("***.982.247-**", profile.CpfCnpj);
        Assert.Equal(PaymentTestContext.ValidCpf, _ctx.Owner.CpfCnpj);
        Assert.Null(_ctx.Owner.GatewayCustomerId);
        _ctx.Users.Verify(u => u.UpdateBillingAsync(PaymentTestContext.OwnerId, PaymentTestContext.ValidCpf, null), Times.Once);
        Assert.DoesNotContain(PaymentTestContext.ValidCpf, _ctx.Logs.All);
        Assert.Contains("***.982.247-**", _ctx.Logs.All);
    }

    [Fact]
    public async Task UpdateProfile_ShouldKeepTheCustomer_WhenTheDocumentIsTheSame()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";

        await Sut.UpdateProfileAsync(PaymentTestContext.OwnerId, "529.982.247-25");

        Assert.Equal("cus_1", _ctx.Owner.GatewayCustomerId);
        _ctx.Users.Verify(u => u.UpdateBillingAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Theory]
    [InlineData("52998224724")]
    [InlineData("")]
    [InlineData(null)]
    public async Task UpdateProfile_ShouldRefuseAnInvalidDocument_WithAFixedMessage(string? value)
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.UpdateProfileAsync(PaymentTestContext.OwnerId, value));

        Assert.Equal(CpfCnpj.InvalidMessage, ex.Message);
        _ctx.Users.Verify(u => u.UpdateBillingAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldReuseTheStoredCustomer_WithoutCallingTheAsaas()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";

        var id = await Sut.EnsureCustomerAsync(_ctx.Owner, null);

        Assert.Equal("cus_1", id);
        _ctx.AsaasMock.Verify(a => a.FindCustomerByCpfCnpjAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _ctx.AsaasMock.Verify(a => a.CreateCustomerAsync(It.IsAny<AsaasCustomerRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldReuseAnExistingAsaasCustomer_FoundByDocument()
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(PaymentTestContext.ValidCpf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_found" });

        var id = await Sut.EnsureCustomerAsync(_ctx.Owner, "529.982.247-25");

        Assert.Equal("cus_found", id);
        Assert.Equal(PaymentTestContext.ValidCpf, _ctx.Owner.CpfCnpj);
        Assert.Equal("cus_found", _ctx.Owner.GatewayCustomerId);
        _ctx.Users.Verify(u => u.UpdateBillingAsync(PaymentTestContext.OwnerId, PaymentTestContext.ValidCpf, "cus_found"), Times.Once);
        _ctx.AsaasMock.Verify(a => a.CreateCustomerAsync(It.IsAny<AsaasCustomerRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldCreateTheCustomer_WithNotificationsDisabled()
    {
        AsaasCustomerRequest? sent = null;
        _ctx.AsaasMock.Setup(a => a.CreateCustomerAsync(It.IsAny<AsaasCustomerRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasCustomerRequest, CancellationToken>((r, _) => sent = r)
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_new" });

        var id = await Sut.EnsureCustomerAsync(_ctx.Owner, PaymentTestContext.ValidCpf);

        Assert.Equal("cus_new", id);
        Assert.NotNull(sent);
        Assert.Equal("Rodrigo", sent!.Name);
        Assert.Equal(PaymentTestContext.ValidCpf, sent.CpfCnpj);
        Assert.Equal("dono@exemplo.com", sent.Email);
        Assert.Equal("user:7", sent.ExternalReference);
        Assert.True(sent.NotificationDisabled);
        Assert.DoesNotContain(PaymentTestContext.ValidCpf, _ctx.Logs.All);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldLookUpAgain_WhenTheDocumentChanged()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCnpj;
        _ctx.Owner.GatewayCustomerId = "cus_cnpj";
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(PaymentTestContext.ValidCpf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_cpf" });

        var id = await Sut.EnsureCustomerAsync(_ctx.Owner, PaymentTestContext.ValidCpf);

        Assert.Equal("cus_cpf", id);
        Assert.Equal(PaymentTestContext.ValidCpf, _ctx.Owner.CpfCnpj);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldRefuse_WithoutAValidDocument()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.EnsureCustomerAsync(_ctx.Owner, null));

        Assert.Equal(CpfCnpj.InvalidMessage, ex.Message);
        _ctx.AsaasMock.Verify(a => a.FindCustomerByCpfCnpjAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldPropagateTheAsaasFailure()
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", System.Net.HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<AsaasException>(() => Sut.EnsureCustomerAsync(_ctx.Owner, PaymentTestContext.ValidCpf));
        _ctx.Users.Verify(u => u.UpdateBillingAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task ForgetCustomer_ShouldClearTheCustomer_AndKeepTheDocument()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";

        await Sut.ForgetCustomerAsync(_ctx.Owner);

        Assert.Null(_ctx.Owner.GatewayCustomerId);
        _ctx.Users.Verify(u => u.UpdateBillingAsync(PaymentTestContext.OwnerId, PaymentTestContext.ValidCpf, null), Times.Once);
    }

    [Fact]
    public async Task ForgetCustomer_ShouldDoNothing_WithoutACustomer()
    {
        await Sut.ForgetCustomerAsync(_ctx.Owner);

        _ctx.Users.Verify(u => u.UpdateBillingAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    // ---------- Cartao salvo (feature 034, FR-012, T027) ----------

    private void HasSavedCard() =>
        _ctx.SavedCardRepo.Setup(r => r.DeleteByUserAsync(PaymentTestContext.OwnerId)).ReturnsAsync(true);

    [Fact]
    public async Task UpdateProfile_ShouldDeleteTheSavedCard_WhenTheDocumentChanges()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCnpj;
        _ctx.Owner.GatewayCustomerId = "cus_old";
        HasSavedCard();

        await Sut.UpdateProfileAsync(PaymentTestContext.OwnerId, PaymentTestContext.ValidCpf);

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(PaymentTestContext.OwnerId), Times.Once);
        Assert.Contains("Cartao salvo do usuario 7 removido: o pagador mudou.", _ctx.Logs.All);
    }

    [Fact]
    public async Task UpdateProfile_ShouldDeleteTheSavedCard_WhenTheFirstDocumentIsInformed()
    {
        await Sut.UpdateProfileAsync(PaymentTestContext.OwnerId, PaymentTestContext.ValidCpf);

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(PaymentTestContext.OwnerId), Times.Once);
    }

    [Fact]
    public async Task UpdateProfile_ShouldKeepTheSavedCard_WhenTheDocumentIsTheSame()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";

        await Sut.UpdateProfileAsync(PaymentTestContext.OwnerId, "529.982.247-25");

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProfile_ShouldKeepTheSavedCard_WhenTheDocumentIsInvalid()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;

        await Assert.ThrowsAsync<ArgumentException>(() => Sut.UpdateProfileAsync(PaymentTestContext.OwnerId, "52998224724"));

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldDeleteTheSavedCard_WhenAnotherDocumentIsUsed()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCnpj;
        _ctx.Owner.GatewayCustomerId = "cus_cnpj";
        HasSavedCard();
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(PaymentTestContext.ValidCpf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_cpf" });

        await Sut.EnsureCustomerAsync(_ctx.Owner, PaymentTestContext.ValidCpf);

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(PaymentTestContext.OwnerId), Times.Once);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldKeepTheSavedCard_WhenNoPreviousCustomerIsKnown_ForTheSameDocument()
    {
        // Mesmo CPF e nenhum cliente guardado (ForgetCustomerAsync ja apagou o cartao): a busca associa outro cliente.
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;
        _ctx.Owner.GatewayCustomerId = " ";
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(PaymentTestContext.ValidCpf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_new" });

        await Sut.EnsureCustomerAsync(_ctx.Owner, null);

        // Sem cliente anterior conhecido, nada a comparar: o cartao fica (a divergencia e pega na hora de cobrar).
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
        Assert.Equal("cus_new", _ctx.Owner.GatewayCustomerId);
    }

    [Fact]
    public async Task EnsureCustomer_ShouldKeepTheSavedCard_WhenTheStoredCustomerIsReused()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";

        await Sut.EnsureCustomerAsync(_ctx.Owner, PaymentTestContext.ValidCpf);

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ForgetCustomer_ShouldDeleteTheSavedCard()
    {
        _ctx.Owner.CpfCnpj = PaymentTestContext.ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_gone";
        HasSavedCard();

        await Sut.ForgetCustomerAsync(_ctx.Owner);

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(PaymentTestContext.OwnerId), Times.Once);
    }

    [Fact]
    public async Task ForgetCustomer_ShouldKeepTheSavedCard_WithoutACustomer()
    {
        await Sut.ForgetCustomerAsync(_ctx.Owner);

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }
}
