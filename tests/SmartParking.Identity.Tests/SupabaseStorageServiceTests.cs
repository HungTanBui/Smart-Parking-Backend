using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Identity.Infrastructure.Storage;

namespace SmartParking.Identity.Tests;

public class SupabaseStorageServiceTests
{
    private readonly Mock<ILogger<SupabaseStorageService>> _loggerMock = new();

    [Theory]
    [InlineData("https://myproject.supabase.co/rest/v1/", "https://myproject.supabase.co")]
    [InlineData("https://myproject.supabase.co/rest/v1", "https://myproject.supabase.co")]
    [InlineData("https://myproject.supabase.co/", "https://myproject.supabase.co")]
    [InlineData("https://myproject.supabase.co", "https://myproject.supabase.co")]
    public void NormalizeBaseUrl_ShouldStripSubpaths_AndReturnBaseAuthority(string input, string expected)
    {
        var result = SupabaseStorageService.NormalizeBaseUrl(input);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("https://myproject.supabase.co/storage/v1/object/public/avatars/user123_456.jpg", "avatars", "user123_456.jpg")]
    [InlineData("https://myproject.supabase.co/storage/v1/object/public/avatars/subfolder/user123.png", "avatars", "subfolder/user123.png")]
    [InlineData("https://myproject.supabase.co/storage/v1/object/avatars/subfolder/user123.png", "avatars", "subfolder/user123.png")]
    [InlineData("https://res.cloudinary.com/demo/image/upload/v1234/test.jpg", "avatars", null)]
    [InlineData("https://lh3.googleusercontent.com/a/test", "avatars", null)]
    [InlineData("", "avatars", null)]
    [InlineData(null, "avatars", null)]
    [InlineData("https://evil.example.com/storage/v1/object/public/avatars/victim.jpg", "avatars", null)]
    [InlineData("https://myproject.supabase.co.evil.example.com/storage/v1/object/public/avatars/victim.jpg", "avatars", null)]
    [InlineData("http://myproject.supabase.co/storage/v1/object/public/avatars/user123_456.jpg", "avatars", null)]
    [InlineData("https://myproject.supabase.co/prefix/storage/v1/object/public/avatars/user123_456.jpg", "avatars", null)]
    [InlineData("https://myproject.supabase.co/storage/v1/object/public/vehicle-images/car.jpg", "avatars", null)]
    [InlineData("https://myproject.supabase.co/storage/v1/object/public/avatars/a%2F..%2F..%2Fother.jpg", "avatars", null)]
    public void ExtractFilePathFromUrl_ShouldExtractCorrectFilePath(string? url, string bucket, string? expected)
    {
        var result = SupabaseStorageService.ExtractFilePathFromUrl(url, bucket, "https://myproject.supabase.co");
        Assert.Equal(expected, result);
    }

    [Fact]
    public void ExtractFilePathFromUrl_WhenStorageUrlNotConfigured_ShouldReturnNull()
    {
        var result = SupabaseStorageService.ExtractFilePathFromUrl(
            "https://myproject.supabase.co/storage/v1/object/public/avatars/user123_456.jpg", "avatars", "");
        Assert.Null(result);
    }

    [Fact]
    public async Task DeleteFileByUrlAsync_WhenUrlOnForeignHost_ShouldNotCallStorage()
    {
        var settings = new SupabaseStorageSettings
        {
            Url = "https://myproject.supabase.co",
            ServiceRoleKey = "test-service-role-key",
            StorageBucket = "avatars"
        };
        var called = false;
        var handler = new MockHttpMessageHandler(_ =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        var service = new SupabaseStorageService(new HttpClient(handler), Options.Create(settings), _loggerMock.Object);

        var result = await service.DeleteFileByUrlAsync("https://evil.example.com/storage/v1/object/public/avatars/victim.jpg");

        Assert.False(result);
        Assert.False(called);
        Assert.Null(service.GetFilePathFromUrl("https://evil.example.com/storage/v1/object/public/avatars/victim.jpg"));
        Assert.Equal("u_1.png", service.GetFilePathFromUrl("https://myproject.supabase.co/storage/v1/object/public/avatars/u_1.png"));
    }

    [Fact]
    public async Task UploadFileAsync_WhenSuccessful_ShouldReturnPublicUrl()
    {
        // Arrange
        var settings = new SupabaseStorageSettings
        {
            Url = "https://myproject.supabase.co/rest/v1/",
            ServiceRoleKey = "test-service-role-key",
            StorageBucket = "avatars"
        };

        HttpRequestMessage? capturedRequest = null;
        var handler = new MockHttpMessageHandler(async req =>
        {
            capturedRequest = req;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"Key\":\"avatars/user1_123.jpg\"}")
            };
        });

