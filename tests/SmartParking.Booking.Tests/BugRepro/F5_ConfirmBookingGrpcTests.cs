// Bug: F5 (report row 14, medium)
// Expected: the internal gRPC ConfirmBooking carries the paid amount (and payment type) so Booking can refuse an
//           underpaid or top-up payment instead of confirming on the caller's word.
// Fix at:  src/Shared/SmartParking.Shared.Grpc/Protos/booking.proto:43-46 (ConfirmBookingRequest),
//          src/Services/Booking/SmartParking.Booking.API/Grpc/BookingGrpcService.cs:78-95 (daominhkhoi),
//          caller src/Services/Payment/SmartParking.Payment.Infrastructure/Services/BookingServiceGateway.cs:64.
//          Service-to-service auth: InternalPortInterceptor.cs:38 (Trần Đình Quốc Hưng) - not covered here.
// Owner:   daominhkhoi (BookingGrpcService), Trần Đình Quốc Hưng (interceptor)
using FluentAssertions;
using SmartParking.Shared.Grpc.Booking;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "F5")]
public class F5_ConfirmBookingGrpcTests
{
    [Fact]
    public void ConfirmBookingRequest_WhenPaymentConfirmsBooking_ShouldCarryPaidAmount()
    {
        // Arrange
        var fields = ConfirmBookingRequest.Descriptor.Fields.InDeclarationOrder().Select(f => f.Name).ToList();

        // Act
        var hasAmount = fields.Any(n => n.Contains("amount", StringComparison.OrdinalIgnoreCase));

        // Assert
        hasAmount.Should().BeTrue(
            "F5: ConfirmBookingRequest only has [{0}], so Booking confirms without knowing how much was paid",
            string.Join(", ", fields));
    }
}
