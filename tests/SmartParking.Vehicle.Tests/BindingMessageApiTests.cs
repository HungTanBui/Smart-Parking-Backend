using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Tests.Infrastructure;

namespace SmartParking.Vehicle.Tests;

/// <summary>
/// Malformed JSON fails in model binding, where the framework text would otherwise be English.
/// </summary>
[Collection(VehicleApiCollection.Name)]
public class BindingMessageApiTests : VehicleApiTestBase
{
    public BindingMessageApiTests(VehicleApiFactory factory) : base(factory) { }

    [Fact]
    public async Task MalformedJson_ReturnsVietnameseFieldMessages()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, AddUrl)
        {
            Content = new StringContent("{bad", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewUser().Token);

        using var response = await Client.SendAsync(request);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var messages = doc.RootElement.GetProperty("errors").EnumerateObject()
            .SelectMany(field => field.Value.EnumerateArray().Select(m => m.GetString()));
        Assert.NotEmpty(messages);
        Assert.All(messages, m => Assert.Equal(VehicleMessages.InvalidInputValue, m));
    }
}
