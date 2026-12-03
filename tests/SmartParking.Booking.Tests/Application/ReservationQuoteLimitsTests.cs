using System.Diagnostics;
using FluentAssertions;
using FluentValidation;
using FluentValidation.TestHelper;
using SmartParking.Booking.Application.Common.Behaviors;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// SEC-SEG-01 / review H1: the quote accepts only what a booking accepts (24 h per hourly booking, start at most
/// 30 days ahead and not in the past), so a quote can no longer make the calculator work on years of minutes. A
/// validation failure becomes 400 through the <see cref="ValidationBehavior{TRequest, TResponse}"/> and the error
/// handler (ValidationException → 400).
/// </summary>
public class ReservationQuoteLimitsTests
{
    private readonly GetReservationQuoteQueryValidator _validator = new();

    /// <summary>
    /// Builds an hourly quote query starting in one hour.
    /// </summary>
    /// <param name="duration">Booked length.</param>
    /// <returns>The query.</returns>
    private static GetReservationQuoteQuery Hourly(TimeSpan duration)
    {
        var start = DateTime.UtcNow.AddHours(1);
        return new GetReservationQuoteQuery(Guid.NewGuid(), start, start + duration, "Hourly");
    }

    /// <summary>The longest hourly booking (7 days) is quoted.</summary>
    [Fact]
    public void Quote_MaxHourlyDuration_IsValid()
    {
        _validator.TestValidate(Hourly(TimeSpan.FromHours(CreatePendingReservationCommandValidator.MaxHourlyDurationHours))).ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>One hour over the limit is refused like the create command does.</summary>
    [Fact]
    public void Quote_OverMaxHourlyDuration_IsRefused()
    {
        _validator.TestValidate(Hourly(TimeSpan.FromHours(CreatePendingReservationCommandValidator.MaxHourlyDurationHours + 1))).ShouldHaveValidationErrorFor(nameof(GetReservationQuoteQuery.EndTime));
    }

    /// <summary>30 years is refused quickly, before any price is computed (the pipeline never reaches the handler).</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    [Trait("Category", "Performance")]
    public async Task Quote_ThirtyYears_IsRefusedFast_WithoutCallingTheHandler()
    {
        var behavior = new ValidationBehavior<GetReservationQuoteQuery, ReservationQuoteDto>([_validator]);
        var handlerCalled = false;

        var act = () => behavior.Handle(
            Hourly(TimeSpan.FromDays(365 * 30)),
            _ =>
            {
                handlerCalled = true;
                return Task.FromResult<ReservationQuoteDto>(null!);
            },
            CancellationToken.None);

        // First call warms up JIT and the validator, so the timed call measures validation only.
        await act.Should().ThrowAsync<ValidationException>();
        var watch = Stopwatch.StartNew();
        await act.Should().ThrowAsync<ValidationException>();
        watch.Stop();
        handlerCalled.Should().BeFalse();
        watch.ElapsedMilliseconds.Should().BeLessThan(50);
    }

    /// <summary>A start more than 30 days ahead or far in the past is refused, as for a booking.</summary>
    /// <param name="startOffsetDays">Start relative to now, in days.</param>
    [Theory]
    [InlineData(31)]
    [InlineData(-1)]
    public void Quote_StartOutsideTheBookingHorizon_IsRefused(int startOffsetDays)
    {
        var start = DateTime.UtcNow.AddDays(startOffsetDays);

        _validator.TestValidate(new GetReservationQuoteQuery(Guid.NewGuid(), start, start.AddHours(2), "Hourly"))
            .ShouldHaveValidationErrorFor(x => x.StartTime);
    }

    /// <summary>A monthly quote has no end time to check, but the same start horizon as a monthly booking.</summary>
    [Fact]
    public void Quote_Monthly_UsesTheCreateRules()
    {
        var soon = DateTime.UtcNow.AddDays(1);
        var far = DateTime.UtcNow.AddDays(40);

        _validator.TestValidate(new GetReservationQuoteQuery(Guid.NewGuid(), soon, soon, "Monthly")).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(new GetReservationQuoteQuery(Guid.NewGuid(), far, far, "Monthly")).ShouldHaveValidationErrorFor(x => x.StartTime);
        _validator.TestValidate(new GetReservationQuoteQuery(Guid.NewGuid(), soon, soon, "Weekly")).ShouldHaveValidationErrorFor(x => x.BookingType);
    }
}
