using SmartParking.Payment.Application.Common.Models;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Service interface for interacting with the VNPAY payment gateway.
/// </summary>
public interface IVnpayService : IPaymentGateway
{
}
