using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Notification.Domain.Interfaces;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Infrastructure.Authentication;

namespace SmartParking.Notification.Tests.API;

/// <summary>
/// The real API with an in-memory repository and every session accepted, so authenticated calls work without SQL or Redis.
/// </summary>
public class AuthenticatedNotificationApiFactory : NotificationApiFactory
{
    public FakeNotificationRepository Repository { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<INotificationRepository>();
            services.RemoveAll<IUnitOfWork>();
            services.AddSingleton<INotificationRepository>(Repository);
            services.AddSingleton<IUnitOfWork>(Repository);

            var sessions = new Mock<ISessionValidator>();
            sessions.Setup(s => s.ValidateAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(SessionValidationResult.Valid);
            services.RemoveAll<ISessionValidator>();
            services.AddSingleton(sessions.Object);
        });
    }

    /// <summary>Signs a JWT with the same settings Identity uses.</summary>
    public string CreateToken(Guid userId)
    {
        var configuration = Services.GetRequiredService<IConfiguration>();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["JwtSettings:Secret"]!));
        var token = new JwtSecurityToken(
            issuer: configuration["JwtSettings:Issuer"],
            audience: configuration["JwtSettings:Audience"],
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(JwtRegisteredClaimNames.Sid, Guid.NewGuid().ToString())
            ],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

/// <summary>
/// PUT /api/v1/notifications/preferences (B1, B3).
/// </summary>
public class PreferencesApiTests : IClassFixture<AuthenticatedNotificationApiFactory>
{
    private readonly AuthenticatedNotificationApiFactory _factory;
    private readonly HttpClient _client;
    private readonly Guid _userId = Guid.NewGuid();

    public PreferencesApiTests(AuthenticatedNotificationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken(_userId));
    }

    [Fact]
    public async Task Put_FalseThenTrue_ShouldReturn200AndPersist()
    {
        var off = await _client.PutAsJsonAsync("/api/v1/notifications/preferences", new { emailEnabled = false });
        off.StatusCode.Should().Be(HttpStatusCode.OK, await off.Content.ReadAsStringAsync());
        _factory.Repository.Preferences.Single(p => p.UserId == _userId).EmailEnabled.Should().BeFalse();
        (await _client.GetStringAsync("/api/v1/notifications/preferences")).Should().Contain("\"emailEnabled\":false");

        var on = await _client.PutAsJsonAsync("/api/v1/notifications/preferences", new { emailEnabled = true });
        on.StatusCode.Should().Be(HttpStatusCode.OK, await on.Content.ReadAsStringAsync());
        _factory.Repository.Preferences.Single(p => p.UserId == _userId).EmailEnabled.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"emailEnabled\":null}")]
    public async Task Put_WithoutValue_ShouldReturn400Envelope(string body)
    {
        var response = await _client.PutAsync("/api/v1/notifications/preferences", new StringContent(body, Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("success").GetBoolean().Should().BeFalse();
        json.RootElement.GetProperty("errorCode").GetString().Should().Be("VALIDATION_ERROR");
        json.RootElement.GetProperty("errors").EnumerateObject().Should().NotBeEmpty();
    }
}

/// <summary>
/// The internal gRPC Send answers only on the gRPC socket port, even when the Host header claims that port (L1).
/// </summary>
public class GrpcPortTests : IClassFixture<NotificationApiFactory>
{
    private readonly NotificationApiFactory _factory;

    public GrpcPortTests(NotificationApiFactory factory) => _factory = factory;

    private static async Task<StatusCode> Send(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory)
    {
        // The address makes the Host header "localhost:5109", which passes RequireHost.
        using var channel = GrpcChannel.ForAddress("http://localhost:5109", new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() });
        var call = () => new NotificationGrpc.NotificationGrpcClient(channel).SendAsync(new SendNotificationRequest()).ResponseAsync;
        return (await call.Should().ThrowAsync<RpcException>()).Which.StatusCode;
    }

    [Fact]
    public async Task Send_WithForgedHostOnAnotherPort_ShouldBePermissionDenied()
    {
        (await Send(_factory)).Should().Be(StatusCode.PermissionDenied);
    }

    [Fact]
    public async Task Send_OnTheGrpcPort_ShouldReachTheHandler()
    {
        var onGrpcPort = _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddTransient<Microsoft.AspNetCore.Hosting.IStartupFilter, GrpcPortStartupFilter>()));

        // An empty request fails validation inside the handler, which proves the port check let it through.
        (await Send(onGrpcPort)).Should().Be(StatusCode.InvalidArgument);
    }

    private sealed class GrpcPortStartupFilter : Microsoft.AspNetCore.Hosting.IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.LocalPort = 5109;
                return nextMiddleware();
            });
            next(app);
        };
    }
}
