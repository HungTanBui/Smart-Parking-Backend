using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Identity.Infrastructure.Mail;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

/// <summary>
/// OTP codes and full addresses must never reach the logs, whatever the environment.
/// </summary>
public class EmailServiceLoggingTests
{
    private sealed class CapturingLogger : ILogger<EmailService>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("sender@gmail.com", "wrong password")]
    public async Task Send_ShouldLogMaskedAddress_AndNeverTheCode(string senderEmail, string password)
    {
        // Arrange: blank credentials hit the placeholder branch; a fake server fails fast and hits the error branch.
        var logger = new CapturingLogger();
        var settings = Options.Create(new MailSettings { SmtpServer = "127.0.0.1", Port = 1, SenderEmail = senderEmail, Password = password });
        var service = new EmailService(settings, logger);

        // Act
        await service.SendVerificationEmailAsync("driver@gmail.com", "Driver", "482913");
        await service.SendPasswordResetEmailAsync("driver@gmail.com", "Driver", "482913");

        // Assert
        logger.Messages.Should().NotBeEmpty();
        logger.Messages.Should().NotContain(m => m.Contains("482913") || m.Contains("driver@gmail.com") || m.Contains("sender@gmail.com"));
        logger.Messages.Should().Contain(m => m.Contains("d****r@gmail.com"));
    }
}
