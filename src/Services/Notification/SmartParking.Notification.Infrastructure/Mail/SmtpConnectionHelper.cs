using System.Net;
using System.Net.Sockets;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace SmartParking.Notification.Infrastructure.Mail;

/// <summary>
/// Helper for establishing resilient SMTP connections with IPv4 prioritization.
/// Solves TLS handshake and timeout issues on networks/ISPs with broken or non-routed IPv6 configurations.
/// </summary>
public static class SmtpConnectionHelper
{
    public static async Task ConnectReliablyAsync(
        this SmtpClient client,
        string host,
        int port,
        SecureSocketOptions options,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            var ipv4 = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);

            if (ipv4 != null)
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    cts.CancelAfter(client.Timeout > 0 ? client.Timeout : 15000);

                    await socket.ConnectAsync(ipv4, port, cts.Token);
                    await client.ConnectAsync(socket, host, port, options, cancellationToken);
                    return;
                }
                catch
                {
                    socket.Dispose();
                }
            }
        }
        catch
        {
            // Fall back to standard ConnectAsync
        }

        await client.ConnectAsync(host, port, options, cancellationToken);
    }
}

