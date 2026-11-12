using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.TestDoubles;

/// <summary>
/// Builds the real completion service on top of the test's repository mocks, so handler tests exercise the shared logic.
/// </summary>
internal static class CompletionServiceFactory
{
    public static PaymentCompletionService Create(
        Mock<IPaymentRepository> paymentRepository,
        Mock<IUnitOfWork> unitOfWork,
        Mock<IWalletRepository>? walletRepository = null,
        Mock<ISender>? sender = null)
    {
        return new PaymentCompletionService(
            paymentRepository.Object,
            (walletRepository ?? new Mock<IWalletRepository>()).Object,
            unitOfWork.Object,
            (sender ?? new Mock<ISender>()).Object,
            NullLogger<PaymentCompletionService>.Instance);
    }
}
