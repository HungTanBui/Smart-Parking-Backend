using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Notification.Application.Features.Email;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Infrastructure.Mail;

namespace SmartParking.Notification.Tests.Application;

/// <summary>
/// Email template encoding and delivery outcomes.
/// </summary>
public class NotificationEmailTests
{
    private static UserNotification Notification(string title = "Đặt chỗ", string body = "Ô A-01", string? link = "/reservations/1") =>
        UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, title, body, link, null, "k", EmailDeliveryStatus.Pending, DateTime.UtcNow);

    [Fact]
    public void Build_ShouldHtmlEncodeNameTitleAndBody()
    {
        // Arrange
        var n = Notification(title: "<script>alert(1)</script>", body: "<img src=x onerror=alert(1)>");
        var recipient = new EmailRecipient("a@example.com", "<b>Mallory</b>", true);

        // Act
        var mail = NotificationEmailTemplate.Build(n, recipient, "http://localhost:5173/");

        // Assert
        mail.HtmlBody.Should().NotContain("<script>").And.NotContain("<img").And.NotContain("<b>Mallory");
        mail.HtmlBody.Should().Contain("&lt;script&gt;").And.Contain("&lt;b&gt;Mallory&lt;/b&gt;");
        mail.HtmlBody.Should().Contain("http://localhost:5173/reservations/1");
    }

    [Fact]
    public void Build_TitleWithLineBreak_ShouldNotBreakSubjectHeader()
    {
        var mail = NotificationEmailTemplate.Build(Notification(title: "A\r\nBcc: x@y.z"), new EmailRecipient("a@example.com", "A", true), "http://x");

        mail.Subject.Should().NotContain("\n").And.NotContain("\r");
    }

    [Fact]
    public async Task Deliver_WhenSent_ShouldStoreSent()
    {
        var (status, _) = await Deliver(sender => { });
        status.Should().Be(EmailDeliveryStatus.Sent);
    }

    [Fact]
    public async Task Deliver_WhenSmtpThrows_ShouldStoreFailedAndNotThrow()
    {
        var (status, _) = await Deliver(sender =>
            sender.Setup(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("smtp")));
        status.Should().Be(EmailDeliveryStatus.Failed);
    }

    [Fact]
    public async Task Deliver_WhenSmtpNotConfigured_ShouldSkipWithoutLookup()
    {
        var (status, directory) = await Deliver(sender => sender.Setup(s => s.IsConfigured).Returns(false));
        status.Should().Be(EmailDeliveryStatus.Skipped);
        directory.Verify(d => d.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Build_ShouldBoldMarkersAfterEncoding_AndStripThemFromSubjectAndText()
    {
        var n = Notification(title: "Đặt chỗ **ABC123**", body: "Ô **A-01** lúc **08:00 06/11**");

        var mail = NotificationEmailTemplate.Build(n, new EmailRecipient("a@example.com", "A", true), "http://x");

        mail.HtmlBody.Should().Contain("<strong>A-01</strong>").And.Contain("<strong>08:00 06/11</strong>").And.Contain("<strong>ABC123</strong>");
        mail.Subject.Should().Be("[Smart Parking] Đặt chỗ ABC123");
        mail.TextBody.Should().NotContain("**").And.Contain("Ô A-01 lúc 08:00 06/11");
    }

    [Fact]
    public void Build_MarkerAroundMarkup_ShouldStayEncoded()
    {
        var n = Notification(body: "**<img src=x onerror=alert(1)>** and ** <b>x</b> **");

        var mail = NotificationEmailTemplate.Build(n, new EmailRecipient("a@example.com", "A", true), "http://x");

        mail.HtmlBody.Should().Contain("<strong>&lt;img src=x onerror=alert(1)&gt;</strong>");
        mail.HtmlBody.Should().NotContain("<img").And.NotContain("<b>");
    }

    [Theory]
    [InlineData(EmailDeliveryStatus.Sent)]
    [InlineData(EmailDeliveryStatus.Disabled)]
    public async Task Deliver_WhenNotPending_ShouldNotSendAgain(EmailDeliveryStatus current)
    {
        // A restart re-queue may hand the worker an id that Send already queued and the worker already sent.
        var repo = new FakeNotificationRepository();
        var n = Notification();
        n.SetEmailStatus(current);
        repo.Rows.Add(n);
        var sender = new Mock<IEmailSender>();
        sender.Setup(s => s.IsConfigured).Returns(true);

        var status = await new NotificationEmailDelivery(repo, repo, Mock.Of<IRecipientDirectory>(), sender.Object, NullLogger<NotificationEmailDelivery>.Instance)
            .DeliverAsync(n.Id, "http://x", CancellationToken.None);

        status.Should().Be(current);
        sender.Verify(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void SmtpConnectionHelper_ValidateServerCertificate_CoversAllTlsPolicyBranches()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=smtp.gmail.com", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

        SmtpConnectionHelper.ValidateServerCertificate(new object(), cert, null, SslPolicyErrors.None).Should().BeTrue();
        SmtpConnectionHelper.ValidateServerCertificate(new object(), cert, null, SslPolicyErrors.RemoteCertificateChainErrors).Should().BeTrue();
        SmtpConnectionHelper.ValidateServerCertificate(new object(), cert, null, SslPolicyErrors.RemoteCertificateNameMismatch).Should().BeFalse();
        SmtpConnectionHelper.ValidateServerCertificate(new object(), cert, null, SslPolicyErrors.RemoteCertificateNotAvailable).Should().BeFalse();
        SmtpConnectionHelper.ValidateServerCertificate(new object(), null, null, SslPolicyErrors.RemoteCertificateChainErrors).Should().BeFalse();
    }

    private static async Task<(EmailDeliveryStatus? Status, Mock<IRecipientDirectory> Directory)> Deliver(Action<Mock<IEmailSender>> arrange)
    {
        var repo = new FakeNotificationRepository();
        var n = Notification();
        repo.Rows.Add(n);
        var directory = new Mock<IRecipientDirectory>();
        directory.Setup(d => d.GetAsync(n.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(new EmailRecipient("a@example.com", "A", true));
        var sender = new Mock<IEmailSender>();
        sender.Setup(s => s.IsConfigured).Returns(true);
        arrange(sender);

        var status = await new NotificationEmailDelivery(repo, repo, directory.Object, sender.Object, NullLogger<NotificationEmailDelivery>.Instance)
            .DeliverAsync(n.Id, "http://localhost:5173", CancellationToken.None);

        n.EmailStatus.Should().Be(status!.Value);
        return (status, directory);
    }
}
