using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SmartParking.Booking.Application;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// The BOOKING_REQUIRE_POLICY_CONSENT switch reaches the handler through DI: the handler's options parameter is
/// optional, so these tests prove the container injects the registered <see cref="BookingOptions"/> instead of
/// silently falling back to the default.
/// </summary>
public class CreatePendingReservationOptionsDiTests
{
    private readonly Mock<IReservationRepository> _reservations = new();
    private readonly Mock<IParkingSlotGateway> _gateway = new();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Guid _floorId = Guid.NewGuid();
    private readonly Guid _zoneId = Guid.NewGuid();

    /// <summary>
    /// Sets up a gateway where a slot is free, priced and holdable, and the customer has accepted the policy.
    /// </summary>
    public CreatePendingReservationOptionsDiTests()
    {
        _gateway
            .Setup(g => g.HasAcceptedLotPolicyAsync(_userId, _lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _gateway
            .Setup(g => g.GetBookableSlotAsync(_slotId, _lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                _slotId, "A-01", _floorId, 1, _zoneId, "Zone A", "car4", "Available", _lotId, "Bãi A", true, true, string.Empty));
        _gateway
            .Setup(g => g.GetLotPricingAsync(_lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);
        _gateway
            .Setup(g => g.HoldSlotAsync(_slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), _userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "Giữ ô đỗ thành công.", "A-01", _floorId, _zoneId));
    }

    /// <summary>
    /// With the switch off, the DI-built handler never asks Parking about the policy.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Handler_FromDi_SwitchOff_DoesNotCheckPolicy()
    {
        var result = await CreateThroughDiAsync(requirePolicyConsent: false);

        result.Status.Should().Be("Pending");
        _gateway.Verify(
            g => g.HasAcceptedLotPolicyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// With the switch on, the DI-built handler checks the policy exactly once.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Handler_FromDi_SwitchOn_ChecksPolicyOnce()
    {
        var result = await CreateThroughDiAsync(requirePolicyConsent: true);

        result.Status.Should().Be("Pending");
        _gateway.Verify(
            g => g.HasAcceptedLotPolicyAsync(_userId, _lotId, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Builds the real Booking application registrations (MediatR included) over mocked ports, registers the
    /// options the way the infrastructure does, resolves the handler and runs a valid command.
    /// </summary>
    /// <param name="requirePolicyConsent">Value of the switch to register.</param>
    /// <returns>The created reservation.</returns>
    private async Task<ReservationDto> CreateThroughDiAsync(bool requirePolicyConsent)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddBookingApplication();
        services.AddSingleton(_reservations.Object);
        services.AddSingleton(_gateway.Object);
        services.AddSingleton(new Mock<IUnitOfWork>().Object);
        services.AddSingleton(new Mock<INotificationSender>().Object);
        services.AddSingleton(new Mock<ISessionActivityClient>().Object);
        services.AddSingleton(new BookingOptions { RequirePolicyConsent = requirePolicyConsent });

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = provider.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<IRequestHandler<CreatePendingReservationCommand, ReservationDto>>();

        return await handler.Handle(
            new CreatePendingReservationCommand(_userId, _lotId, _slotId, "51A-12345", "car4",
                DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2)),
            CancellationToken.None);
    }
}
