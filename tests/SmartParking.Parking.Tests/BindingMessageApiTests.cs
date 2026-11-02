using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests;

/// <summary>
/// Malformed JSON fails in model binding, where the framework text would otherwise be English.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class BindingMessageApiTests : ParkingApiTestBase
{
    public BindingMessageApiTests(ParkingApiFactory factory) : base(factory) { }

    [Fact]
    public async Task MalformedJson_ReturnsVietnameseFieldMessages()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, AdminBase)
        {
            Content = new StringContent("{bad", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewAdmin().Token);

        using var response = await Client.SendAsync(request);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var messages = doc.RootElement.GetProperty("errors").EnumerateObject()
            .SelectMany(field => field.Value.EnumerateArray().Select(m => m.GetString()));
        Assert.NotEmpty(messages);
        Assert.All(messages, m => Assert.Equal(ParkingLotMessages.InvalidInputValue, m));
    }
}
