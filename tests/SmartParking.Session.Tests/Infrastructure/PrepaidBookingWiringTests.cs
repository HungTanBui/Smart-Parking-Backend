using System.Reflection;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SmartParking.Session.Application;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Infrastructure;
using SmartParking.Session.Infrastructure.GrpcClients;
using Xunit;

namespace SmartParking.Session.Tests.Infrastructure;

/// <summary>
/// The prepaid lookup is an optional constructor argument, so a missing registration would silently
/// bring back the double charge. These tests resolve the handlers from the real container.
/// </summary>
public class PrepaidBookingWiringTests
{
    private static ServiceProvider BuildProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["GrpcServices:BookingUrl"] = "http://localhost:5108" })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSessionApplication();
        services.AddSessionInfrastructure(configuration);
        // Persistence is not under test: stand in for the database-backed services.
        services.AddScoped(_ => Mock.Of<IParkingSessionRepository>());
        services.AddScoped(_ => Mock.Of<IUnitOfWork>());
        return services.BuildServiceProvider();
    }

    private static object? PrepaidField(object handler) =>
        handler.GetType().GetField("_prepaidBookings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(handler);

    [Fact]
    public void Container_ResolvesGrpcPrepaidLookup()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IPrepaidBookingLookup>().Should().BeOfType<PrepaidBookingGrpcLookup>();
    }

    [Fact]
    public void CheckOutHandler_FromContainer_HasPrepaidLookup()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<IRequestHandler<ConfirmCheckOutCommand, ParkingSessionDto>>();

        PrepaidField(handler).Should().NotBeNull();
    }

    [Fact]
    public void RecognizeHandler_FromContainer_HasPrepaidLookup()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<IRequestHandler<RecognizeVehicleCommand, RecognitionResponseDto>>();

        PrepaidField(handler).Should().NotBeNull();
    }
}
