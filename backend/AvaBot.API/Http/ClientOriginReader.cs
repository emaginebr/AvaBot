using System.Net;
using System.Net.Sockets;
using AvaBot.DTO;

namespace AvaBot.API.Http;

/// <summary>
/// Feature 040 (research R5): origem real do visitante. Atras do Cloudflare Tunnel, o IP vem do CF-Connecting-IP, que
/// a Cloudflare sempre sobrescreve (a API so e alcancavel pelo tunel); sem ele (desenvolvimento, Docker), o IP da
/// conexao. A chave dos limites reduz IPv6 ao prefixo /64.
/// </summary>
public static class ClientOriginReader
{
    public const string CloudflareIpHeader = "CF-Connecting-IP";

    public static ClientOrigin From(HttpContext context)
    {
        var ip = ParseIp(context.Request.Headers[CloudflareIpHeader].ToString()) ?? context.Connection.RemoteIpAddress;
        if (ip is { IsIPv4MappedToIPv6: true })
            ip = ip.MapToIPv4();

        var site = context.Request.Headers.Origin.ToString();
        if (string.IsNullOrWhiteSpace(site) && Uri.TryCreate(context.Request.Headers.Referer.ToString(), UriKind.Absolute, out var referer))
            site = referer.GetLeftPart(UriPartial.Authority);

        return new ClientOrigin(
            ip?.ToString(),
            LimitKey(ip),
            Cut(context.Request.Headers.UserAgent.ToString(), 300),
            Cut(site, 200));
    }

    private static IPAddress? ParseIp(string? value) =>
        IPAddress.TryParse(value?.Trim(), out var ip) ? ip : null;

    public static string? LimitKey(IPAddress? ip)
    {
        if (ip == null)
            return null;
        if (ip.AddressFamily != AddressFamily.InterNetworkV6)
            return ip.ToString();
        var bytes = ip.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    private static string? Cut(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= max ? value : value[..max];
}
