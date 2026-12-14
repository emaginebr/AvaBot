using System.Net;
using Microsoft.AspNetCore.Http;
using Xunit;
using AvaBot.API.Http;

namespace AvaBot.Tests.API.WebSocket;

/// <summary>Feature 040 (research R5): origem real do visitante para os limites e o registro da sessao.</summary>
public class ClientOriginReaderTest
{
    private static DefaultHttpContext Context(string? cfIp, string remote = "10.0.0.8")
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        if (cfIp != null)
            context.Request.Headers[ClientOriginReader.CloudflareIpHeader] = cfIp;
        return context;
    }

    [Fact]
    public void From_ShouldPrefer_TheCloudflareHeader()
    {
        var origin = ClientOriginReader.From(Context("200.1.2.3"));

        Assert.Equal("200.1.2.3", origin.Ip);
        Assert.Equal("200.1.2.3", origin.LimitKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("nao-e-ip")]
    public void From_ShouldFallBack_ToTheConnectionIp(string? header) =>
        Assert.Equal("10.0.0.8", ClientOriginReader.From(Context(header)).Ip);

    [Fact]
    public void From_ShouldGroupIPv6_ByThe64Prefix()
    {
        var a = ClientOriginReader.From(Context("2001:db8:1:2:aaaa::1"));
        var b = ClientOriginReader.From(Context("2001:db8:1:2:bbbb::9"));

        Assert.Equal(a.LimitKey, b.LimitKey);
        Assert.EndsWith("/64", a.LimitKey);
    }

    [Fact]
    public void From_ShouldCutTheUserAgent_AndReadTheSite()
    {
        var context = Context("200.1.2.3");
        context.Request.Headers.UserAgent = new string('x', 500);
        context.Request.Headers.Referer = "https://cliente.com.br/contato?x=1";

        var origin = ClientOriginReader.From(context);

        Assert.Equal(300, origin.UserAgent!.Length);
        Assert.Equal("https://cliente.com.br", origin.Site);
    }
}