        var httpClient = new HttpClient(handler);
        var service = new SupabaseStorageService(httpClient, Options.Create(settings), _loggerMock.Object);

        var fileBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }; // fake jpg bytes

        // Act
        var result = await service.UploadFileAsync(fileBytes, "user1_123.jpg", "image/jpeg");

        // Assert
        Assert.NotNull(capturedRequest);
        Assert.Equal(HttpMethod.Post, capturedRequest!.Method);
        Assert.Equal("https://myproject.supabase.co/storage/v1/object/avatars/user1_123.jpg", capturedRequest.RequestUri!.ToString());
        Assert.Equal("test-service-role-key", capturedRequest.Headers.GetValues("apikey").First());
        Assert.Equal("Bearer", capturedRequest.Headers.Authorization!.Scheme);
        Assert.Equal("test-service-role-key", capturedRequest.Headers.Authorization.Parameter);
        Assert.Equal("true", capturedRequest.Headers.GetValues("x-upsert").First());
        Assert.Equal("image/jpeg", capturedRequest.Content!.Headers.ContentType!.MediaType);

        Assert.Equal("https://myproject.supabase.co/storage/v1/object/public/avatars/user1_123.jpg", result);
    }

    [Fact]
    public async Task UploadFileAsync_WhenErrorOccurs_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var settings = new SupabaseStorageSettings
        {
            Url = "https://myproject.supabase.co",
            ServiceRoleKey = "test-service-role-key",
            StorageBucket = "avatars"
        };

        var handler = new MockHttpMessageHandler(async _ =>
            new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"error\":\"File too large\"}")
            });

        var httpClient = new HttpClient(handler);
        var service = new SupabaseStorageService(httpClient, Options.Create(settings), _loggerMock.Object);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UploadFileAsync(new byte[] { 1, 2, 3 }, "test.jpg"));

        Assert.Contains("File too large", ex.Message);
    }

    [Fact]
    public async Task DeleteFileByUrlAsync_WhenValidSupabaseUrl_ShouldSendDeleteRequest()
    {
        // Arrange
        var settings = new SupabaseStorageSettings
        {
            Url = "https://myproject.supabase.co",
            ServiceRoleKey = "test-service-role-key",
            StorageBucket = "avatars"
        };

        string? capturedBody = null;
        HttpRequestMessage? capturedRequest = null;
        var handler = new MockHttpMessageHandler(async req =>
        {
            capturedRequest = req;
            if (req.Content != null)
            {
                capturedBody = await req.Content.ReadAsStringAsync();
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[{\"name\":\"user1_123.jpg\"}]")
            };
        });

        var httpClient = new HttpClient(handler);
        var service = new SupabaseStorageService(httpClient, Options.Create(settings), _loggerMock.Object);

        var url = "https://myproject.supabase.co/storage/v1/object/public/avatars/user1_123.jpg";

        // Act
        var result = await service.DeleteFileByUrlAsync(url);

        // Assert
        Assert.True(result);
        Assert.NotNull(capturedRequest);
        Assert.Equal(HttpMethod.Delete, capturedRequest!.Method);
        Assert.Equal("https://myproject.supabase.co/storage/v1/object/avatars", capturedRequest.RequestUri!.ToString());

        Assert.NotNull(capturedBody);
        Assert.Contains("user1_123.jpg", capturedBody);
    }

    [Fact]
    public async Task DeleteFileByUrlAsync_WhenExternalNonSupabaseUrl_ShouldReturnFalseWithoutHttpCall()
    {
        // Arrange
        var settings = new SupabaseStorageSettings
        {
            Url = "https://myproject.supabase.co",
            ServiceRoleKey = "test-service-role-key",
            StorageBucket = "avatars"
        };

        var handler = new MockHttpMessageHandler(async _ =>
            throw new InvalidOperationException("Http call should not be made for external URLs."));

        var httpClient = new HttpClient(handler);
        var service = new SupabaseStorageService(httpClient, Options.Create(settings), _loggerMock.Object);

        // Act
        var result = await service.DeleteFileByUrlAsync("https://lh3.googleusercontent.com/a/test");

        // Assert
        Assert.False(result);
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _handler;

        public MockHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _handler(request);
        }
    }
}
