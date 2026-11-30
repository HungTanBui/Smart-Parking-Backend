using System.Net;
using System.Net.Sockets;
using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Infrastructure.ExternalServices.Barrier;
using SmartParking.Session.Infrastructure.ExternalServices.Vision;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Session.Infrastructure.Storage;
using SmartParking.Session.Infrastructure.Security;
using SmartParking.Shared.Grpc.Booking;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Payment;
using SmartParking.Shared.Grpc.Security;
using SmartParking.Shared.Grpc.Vehicle;

namespace SmartParking.Session.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers Session infrastructure gateways, storage, and cryptographic services.</summary>
    /// <param name="services">Service collection.</param><param name="configuration">Application configuration.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddSessionInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Vision AI Service HTTP Client (force IPv4 first so host.docker.internal works on Docker Desktop bridge networks)
        services.Configure<VisionServiceOptions>(
            configuration.GetSection(VisionServiceOptions.SectionName));

        services.AddHttpClient<IVisionPlateRecognizer, VisionServiceClient>(client =>
        {
            var timeoutSec = configuration.GetValue<int?>("VisionService:TimeoutSeconds") ?? 15;
            client.Timeout = TimeSpan.FromSeconds(timeoutSec);
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            ConnectCallback = async (context, cancellationToken) =>
            {
                var entry = await Dns.GetHostEntryAsync(context.DnsEndPoint.Host, AddressFamily.InterNetwork, cancellationToken);
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(entry.AddressList, context.DnsEndPoint.Port, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        });

        // Supabase session image storage (lost-ticket documents use the same settings and named client)
        services.Configure<SupabaseSessionStorageSettings>(options =>
        {
            configuration.GetSection(SupabaseSessionStorageSettings.SectionName).Bind(options);
            options.LostTicketDocumentsBucket = configuration["LostTicketDocuments:Bucket"] ?? options.LostTicketDocumentsBucket;
            if (string.IsNullOrWhiteSpace(options.Url))
            {
                options.Url = Environment.GetEnvironmentVariable("SUPABASE_URL") ?? string.Empty;
            }
            if (string.IsNullOrWhiteSpace(options.ServiceRoleKey))
            {
                options.ServiceRoleKey = Environment.GetEnvironmentVariable("SUPABASE_SERVICE_ROLE_KEY") ?? string.Empty;
            }
            var envBucket = Environment.GetEnvironmentVariable("SUPABASE_SESSION_BUCKET");
            if (!string.IsNullOrWhiteSpace(envBucket))
            {
                options.SessionBucket = envBucket;
            }
        });

        services.AddHttpClient(SupabaseSessionImageStorage.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<SupabaseSessionImageStorage>();
        services.AddScoped<ISessionImageStorage>(sp => sp.GetRequiredService<SupabaseSessionImageStorage>());
        services.AddScoped<ILostTicketDocumentStorage, SupabaseLostTicketDocumentStorage>();
        services.AddSingleton<ILostTicketDocumentProtector, AesGcmLostTicketDocumentProtector>();

        // gRPC Clients to Parking Service (:5102) and Vehicle Service (:5103)
        var parkingGrpcUrl = configuration["GrpcServices:ParkingUrl"] ?? "http://localhost:5102";
        var vehicleGrpcUrl = configuration["GrpcServices:VehicleUrl"] ?? "http://localhost:5103";

        services.AddSingleton(_ =>
        {
            var invoker = InternalGrpcChannelFactory.CreateCallInvoker(parkingGrpcUrl, configuration, "Session");
            return new ParkingLotGrpc.ParkingLotGrpcClient(invoker);
        });

        services.AddSingleton(_ =>
        {
            var invoker = InternalGrpcChannelFactory.CreateCallInvoker(vehicleGrpcUrl, configuration, "Session");
            return new VehicleGrpc.VehicleGrpcClient(invoker);
        });

        services.AddScoped<IParkingLotGrpcGateway, ParkingLotGrpcGateway>();
        services.AddScoped<ILotPricingGateway, LotPricingGrpcGateway>();
        services.AddScoped<IVehicleGrpcGateway, VehicleGrpcGateway>();

        // Prepaid bookings live in Booking Service (gRPC :5108); check-out deducts them from the fee.
        var bookingGrpcUrl = configuration["GrpcServices:BookingUrl"] ?? "http://localhost:5108";
        services.AddSingleton(_ => new BookingGrpc.BookingGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(bookingGrpcUrl, configuration, "Session")));
        services.AddScoped<IPrepaidBookingLookup, PrepaidBookingGrpcLookup>();

        // Check-in/out notifications go to Notification Service (:5109); the channel connects lazily, so startup never waits on it.
        var notificationGrpcUrl = configuration["GrpcServices:NotificationUrl"] ?? "http://localhost:5109";
        services.AddSingleton(_ => new NotificationGrpc.NotificationGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(notificationGrpcUrl, configuration, "Session")));
        services.AddScoped<INotificationSender, NotificationGrpcSender>();

        // Session check-out fee recording goes to Payment Service (:5107) automatically on exit.
        var paymentGrpcUrl = configuration["GrpcServices:PaymentUrl"] ?? "http://localhost:5107";
        services.AddSingleton(_ => new PaymentGrpc.PaymentGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(paymentGrpcUrl, configuration, "Session")));
        services.AddScoped<ISessionPaymentGateway, SessionPaymentGrpcGateway>();

        // Select entry barrier gateway by configuration: default to Simulated for IoT gate simulation unless Manual is configured.
        services.Configure<BarrierOptions>(
            configuration.GetSection(BarrierOptions.SectionName));
        var barrierMode = configuration[$"{BarrierOptions.SectionName}:{nameof(BarrierOptions.Mode)}"];
        if (string.Equals(barrierMode, "Manual", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IBarrierGateway, ManualBarrierGateway>();
        }
        else
        {
            services.AddScoped<IBarrierGateway, SimulatedBarrierGateway>();
        }

        return services;
    }
}
