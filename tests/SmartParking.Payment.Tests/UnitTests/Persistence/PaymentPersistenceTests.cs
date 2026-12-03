using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Features.Wallet.Commands.MarkLoyaltyVoucherUsed;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Payment.Persistence.Repositories;

namespace SmartParking.Payment.Tests.UnitTests.Persistence;

public class PaymentPersistenceTests : IAsyncLifetime
{
    private const string ConnectionString =
        @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Payment_RepositoryTests;Trusted_Connection=True;TrustServerCertificate=true;";

    private static PaymentDbContext NewContext() =>
        new(new DbContextOptionsBuilder<PaymentDbContext>().UseSqlServer(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task PaymentRepository_And_UnitOfWork_ShouldExecuteCrudAndQueries()
    {
        var userId = Guid.NewGuid();
        var orderRef = "ORDER_12345";
        var txnRef = "TXN_998877";

        var tx = PaymentTransaction.Create(
            txnRef, 50000m, "Payment for booking",
            PaymentMethod.Vnpay, PaymentType.BookingDeposit,
            orderRef, userId);

        await using (var db = NewContext())
        {
            var repo = new PaymentRepository(db);
            var uow = new UnitOfWork(db);

            await repo.AddAsync(tx);
            await uow.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new PaymentRepository(db);

            var byId = await repo.GetByIdAsync(tx.Id);
            byId.Should().NotBeNull();
            byId!.TransactionReference.Should().Be(txnRef);

            var byRef = await repo.GetByReferenceAsync(txnRef);
            byRef.Should().NotBeNull();
            byRef!.Id.Should().Be(tx.Id);

            var byOrder = await repo.GetByOrderReferenceIdAsync(orderRef);
            byOrder.Should().NotBeNull();
            byOrder!.Id.Should().Be(tx.Id);

            (await repo.GetByReferenceAsync("NON_EXIST")).Should().BeNull();
            (await repo.GetByOrderReferenceIdAsync("NON_EXIST")).Should().BeNull();

            // Test update
            byId!.MarkAsCompleted("VNP_123", "NCB", "123", "ATM", "00", DateTime.UtcNow);
            repo.Update(byId);
            await db.SaveChangesAsync();

            var updated = await repo.GetByIdAsync(tx.Id);
            updated!.Status.Should().Be(PaymentStatus.Completed);
        }
    }

    [Fact]
    public async Task WalletRepository_ShouldExecuteAllMethods()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 100000m);

        await using (var db = NewContext())
        {
            var repo = new WalletRepository(db);
            await repo.AddAsync(wallet);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new WalletRepository(db);

            var byUser = await repo.GetByUserIdAsync(userId);
            byUser.Should().NotBeNull();
            byUser!.Balance.Should().Be(100000m);

            var byId = await repo.GetByIdAsync(wallet.Id);
            byId.Should().NotBeNull();

            (await repo.GetByUserIdAsync(Guid.NewGuid())).Should().BeNull();
            (await repo.GetByIdAsync(Guid.NewGuid())).Should().BeNull();

            // Add transaction
            var wTxn = WalletTransaction.CreateTopup(wallet.Id, userId, 50000m, 100000m, "Top up wallet", "REF_TOPUP_1");
            await repo.AddTransactionAsync(wTxn);
            await db.SaveChangesAsync();

            var count = await repo.CountTransactionsByWalletIdAsync(wallet.Id);
            count.Should().Be(1);

            var countTopup = await repo.CountTransactionsByWalletIdAsync(wallet.Id, WalletTransactionType.Topup);
            countTopup.Should().Be(1);

            var countPayment = await repo.CountTransactionsByWalletIdAsync(wallet.Id, WalletTransactionType.Payment);
            countPayment.Should().Be(0);

            var list = await repo.GetTransactionsByWalletIdAsync(wallet.Id, 1, 10);
            list.Should().HaveCount(1);

            var listTopup = await repo.GetTransactionsByWalletIdAsync(wallet.Id, 1, 10, WalletTransactionType.Topup);
            listTopup.Should().HaveCount(1);

            var hasTopup = await repo.HasTopupForReferenceAsync(wallet.Id, "REF_TOPUP_1");
            hasTopup.Should().BeTrue();

            var hasNoTopup = await repo.HasTopupForReferenceAsync(wallet.Id, "NON_EXIST");
            hasNoTopup.Should().BeFalse();

            var dailySpent = await repo.GetDailySpentAmountAsync(wallet.Id, DateTime.UtcNow.Date);
            dailySpent.Should().Be(0m);

            // UpdateAsync
            byId.Deposit(50000m);
            await repo.UpdateAsync(byId);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task ReceiptRepository_ShouldExecuteAllMethods()
    {
        var payment = PaymentTransaction.Create("TXN_REC_01", 30000m, "Receipt Order", PaymentMethod.Wallet, PaymentType.SessionFee);
        var receipt = PaymentReceipt.Create(
            "REC-20261112-0001", payment.Id, "ORDER_REC",
            Guid.NewGuid(), "Nguyen Van A", "51H-123.45",
            30000m, PaymentMethod.Wallet, PaymentType.SessionFee,
            "Bai do A", "Da thanh toan");

        await using (var db = NewContext())
        {
            var pRepo = new PaymentRepository(db);
            await pRepo.AddAsync(payment);

            var repo = new ReceiptRepository(db);
            await repo.AddAsync(receipt);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new ReceiptRepository(db);

            var byId = await repo.GetByIdAsync(receipt.Id);
            byId.Should().NotBeNull();
            byId!.ReceiptNumber.Should().Be("REC-20261112-0001");

            var byPayment = await repo.GetByPaymentIdAsync(payment.Id);
            byPayment.Should().NotBeNull();

            var nextSeq = await repo.GetNextSequenceForDateAsync(DateTime.UtcNow);
            var secondSeq = await repo.GetNextSequenceForDateAsync(DateTime.UtcNow);
            nextSeq.Should().Be(1);
            secondSeq.Should().Be(nextSeq + 1);
            byId.VatRate.Should().Be(0.10m);
            (byId.PreTaxAmount + byId.VatAmount).Should().Be(byId.Amount);

            byId.Cancel("Thanh toan bi loi");
            repo.Update(byId);
            await db.SaveChangesAsync();

            var updated = await repo.GetByIdAsync(receipt.Id);
            updated!.Status.Should().Be(ReceiptStatus.Cancelled);
        }
    }

    [Fact]
    public async Task VatInvoiceRepository_ShouldExecuteAllMethods()
    {
        var payment = PaymentTransaction.Create("TXN_INV_01", 110000m, "Invoice Order", PaymentMethod.Vnpay, PaymentType.SessionFee);
        var invoice = VatInvoice.Create(
            "INV-20261112-0001", "C26TAV", payment.Id,
            null, Guid.NewGuid(),
            "Cong ty SpaceIn", "0312345678", "Quan 1, HCM", "02812345678",
            "Cong ty TNHH Khach Hang", "0398765432", "Quan 3, HCM", "kh@example.com",
            "Nguyen Van B", 110000m, 0.10m, "Mot tram muoi nghin dong");

        await using (var db = NewContext())
        {
            var pRepo = new PaymentRepository(db);
            await pRepo.AddAsync(payment);

            var repo = new VatInvoiceRepository(db);
            await repo.AddAsync(invoice);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new VatInvoiceRepository(db);

            var byId = await repo.GetByIdAsync(invoice.Id);
            byId.Should().NotBeNull();
            byId!.InvoiceNumber.Should().Be("INV-20261112-0001");

            var byPayment = await repo.GetByPaymentIdAsync(payment.Id);
            byPayment.Should().NotBeNull();

            var nextSeq = await repo.GetNextInvoiceNumberSequenceAsync();
            var secondSeq = await repo.GetNextInvoiceNumberSequenceAsync();
            nextSeq.Should().Be(1);
            secondSeq.Should().Be(nextSeq + 1);

            byId.Cancel();
            repo.Update(byId);
            await db.SaveChangesAsync();

            var updated = await repo.GetByIdAsync(invoice.Id);
            updated!.Status.Should().Be(VatInvoiceStatus.Cancelled);
        }

        // Verify Individual VAT invoice persistence with nullable corporate fields
        var payInd = PaymentTransaction.Create("TXN_INV_IND_01", 50000m, "Individual Parking", PaymentMethod.PayOs, PaymentType.SessionFee);
        var indInvoice = VatInvoice.Create(
            "INV-IND-0001", "1C26TML", payInd.Id,
            null, Guid.NewGuid(),
            "Cong ty SpaceIn", "0312345678", "Quan 1, HCM", "02812345678",
            null, null, null, "ind@example.com",
            "Khach Le", 50000m, 0.10m, "Nam muoi nghin dong",
            InvoiceType.Individual, buyerPhone: "0901234567", buyerCitizenId: "079099001234");

        await using (var db = NewContext())
        {
            await new PaymentRepository(db).AddAsync(payInd);
            await new VatInvoiceRepository(db).AddAsync(indInvoice);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var stored = await new VatInvoiceRepository(db).GetByPaymentIdAsync(payInd.Id);
            stored.Should().NotBeNull();
            stored!.InvoiceType.Should().Be(InvoiceType.Individual);
            stored.BuyerCompanyName.Should().BeNull();
            stored.BuyerTaxCode.Should().BeNull();
            stored.BuyerAddress.Should().BeNull();
            stored.BuyerPhone.Should().Be("0901234567");
            stored.BuyerCitizenId.Should().Be("079099001234");
            stored.PreTaxAmount.Should().Be(45455m);
            stored.VatAmount.Should().Be(4545m);
        }
    }

    [Fact]
    public async Task InvoiceAuditLogRepository_ShouldExecuteAllMethods()
    {
        var paymentId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var log = InvoiceAuditLog.Record(
            InvoiceAuditAction.CreateReceipt, invoiceId, paymentId,
            Guid.NewGuid(), "admin@spacein.vn", "127.0.0.1", "Mozilla/5.0", "Tao hoa don dien tu");

        await using (var db = NewContext())
        {
            var repo = new InvoiceAuditLogRepository(db);
            await repo.AddAsync(log);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new InvoiceAuditLogRepository(db);

            var byPayment = await repo.GetByPaymentIdAsync(paymentId);
            byPayment.Should().HaveCount(1);

            var (items, total) = await repo.GetPagedAsync(paymentId, DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddHours(1), 1, 10);
            total.Should().Be(1);
            items.Should().HaveCount(1);

            var (emptyItems, emptyTotal) = await repo.GetPagedAsync(Guid.NewGuid(), null, null, 1, 10);
            emptyTotal.Should().Be(0);
        }
    }

    /// <summary>
    /// Verifies that <see cref="PaymentRepository.GetPendingByOrderReferenceIdAsync"/> returns only non-CashRefund Pending transactions for the target order ordered by creation time.
    /// </summary>
    [Fact]
    public async Task PaymentRepository_GetPendingByOrderReferenceIdAsync_ShouldFilterAndOrderCorrectly()
    {
        var orderRef = Guid.NewGuid().ToString();
        var otherOrderRef = Guid.NewGuid().ToString();

        var firstPending = PaymentTransaction.Create("PEND_1", 50000m, "First pending", PaymentMethod.PayOs, PaymentType.BookingDeposit, orderRef, Guid.NewGuid());
        await Task.Delay(15);
        var secondPending = PaymentTransaction.Create("PEND_2", 50000m, "Second pending", PaymentMethod.Vnpay, PaymentType.BookingDeposit, orderRef, Guid.NewGuid());

        var completedTx = PaymentTransaction.Create("COMP_1", 50000m, "Completed", PaymentMethod.Vnpay, PaymentType.BookingDeposit, orderRef, Guid.NewGuid());
        completedTx.MarkAsCompleted("1", "NCB", "1", "ATM", "00", DateTime.UtcNow);

        var cashOriginal = PaymentTransaction.Create("CASH_ORIG_1", 50000m, "Cash", PaymentMethod.Cash, PaymentType.BookingDeposit, orderRef, Guid.NewGuid(), Guid.NewGuid());
        var cashRefundPending = PaymentTransaction.CreateCashRefund(cashOriginal, 50000m, "refund");

        var otherOrderPending = PaymentTransaction.Create("OTHER_1", 50000m, "Other", PaymentMethod.PayOs, PaymentType.BookingDeposit, otherOrderRef, Guid.NewGuid());

        await using (var db = NewContext())
        {
            var repo = new PaymentRepository(db);
            await repo.AddAsync(secondPending);
            await repo.AddAsync(firstPending);
            await repo.AddAsync(completedTx);
            await repo.AddAsync(cashRefundPending);
            await repo.AddAsync(otherOrderPending);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new PaymentRepository(db);
            var results = await repo.GetPendingByOrderReferenceIdAsync(orderRef);

            results.Should().HaveCount(2);
            results[0].TransactionReference.Should().Be("PEND_1");
            results[1].TransactionReference.Should().Be("PEND_2");
        }
    }

    /// <summary>
    /// Verifies all <see cref="LoyaltyRepository"/> CRUD and query methods against EF Core.
    /// </summary>
    [Fact]
    public async Task LoyaltyRepository_ShouldExecuteAllMethods()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 0m);

        await using (var db = NewContext())
        {
            await new WalletRepository(db).AddAsync(wallet);
            await db.SaveChangesAsync();
        }

        var tx1 = LoyaltyTransaction.Create(wallet.Id, userId, LoyaltyTransactionType.Earn, 10, 10, 10, 100000m, "Earn 1", "LOY_REF_1");
        await Task.Delay(15);
        var tx2 = LoyaltyTransaction.Create(wallet.Id, userId, LoyaltyTransactionType.Earn, 20, 30, 30, 200000m, "Earn 2", "LOY_REF_2");

        await using (var db = NewContext())
        {
            var repo = new LoyaltyRepository(db);
            await repo.AddAsync(tx1);
            await repo.AddAsync(tx2);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new LoyaltyRepository(db);
            (await repo.ExistsByReferenceAsync("LOY_REF_1", LoyaltyTransactionType.Earn)).Should().BeTrue();
            (await repo.ExistsByReferenceAsync("LOY_REF_1", LoyaltyTransactionType.Redeem)).Should().BeFalse();

            var (items, total) = await repo.GetPagedByUserIdAsync(userId, 1, 1);
            total.Should().Be(2);
            items.Should().HaveCount(1);
            items[0].ReferenceId.Should().Be("LOY_REF_2");

            var voucher = LoyaltyVoucher.Create(wallet.Id, userId, "SP5K-DB01", "Voucher 5k", "Desc", 5000m, 15000m, 50);
            await repo.AddVoucherAsync(voucher);
            await db.SaveChangesAsync();

            var loadedVouchers = await repo.GetVouchersByUserIdAsync(userId);
            loadedVouchers.Should().ContainSingle(v => v.Code == "SP5K-DB01");

            var byCode = await repo.GetVoucherByCodeAsync(userId, "sp5k-db01");
            byCode.Should().NotBeNull();
            byCode!.MarkAsUsed("BK-100");
            repo.UpdateVoucher(byCode);
            await db.SaveChangesAsync();

            var reloaded = await repo.GetVoucherByCodeAsync(userId, "SP5K-DB01");
            reloaded!.Status.Should().Be(LoyaltyVoucherStatus.Used);
        }
    }

