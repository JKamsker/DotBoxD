using System.Net;

namespace DotBoxD.Transports.Tcp;

/// <summary>Argument validation for the <see cref="TcpServerTransport"/> bind address and port.</summary>
internal static class TcpListenEndpoint
{
    public static IPAddress ParseAddress(string address)
    {
        if (address == null)
        {
            throw new ArgumentNullException(nameof(address));
        }

        return IPAddress.TryParse(address, out var parsed)
            ? parsed
            : throw new ArgumentException("Address must be a valid IP address.", nameof(address));
    }

    public static int EnsurePort(int port) => (uint)port <= 65535 ? port : throw new ArgumentOutOfRangeException(nameof(port));
}
