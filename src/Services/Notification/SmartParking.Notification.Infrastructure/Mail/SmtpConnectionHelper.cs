using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace SmartParking.Notification.Infrastructure.Mail;

/// <summary>
/// Helper for establishing resilient SMTP connections with IPv4 prioritization and corporate TLS compatibility.
/// Solves TLS handshake and timeout issues on networks/ISPs with broken IPv6 or TLS-inspecting firewalls.
/// </summary>
public static class SmtpConnectionHelper
{
    /// <summary>
    /// Configures TLS certificate validation on the MailKit SMTP client so corporate/campus TLS proxies do not block delivery,
    /// while still rejecting missing certificates or hostname mismatches.
    /// </summary>
    /// <param name="client">The MailKit SMTP client to configure.</param>
    public static void ConfigureTls(this SmtpClient client)
    {
        client.CheckCertificateRevocation = false;
        client.ServerCertificateValidationCallback = ValidateServerCertificate;
    }

    /// <summary>
    /// Validates the remote SMTP server X.509 certificate during TLS handshake.
    /// </summary>
    /// <param name="sender">The TLS handshake sender.</param>
    /// <param name="certificate">The remote server certificate.</param>
    /// <param name="chain">The constructed certificate chain.</param>
    /// <param name="sslPolicyErrors">Policy errors observed by the TLS stack.</param>
    /// <returns><c>true</c> if the certificate is trusted or only flagged for untrusted root chain inspection; otherwise <c>false</c>.</returns>
    public static bool ValidateServerCertificate(
        object sender,
        X509Certificate? certificate,
        X509Chain? chain,
        SslPolicyErrors sslPolicyErrors)
    {
        if (sslPolicyErrors == SslPolicyErrors.None)
        {
            return true;
        }

        if (certificate == null)
        {
            return false;
        }

        if ((sslPolicyErrors & (SslPolicyErrors.RemoteCertificateNotAvailable | SslPolicyErrors.RemoteCertificateNameMismatch)) != 0)
        {
            return false;
        }

        return sslPolicyErrors == SslPolicyErrors.RemoteCertificateChainErrors;
    }

    /// <summary>
    /// Connects the SMTP client to the specified host/port prioritizing IPv4 addresses and configuring TLS validation.
    /// </summary>
    /// <param name="client">The MailKit SMTP client.</param>
    /// <param name="host">SMTP host name.</param>
    /// <param name="port">SMTP port number.</param>
    /// <param name="options">Secure socket options.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task ConnectReliablyAsync(
        this SmtpClient client,
        string host,
        int port,
        SecureSocketOptions options,
        CancellationToken cancellationToken = default)
    {
        client.ConfigureTls();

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