    [Fact]
    public async Task PaymentRepository_DebtReminderQueries_ShouldFilterPaidAndExpiredDebtTransactions()
    {
        var now = DateTime.UtcNow;
        var paidSessionRef = Guid.NewGuid().ToString();
        var paidDebtRef = Guid.NewGuid().ToString();
        var bookingOnlyRef = Guid.NewGuid().ToString();
        var unpaidExpiredRef = Guid.NewGuid().ToString();
        var userId = Guid.NewGuid();

        var completedSession = PaymentTransaction.Create("SES_PAID_1", 30000m, "Session", PaymentMethod.Cash, PaymentType.SessionFee, paidSessionRef, userId, Guid.NewGuid());
        completedSession.MarkAsCompleted("SES_PAID_1", "CASH", null, "CASH_COUNTER", "00", now);

        var completedDebt = PaymentTransaction.Create("DEBT_PAID_1", 40000m, "Debt", PaymentMethod.PayOs, PaymentType.DebtSettlement, paidDebtRef, userId);
        completedDebt.MarkAsCompleted("PL_1", "VietQR", "R1", "VietQR", "00", now);

        var completedBooking = PaymentTransaction.Create("BK_PAID_1", 50000m, "Booking", PaymentMethod.Vnpay, PaymentType.BookingDeposit, bookingOnlyRef, userId);
        completedBooking.MarkAsCompleted("VNP_1", "NCB", "R2", "ATM", "00", now);

        var expiredDebtRecent = PaymentTransaction.Create("DEBT_EXP_RECENT", 45000m, "Debt", PaymentMethod.PayOs, PaymentType.DebtSettlement, unpaidExpiredRef, userId);
        expiredDebtRecent.MarkAsExpired();

        var expiredDebtNoUser = PaymentTransaction.Create("DEBT_EXP_NOUSER", 20000m, "Debt", PaymentMethod.PayOs, PaymentType.DebtSettlement, Guid.NewGuid().ToString(), null);
        expiredDebtNoUser.MarkAsExpired();

        var expiredDebtOld = PaymentTransaction.Create("DEBT_EXP_OLD", 25000m, "Debt", PaymentMethod.PayOs, PaymentType.DebtSettlement, Guid.NewGuid().ToString(), userId);
        expiredDebtOld.MarkAsExpired();
        typeof(PaymentTransaction).GetProperty(nameof(PaymentTransaction.ExpiredAtUtc))!
            .SetValue(expiredDebtOld, now.AddDays(-10));

        await using (var db = NewContext())
        {
            var repo = new PaymentRepository(db);
            await repo.AddAsync(completedSession);
            await repo.AddAsync(completedDebt);
            await repo.AddAsync(completedBooking);
            await repo.AddAsync(expiredDebtRecent);
            await repo.AddAsync(expiredDebtNoUser);
            await repo.AddAsync(expiredDebtOld);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new PaymentRepository(db);

            (await repo.GetPaidOrderReferenceIdsAsync(Array.Empty<string>())).Should().BeEmpty();

            var paidSet = await repo.GetPaidOrderReferenceIdsAsync(new[]
            {
                paidSessionRef,
                paidDebtRef,
                bookingOnlyRef,
                unpaidExpiredRef,
                " "
            });

            paidSet.Should().Contain(paidSessionRef);
            paidSet.Should().Contain(paidDebtRef);
            paidSet.Should().NotContain(bookingOnlyRef);
            paidSet.Should().NotContain(unpaidExpiredRef);

            var expiredDebts = await repo.GetExpiredDebtTransactionsAsync(now.AddDays(-7));
            expiredDebts.Should().ContainSingle(x => x.TransactionReference == "DEBT_EXP_RECENT");
        }
    }

