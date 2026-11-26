using System.Net;
using System.Net.Sockets;
using MailKit.Net.Smtp;
using MailKit.Security;
using Moq;
using SmartParking.Notification.Application.Common;
using SmartParking.Notification.Infrastructure.Mail;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Notification.Tests.Application;

public class NotificationTransportEdgeCaseTests
{
    /// <summary>Checks application errors expose the expected stable HTTP classification and codes.</summary>
    [Fact]
    public void Errors_DefaultAndCustom_ExposeContractMetadata()
    {
        IAppError missing = new NotFoundException();
        missing.Kind.Should().Be(ErrorKind.NotFound);
        missing.ErrorCode.Should().Be(NotificationErrorCodes.NotificationNotFound);
        missing.ErrorField.Should().BeNull();
        new NotFoundException("custom", "CUSTOM").Message.Should().Be("custom");
        ((IAppError)new NotFoundException("custom", "CUSTOM")).ErrorCode.Should().Be("CUSTOM");
        IAppError unauthorized = new UnauthorizedException();
        unauthorized.Kind.Should().Be(ErrorKind.Unauthorized);
        unauthorized.ErrorCode.Should().Be(CommonErrorCodes.Unauthorized);
        unauthorized.ErrorField.Should().BeNull();
        new UnauthorizedException("custom").Message.Should().Be("custom");
    }

    /// <summary>Checks IPv4 connections are passed to MailKit with TLS configuration and the caller token.</summary>
    /// <returns>The connection assertion task.</returns>
    [Fact]
    public async Task ConnectReliably_Ipv4Available_UsesConnectedSocket()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var client = new Mock<SmtpClient>();
        client.Setup(c => c.ConnectAsync(It.IsAny<Socket>(), "127.0.0.1", port, SecureSocketOptions.None, cts.Token)).Returns(Task.CompletedTask);
        await client.Object.ConnectReliablyAsync("127.0.0.1", port, SecureSocketOptions.None, cts.Token);
        using var accepted = await listener.AcceptSocketAsync(cts.Token);
        client.Verify(c => c.ConnectAsync(It.Is<Socket>(s => s.Connected), "127.0.0.1", port, SecureSocketOptions.None, cts.Token), Times.Once);
        client.Object.CheckCertificateRevocation.Should().BeFalse();
        client.Object.ServerCertificateValidationCallback.Should().NotBeNull();
        client.Object.Dispose();
    }

    /// <summary>Checks a failed socket path falls back to the host overload and propagates its error.</summary>
    /// <returns>The connection assertion task.</returns>
    [Fact]
    public async Task ConnectReliably_SocketHandshakeFails_FallsBackAndPropagatesError()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var client = new Mock<SmtpClient>();
        client.Setup(c => c.ConnectAsync(It.IsAny<Socket>(), "127.0.0.1", port, SecureSocketOptions.None, It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("handshake"));
        client.Setup(c => c.ConnectAsync("127.0.0.1", port, SecureSocketOptions.None, It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("fallback"));
        var act = () => client.Object.ConnectReliablyAsync("127.0.0.1", port, SecureSocketOptions.None);
        (await act.Should().ThrowAsync<IOException>()).Which.Message.Should().Be("fallback");
        client.Verify(c => c.ConnectAsync("127.0.0.1", port, SecureSocketOptions.None, It.IsAny<CancellationToken>()), Times.Once);
        client.Object.Dispose();
    }

    /// <summary>Checks IPv6 and malformed DNS inputs take the standard connection path.</summary>
    /// <param name="host">The host without a usable IPv4 address.</param>
    /// <returns>The connection assertion task.</returns>
    [Theory]
    [InlineData("::1")]
    [InlineData("\0")]
    public async Task ConnectReliably_NoIpv4_UsesHostFallback(string host)
    {
        var client = new Mock<SmtpClient>();
        client.Setup(c => c.ConnectAsync(host, 25, SecureSocketOptions.None, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        await client.Object.ConnectReliablyAsync(host, 25, SecureSocketOptions.None);
        client.Verify(c => c.ConnectAsync(host, 25, SecureSocketOptions.None, It.IsAny<CancellationToken>()), Times.Once);
        client.Object.Dispose();
    }
}
