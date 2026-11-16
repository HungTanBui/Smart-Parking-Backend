// Feature gap: GAP-LOOKUP (wave 2, red because missing)
// Expected: Booking offers staff/manager a ticket lookup by plate or reservation code, scoped to the lots the caller works at.
// Fix at:  new MediatR query under SmartParking.Booking.Application/Features/Reservations/Queries/, a new action in
//          src/Services/Booking/SmartParking.Booking.API/Controllers/ReservationsController.cs (today only GET {id:guid}, line ~80),
//          and use IReservationRepository.GetByCodeAsync, which exists but has no caller.
// Owner:   Trần Đình Quốc Hưng (controller/repository authors per git blame)
// Assumptions (owner decides): query type name contains ByCode/ByPlate/Lookup (or Search/Find + Reservation|Ticket|Booking);
//          the controller route contains lookup/search/code/plate; the action is limited to Staff/Manager/Admin roles;
//          scoping is done through LotAccess (the same check GetReservationByIdQuery uses).
// The tests use reflection only, so they compile before the feature exists.
using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Booking.API.Controllers;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "GAP-LOOKUP")]
public class GAPLOOKUP_StaffTicketLookupTests
{
    private static readonly Regex LookupName = new(
        @"ByCode|ByPlate|Lookup|(Search|Find).*(Reservation|Ticket|Booking)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static Type? FindLookupQuery() =>
        typeof(ReservationDto).Assembly.GetTypes()
            .Where(t => typeof(IBaseRequest).IsAssignableFrom(t) && !t.IsAbstract)
            .Where(t => LookupName.IsMatch(t.Name) && !t.Name.StartsWith("HasActive") && !t.Name.StartsWith("CheckActive"))
            .FirstOrDefault();

    [Fact]
    public void Application_WhenStaffLooksUpTicket_ShouldHaveQueryByPlateOrReservationCode()
    {
        // Act
        var query = FindLookupQuery();

        // Assert
        query.Should().NotBeNull(
            "GAP-LOOKUP: Booking has no staff ticket lookup by plate or reservation code (expected a MediatR query such as " +
            "LookupReservationQuery / GetReservationByCodeQuery); IReservationRepository.GetByCodeAsync is unused");
    }

    [Fact]
    public void Controller_WhenStaffLooksUpTicket_ShouldExposeLookupActionForStaffAndManager()
    {
        // Arrange
        var actions = typeof(ReservationsController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(m => (Method: m, Get: m.GetCustomAttribute<HttpGetAttribute>()))
            .Where(x => x.Get is not null && x.Get.Template is not null)
            .Where(x => Regex.IsMatch(x.Get!.Template!, "lookup|search|code|plate", RegexOptions.IgnoreCase))
            .ToList();

        // Act
        var allowed = actions
            .Select(x => x.Method.GetCustomAttribute<AuthorizeAttribute>()?.Roles ?? string.Empty)
            .Any(roles => roles.Contains("Staff") && roles.Contains("Manager"));

        // Assert
        actions.Should().NotBeEmpty(
            "GAP-LOOKUP: ReservationsController only has GET {{id:guid}}; no lookup-by-plate/code route exists");
        allowed.Should().BeTrue(
            "GAP-LOOKUP: the lookup action must be [Authorize(Roles = \"...Staff...Manager...\")], not open to every customer");
    }

    [Fact]
    public void Handler_WhenStaffLooksUpTicket_ShouldScopeResultsToTheCallersLots()
    {
        // Arrange
        var query = FindLookupQuery();
        query.Should().NotBeNull("GAP-LOOKUP: lookup query is missing, so scoping cannot be checked");

        // Act
        var handler = typeof(ReservationDto).Assembly.GetTypes()
            .FirstOrDefault(t => !t.IsAbstract && t.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>) && i.GetGenericArguments()[0] == query));

        // Assert
        handler.Should().NotBeNull("GAP-LOOKUP: lookup query has no handler");
        handler!.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
            .Should().Contain(typeof(LotAccess),
                "GAP-LOOKUP: staff may only see tickets of the lot they are on duty at, so the handler must use LotAccess.CanOperateAsync");
    }
}
