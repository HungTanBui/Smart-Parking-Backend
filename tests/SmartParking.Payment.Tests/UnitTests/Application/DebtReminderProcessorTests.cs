using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Common.Settings;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class DebtReminderProcessorTests
{
    private sealed class FakeTimeProvider(DateTime utcNow) : TimeProvider
    {
        public DateTime UtcNowValue { get; set; } = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(UtcNowValue, TimeSpan.Zero);
    }

    [Fact]
    public async Task ProcessAsync_WhenDisabled_ShouldReturnZeroWithoutCallingGateways()
    {
        var sessionGateway = new Mock<ISessionGateway>();
        var paymentRepo = new Mock<IPaymentRepository>();
        var sender = new Mock<INotificationSender>();
        var processor = new DebtReminderProcessor(
            sessionGateway.Object,
            paymentRepo.Object,
            sender.Object,
            NullLogger<DebtReminderProcessor>.Instance,
            new DebtReminderOptions { Enabled = false });

        var count = await processor.ProcessAsync();

        count.Should().Be(0);
        sessionGateway.VerifyNoOtherCalls();
        paymentRepo.VerifyNoOtherCalls();
        sender.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProcessAsync_WhenNoCandidates_ShouldReturnZero()
    {
        var sessionGateway = new Mock<ISessionGateway>();
        var paymentRepo = new Mock<IPaymentRepository>();
        var sender = new Mock<INotificationSender>();

        sessionGateway.Setup(g => g.GetCompletedSessionsWithFeeAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<CompletedSessionDebtInfo>());
        paymentRepo.Setup(r => r.GetExpiredDebtTransactionsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());

        var processor = new DebtReminderProcessor(
            sessionGateway.Object,
            paymentRepo.Object,
            sender.Object,
            NullLogger<DebtReminderProcessor>.Instance);

        var count = await processor.ProcessAsync();

        count.Should().Be(0);
        paymentRepo.Verify(r => r.GetPaidOrderReferenceIdsAsync(
            It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_ShouldSkipPaidSessionsAndDispatchCorrectStages()
    {
        var now = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
        var timeProvider = new FakeTimeProvider(now);
        var sessionGateway = new Mock<ISessionGateway>();
        var paymentRepo = new Mock<IPaymentRepository>();
        var sender = new Mock<INotificationSender>();

        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();
        var user3 = Guid.NewGuid();
        var userPaid = Guid.NewGuid();

        var s1 = Guid.NewGuid(); // 45m -> r1
        var s2 = Guid.NewGuid(); // 25h -> r2
        var s3 = Guid.NewGuid(); // 73h -> r3
        var sPaid = Guid.NewGuid(); // paid -> skip

        sessionGateway.Setup(g => g.GetCompletedSessionsWithFeeAsync(
                now.AddDays(-7), now.AddMinutes(-30), 200, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new CompletedSessionDebtInfo(s1, "SES-R1", Guid.NewGuid(), user1, now.AddMinutes(-45), 25000),
                new CompletedSessionDebtInfo(s2, "SES-R2", Guid.NewGuid(), user2, now.AddHours(-25), 50000),
                new CompletedSessionDebtInfo(s3, "SES-R3", Guid.NewGuid(), user3, now.AddHours(-73), 90000),
                new CompletedSessionDebtInfo(sPaid, "SES-PAID", Guid.NewGuid(), userPaid, now.AddHours(-10), 30000),
                // Malformed entries that must be ignored
                new CompletedSessionDebtInfo(Guid.Empty, "BAD-1", Guid.NewGuid(), user1, now.AddHours(-2), 10000),
                new CompletedSessionDebtInfo(Guid.NewGuid(), "BAD-2", Guid.NewGuid(), Guid.Empty, now.AddHours(-2), 10000),
                new CompletedSessionDebtInfo(Guid.NewGuid(), "BAD-3", Guid.NewGuid(), user1, now.AddHours(-2), 0)
            });

        paymentRepo.Setup(r => r.GetExpiredDebtTransactionsAsync(now.AddDays(-7), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());

        paymentRepo.Setup(r => r.GetPaidOrderReferenceIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sPaid.ToString() });

        var sent = new List<PaymentNotificationMessage>();
        sender.Setup(s => s.SendAsync(It.IsAny<PaymentNotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentNotificationMessage, CancellationToken>((m, _) => sent.Add(m))
            .Returns(Task.CompletedTask);

        var processor = new DebtReminderProcessor(
            sessionGateway.Object,
            paymentRepo.Object,
            sender.Object,
            NullLogger<DebtReminderProcessor>.Instance,
            new DebtReminderOptions(),
            timeProvider);

        var count = await processor.ProcessAsync();

        count.Should().Be(3);
        sent.Should().HaveCount(3);
        sent.Should().ContainSingle(m => m.ReferenceId == s1.ToString() && m.DedupKey == $"debt:{s1}:r1" && m.Priority == "Normal");
        sent.Should().ContainSingle(m => m.ReferenceId == s2.ToString() && m.DedupKey == $"debt:{s2}:r2" && m.Priority == "Normal");
        sent.Should().ContainSingle(m => m.ReferenceId == s3.ToString() && m.DedupKey == $"debt:{s3}:r3" && m.Priority == "High");
        sent.Should().NotContain(m => m.ReferenceId == sPaid.ToString());
    }

    [Fact]
    public async Task ProcessAsync_WithExpiredDebtTransactions_ShouldHandleEscalationAndFallbacks()
    {
        var now = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
        var timeProvider = new FakeTimeProvider(now);
        var sessionGateway = new Mock<ISessionGateway>();
        var paymentRepo = new Mock<IPaymentRepository>();
        var sender = new Mock<INotificationSender>();

        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();
        var sCombined = Guid.NewGuid();
        var sStandalone = Guid.NewGuid();

        sessionGateway.Setup(g => g.GetCompletedSessionsWithFeeAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                // Exited 3h ago (normally r1), but expired debt >= 24h -> escalated to r3
                new CompletedSessionDebtInfo(sCombined, "SES-COMB", Guid.NewGuid(), user1, now.AddHours(-3), 40000)
            });

        var expiredCombined = PaymentTransaction.Create(
            "DEBT_1", 40000m, "Debt", PaymentMethod.PayOs, PaymentType.DebtSettlement, sCombined.ToString(), user1);
        expiredCombined.MarkAsExpired();
        typeof(PaymentTransaction).GetProperty(nameof(PaymentTransaction.ExpiredAtUtc))!
            .SetValue(expiredCombined, now.AddHours(-25));

        var expiredStandalone = PaymentTransaction.Create(
            "DEBT_2", 65000m, "Debt", PaymentMethod.Vnpay, PaymentType.DebtSettlement, sStandalone.ToString(), user2);
        expiredStandalone.MarkAsExpired();
        typeof(PaymentTransaction).GetProperty(nameof(PaymentTransaction.ExpiredAtUtc))!
            .SetValue(expiredStandalone, now.AddHours(-2));

        var invalidNoUser = PaymentTransaction.Create(
            "DEBT_3", 20000m, "Debt", PaymentMethod.Vnpay, PaymentType.DebtSettlement, Guid.NewGuid().ToString(), null);
        invalidNoUser.MarkAsExpired();

        var invalidBadRef = PaymentTransaction.Create(
            "DEBT_4", 20000m, "Debt", PaymentMethod.Vnpay, PaymentType.DebtSettlement, "not-a-guid", user2);
        invalidBadRef.MarkAsExpired();

        paymentRepo.Setup(r => r.GetExpiredDebtTransactionsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { expiredCombined, expiredStandalone, invalidNoUser, invalidBadRef });

        paymentRepo.Setup(r => r.GetPaidOrderReferenceIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        var sent = new List<PaymentNotificationMessage>();
        sender.Setup(s => s.SendAsync(It.IsAny<PaymentNotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentNotificationMessage, CancellationToken>((m, _) => sent.Add(m))
            .Returns(Task.CompletedTask);

        var processor = new DebtReminderProcessor(
            sessionGateway.Object,
            paymentRepo.Object,
            sender.Object,
            NullLogger<DebtReminderProcessor>.Instance,
            timeProvider: timeProvider);

        var count = await processor.ProcessAsync();

        count.Should().Be(2);
        sent.Should().ContainSingle(m => m.ReferenceId == sCombined.ToString() && m.DedupKey == $"debt:{sCombined}:r3" && m.Priority == "High");
        sent.Should().ContainSingle(m => m.ReferenceId == sStandalone.ToString() && m.DedupKey == $"debt:{sStandalone}:r1" && m.Body.Contains("65.000 đ"));
    }

    [Fact]
    public async Task ProcessAsync_WhenSenderThrowsForOneCandidate_ShouldContinueBatchAndLogWarning()
    {
        var now = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
        var timeProvider = new FakeTimeProvider(now);
        var sessionGateway = new Mock<ISessionGateway>();
        var paymentRepo = new Mock<IPaymentRepository>();
        var sender = new Mock<INotificationSender>();
        var logger = new Mock<ILogger<DebtReminderProcessor>>();

        var s1 = Guid.NewGuid();
        var s2 = Guid.NewGuid();

        sessionGateway.Setup(g => g.GetCompletedSessionsWithFeeAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new CompletedSessionDebtInfo(s1, "S1", Guid.NewGuid(), Guid.NewGuid(), now.AddHours(-2), 10000),
                new CompletedSessionDebtInfo(s2, "S2", Guid.NewGuid(), Guid.NewGuid(), now.AddHours(-2), 20000)
            });

        paymentRepo.Setup(r => r.GetExpiredDebtTransactionsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());
        paymentRepo.Setup(r => r.GetPaidOrderReferenceIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string>());

        sender.Setup(s => s.SendAsync(
                It.Is<PaymentNotificationMessage>(m => m.ReferenceId == s1.ToString()),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("downstream failure"));
        sender.Setup(s => s.SendAsync(
                It.Is<PaymentNotificationMessage>(m => m.ReferenceId == s2.ToString()),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var processor = new DebtReminderProcessor(
            sessionGateway.Object,
            paymentRepo.Object,
            sender.Object,
            logger.Object,
            timeProvider: timeProvider);

        var count = await processor.ProcessAsync();

        count.Should().Be(1);
        logger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
