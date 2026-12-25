using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace TzOrbity;

/// <summary>
/// Rede só para a internet pública. Quem escolhe o endereço é uma página aberta no navegador (og:image,
/// redirecionamento, DNS): sem isto ela faria o app chamar este PC ou a rede de casa.
/// </summary>
internal static class PublicWeb
{
    internal static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
            return !(b[0] is 0 or 10 or 127 or >= 224                  // 224+: multicast, reservado e broadcast
                || b[0] == 100 && b[1] is >= 64 and <= 127
                || b[0] == 169 && b[1] == 254
                || b[0] == 172 && b[1] is >= 16 and <= 31
                || b[0] == 192 && (b[1] == 168 || b[1] == 0 && b[2] == 0)
                || b[0] == 198 && b[1] is 18 or 19);
        if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal || ip.IsIPv6Multicast) return false;
        if (b.AsSpan(0, 12).IndexOfAnyExcept((byte)0) < 0) return false;   // ::, ::1 e o antigo ::a.b.c.d
        // 6to4 e NAT64 carregam um IPv4 dentro: vale o destino de verdade.
        if (b[0] == 0x20 && b[1] == 0x02) return IsPublic(new IPAddress(b.AsSpan(2, 4)));
        if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b)
            return b.AsSpan(4, 8).IndexOfAnyExcept((byte)0) < 0 && IsPublic(new IPAddress(b.AsSpan(12, 4)));
        return true;
    }

    internal static SocketsHttpHandler Handler() => new()
    {
        UseCookies = false,
        MaxAutomaticRedirections = 5,
        ConnectCallback = Connect
    };

    /// <summary>"exemplo.com:443" e "[::1]:443" sem a porta e sem os colchetes.</summary>
    internal static string TunnelHost(string? authority)
    {
        string a = authority ?? "";
        int port = a.LastIndexOf(':');
        if (port > a.LastIndexOf(']')) a = a[..port];
        return a.Trim('[', ']');
    }

    static async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken token)
    {
        string host = context.DnsEndPoint.Host;
        var request = context.InitialRequestMessage;
        // https por proxy começa com um CONNECT endereçado ao próprio proxy; o destino de verdade só aparece no Host.
        bool tunnel = request.Method == HttpMethod.Connect;
        string target = tunnel ? TunnelHost(request.Headers.Host) : request.RequestUri!.IdnHost.Trim('[', ']');
        // Host diferente do pedido = a conexão é com o proxy que o usuário configurou, e ele pode ser local.
        bool proxy = tunnel || !host.Trim('[', ']').Equals(target, StringComparison.OrdinalIgnoreCase);
        // Pelo proxy, ao menos o endereço local escrito direto continua recusado.
        if (proxy && (target.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IPAddress.TryParse(target, out var literal) && !IsPublic(literal)))
            throw new HttpRequestException("endereço fora da internet pública recusado");
        // Resolve aqui e conecta nos mesmos endereços conferidos: o DNS não tem como trocar no meio.
        var addresses = await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);
        if (!proxy) addresses = addresses.Where(IsPublic).ToArray();
        if (addresses.Length == 0) throw new HttpRequestException("endereço fora da internet pública recusado");
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, token).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch { socket.Dispose(); throw; }
    }
}