    /// <summary>
    /// Verifies that concurrent consumption of the same loyalty voucher succeeds once and rejects the second save with 400.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task LoyaltyVoucher_ConcurrentMarkAsUsed_RejectsSecondConsumerWithBadRequest()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 0m);
        var voucher = LoyaltyVoucher.Create(wallet.Id, userId, "SP10K-RACE", "Voucher 10k", "Desc", 10000m, 20000m, 100);

        await using (var setupDb = NewContext())
        {
            await new WalletRepository(setupDb).AddAsync(wallet);
            await new LoyaltyRepository(setupDb).AddVoucherAsync(voucher);
            await setupDb.SaveChangesAsync();
        }

        await using var db1 = NewContext();
        await using var db2 = NewContext();
        var handler1 = new MarkLoyaltyVoucherUsedCommandHandler(new LoyaltyRepository(db1), new UnitOfWork(db1));
        var handler2 = new MarkLoyaltyVoucherUsedCommandHandler(new LoyaltyRepository(db2), new UnitOfWork(db2));

        var repo1 = new LoyaltyRepository(db1);
        var repo2 = new LoyaltyRepository(db2);
        var v1 = await repo1.GetVoucherByCodeAsync(userId, "SP10K-RACE");
        var v2 = await repo2.GetVoucherByCodeAsync(userId, "SP10K-RACE");
        v1.Should().NotBeNull();
        v2.Should().NotBeNull();

        v1!.MarkAsUsed("ORD-1");
        repo1.UpdateVoucher(v1);
        await new UnitOfWork(db1).SaveChangesAsync();

        v2!.MarkAsUsed("ORD-2");
        repo2.UpdateVoucher(v2);
        var act = () => new UnitOfWork(db2).SaveChangesAsync();

        var ex = (await act.Should().ThrowAsync<BadRequestException>()).Which;
        ex.ErrorCode.Should().Be("VOUCHER_ALREADY_USED");

        // Handler check on sequential reuse also fails with 400
        var secondHandlerCall = () => handler2.Handle(new MarkLoyaltyVoucherUsedCommand(userId, "SP10K-RACE", "ORD-3"), CancellationToken.None);
        (await secondHandlerCall.Should().ThrowAsync<BadRequestException>()).Which.ErrorCode.Should().Be("VOUCHER_ALREADY_USED");
    }
}
