using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Tests.Infrastructure;

namespace SmartParking.Vehicle.Tests;

/// <summary>Integration tests: real Vehicle.API + LocalDB, through the REST routes under /api/vehicles.</summary>
[Collection(VehicleApiCollection.Name)]
public class VehicleApiTests : VehicleApiTestBase
{
    public VehicleApiTests(VehicleApiFactory factory) : base(factory) { }

    // 1
    [Fact]
    public async Task S01_NotSignedIn_Returns401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync<object>(ListUrl, null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync<object>(AddUrl, new { licensePlate = "51H-123.45" }, null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithTokenAsync<object>(ListUrl, "not-a-jwt")).Status);

        // Expired token
        var user = NewUser();
        var expired = Factory.CreateToken(user.UserId, Factory.Sessions.StartSession(user.UserId), DateTime.UtcNow.AddMinutes(-1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithTokenAsync<object>(ListUrl, expired)).Status);
    }

    // 2
    [Fact]
    public async Task S02_AddValidVehicle_Returns201_NormalizedPlate_DisplayAndGuidId()
    {
        var user = NewUser();

        var result = await AddVehicleAsync(user, " 72k 345.67 ", "EV", " VinFast ", "VF 8", "Xe đi làm", "Đỏ");

        Assert.Equal(HttpStatusCode.Created, result.Status);
        var vehicle = result.Data!;
        Assert.NotEqual(Guid.Empty, vehicle.Id);
        Assert.Equal($"{Base}/{vehicle.Id}", result.Raw.Headers.Location?.AbsolutePath);
        Assert.Equal("72K-345.67", vehicle.LicensePlate);
        using (var raw = JsonDocument.Parse(await result.Raw.Content.ReadAsStringAsync()))
            Assert.False(raw.RootElement.GetProperty("data").TryGetProperty("normalizedLicensePlate", out _));
        Assert.Equal("veh-72k-34567", vehicle.VehicleCode);
        Assert.Equal("Car", vehicle.VehicleType);
        Assert.Equal("ev", vehicle.EngineType);
        Assert.Equal("VinFast", vehicle.VehicleBrand);
        Assert.Equal("Owner", vehicle.AccessRole);
        Assert.False(vehicle.HasImage);
        Assert.Null(vehicle.ImageUrl);

        var list = await ListAsync(user);
        Assert.Equal(HttpStatusCode.OK, list.Status);
        Assert.True(list.Success);
        Assert.Equal(vehicle.Id, Assert.Single(list.Data!).Id);

        var details = await GetAsync<VehicleData>(ItemUrl(vehicle.Id), user);
        Assert.Equal(HttpStatusCode.OK, details.Status);
        Assert.Equal("Đỏ", details.Data!.VehicleColor);
        Assert.Equal(DateTimeKind.Utc, details.Data.CreatedAt!.Value.Kind);

        var stored = await Factory.WithDbAsync(db => db.Vehicles.AsNoTracking().SingleAsync(v => v.Id == vehicle.Id));
        Assert.Equal(user.UserId, stored.UserId);
        Assert.True(stored.IsActive);
    }

    // 3
    [Theory]
    [InlineData("ABC-123")]
    [InlineData("00A-123.45")]   // province code below 11
    [InlineData("80NG-123.45")]  // diplomatic plates out of scope
    [InlineData("51H@123.45")]
    [InlineData("")]
    public async Task S03_InvalidPlate_Returns400(string plate)
    {
        var result = await AddVehicleAsync(NewUser(), plate);

        Assert.Equal(HttpStatusCode.BadRequest, result.Status);
        var expected = plate == "" ? VehicleMessages.PlateRequired : VehicleMessages.PlateInvalid;
        Assert.Equal(expected, result.Message);
        Assert.Contains(expected, result.Errors!["licensePlate"]);
    }

    // Validators run (ValidationBehavior registered): too long fields are 400, not 500
    [Fact]
    public async Task S03b_FieldValidation_Returns400_Not500()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);

        var longName = await UpdateKeepingPlateAsync(vehicle, user, customName: new string('x', 300));
        Assert.Equal(HttpStatusCode.BadRequest, longName.Status);
        Assert.Equal(VehicleMessages.CustomNameMaxLength, longName.Message);

        var badEngine = await UpdateKeepingPlateAsync(vehicle, user, engineType: "nuclear-reactor");
        Assert.Equal(HttpStatusCode.BadRequest, badEngine.Status);
        Assert.Equal(VehicleMessages.EngineTypeInvalid, badEngine.Message);

        var longBrand = await AddVehicleAsync(user, NewPlate(), brand: new string('b', 51));
        Assert.Equal(HttpStatusCode.BadRequest, longBrand.Status);
        Assert.Equal(VehicleMessages.BrandMaxLength, longBrand.Message);
    }

    // 4
    [Fact]
    public async Task S04_DuplicatePlate_OwnOrOtherAccount_Returns400WithRightMessage()
    {
        var owner = NewUser();
        var plate = NewPlate();
        await AddVehicleOkAsync(owner, plate);

        var own = await AddVehicleAsync(owner, Normalized(plate).ToLowerInvariant());
        Assert.Equal(HttpStatusCode.BadRequest, own.Status);
        Assert.Equal(VehicleMessages.PlateAlreadyRegisteredByYou, own.Message);

        var other = await AddVehicleAsync(NewUser(), plate);
        Assert.Equal(HttpStatusCode.BadRequest, other.Status);
        Assert.Equal(VehicleMessages.PlateRegisteredByAnotherAccount, other.Message);
    }

    // 4 - concurrent registrations of one plate: exactly one wins, the rest get 409 (no 500)
    [Fact]
    public async Task S04b_ConcurrentSamePlate_OnlyOneSucceeds()
    {
        var plate = NewPlate();
        var users = Enumerable.Range(0, 6).Select(_ => NewUser()).ToList();

        var results = await Task.WhenAll(users.Select(u => AddVehicleAsync(u, plate)));

        Assert.Equal(1, results.Count(r => r.Status == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.Status != HttpStatusCode.Created), r =>
        {
            Assert.Equal(HttpStatusCode.BadRequest, r.Status);
            Assert.Equal(VehicleMessages.PlateRegisteredByAnotherAccount, r.Message);
        });
    }

    // 5
    [Fact]
    public async Task S05_EleventhVehicle_Returns400()
    {
        var user = NewUser();
        for (var i = 0; i < 10; i++)
        {
            await AddVehicleOkAsync(user);
        }

        var eleventh = await AddVehicleAsync(user, NewPlate());

        Assert.Equal(HttpStatusCode.BadRequest, eleventh.Status);
        Assert.Equal("Bạn chỉ được đăng ký tối đa 10 xe.", eleventh.Message);

        // Removing one frees a slot
        var first = (await ListAsync(user)).Data!.Last();
        Assert.Equal(HttpStatusCode.OK, (await RemoveAsync(first.Id, user)).Status);
        Assert.Equal(HttpStatusCode.Created, (await AddVehicleAsync(user, NewPlate())).Status);
    }

    // 6
    [Fact]
    public async Task S06_OtherUsersVehicle_ViewEditRemove_Returns404()
    {
        var owner = NewUser();
        var vehicle = await AddVehicleOkAsync(owner);
        var stranger = NewUser();

        var view = await GetAsync<VehicleData>(ItemUrl(vehicle.Id), stranger);
        Assert.Equal(HttpStatusCode.NotFound, view.Status);
        Assert.Equal(VehicleMessages.VehicleNotFound, view.Message);

        var edit = await UpdateKeepingPlateAsync(vehicle, stranger, customName: "hack");
        Assert.Equal(HttpStatusCode.NotFound, edit.Status);
        Assert.Equal(VehicleMessages.VehicleNotFound, edit.Message);

        Assert.Equal(HttpStatusCode.NotFound, (await RemoveAsync(vehicle.Id, stranger)).Status);
        Assert.Empty((await ListAsync(stranger)).Data!);

        // Same answer as a vehicle that does not exist at all
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync<VehicleData>(ItemUrl(Guid.NewGuid()), stranger)).Status);

        // Owner's vehicle untouched
        var mine = await GetAsync<VehicleData>(ItemUrl(vehicle.Id), owner);
        Assert.Equal(HttpStatusCode.OK, mine.Status);
        Assert.Equal(vehicle.CustomName, mine.Data!.CustomName);
    }

    // 7 - PUT: full update; changing the plate to another vehicle's plate -> 409, keeping its own -> OK
    [Fact]
    public async Task S07_Put_PlateRules_AndVehicleCodeFollowsPlate()
    {
        var user = NewUser();
        var first = await AddVehicleOkAsync(user);
        var second = await AddVehicleOkAsync(user);
        var foreign = await AddVehicleOkAsync(NewUser());

        var toOwnOther = await UpdateAsync(first.Id, new { licensePlate = second.LicensePlate }, user);
        Assert.Equal(HttpStatusCode.BadRequest, toOwnOther.Status);
        Assert.Equal(VehicleMessages.PlateAlreadyRegisteredByYou, toOwnOther.Message);

        var toForeign = await UpdateAsync(first.Id, new { licensePlate = Normalized(foreign.LicensePlate) }, user);
        Assert.Equal(HttpStatusCode.BadRequest, toForeign.Status);
        Assert.Equal(VehicleMessages.PlateRegisteredByAnotherAccount, toForeign.Message);

        // Keeping its own plate (written differently) is fine; other fields are replaced
        var keep = await UpdateAsync(first.Id, new
        {
            licensePlate = Normalized(first.LicensePlate).ToLowerInvariant(),
            vehicleType = "Car",
            engineType = "hybrid",
            vehicleBrand = "Mazda",
            vehicleModel = "CX-5",
            customName = "Xe du lịch",
            vehicleColor = "Đen",
            autoPayment = false
        }, user);
        Assert.Equal(HttpStatusCode.OK, keep.Status);
        Assert.Equal(first.LicensePlate, keep.Data!.LicensePlate);
        Assert.Equal("hybrid", keep.Data.EngineType);
        Assert.Equal("Mazda", keep.Data.VehicleBrand);
        Assert.Equal("Xe du lịch", keep.Data.CustomName);
        Assert.False(keep.Data.AutoPayment);

        var withoutPin = await UpdateAsync(first.Id, new { licensePlate = first.LicensePlate, autoPayment = true }, user);
        Assert.Equal(HttpStatusCode.BadRequest, withoutPin.Status);
        Assert.NotNull(keep.Data.UpdatedAt);

        // New plate: normalized, displayed, and the vehicle code follows it; same id
        var newPlate = NewPlate();
        var change = await UpdateAsync(first.Id, new { licensePlate = newPlate }, user);
        Assert.Equal(HttpStatusCode.OK, change.Status);
        Assert.Equal(first.Id, change.Data!.Id);
        Assert.Equal(Normalized(newPlate), Normalized(change.Data.LicensePlate));
        Assert.Equal($"veh-{Normalized(newPlate)[..3].ToLowerInvariant()}-{Normalized(newPlate)[3..]}", change.Data.VehicleCode);
        // Full update: omitted fields are cleared / defaulted, and a new plate requires fresh consent
        Assert.Null(change.Data.VehicleBrand);
        Assert.Equal("gas/oil", change.Data.EngineType);
        Assert.False(change.Data.AutoPayment);

        // The old plate is free again
        Assert.Equal(HttpStatusCode.Created, (await AddVehicleAsync(NewUser(), first.LicensePlate)).Status);

        var invalid = await UpdateAsync(first.Id, new { licensePlate = "XYZ" }, user);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.Status);
        Assert.Equal(VehicleMessages.PlateInvalid, invalid.Message);

        var missing = await UpdateAsync(first.Id, new { customName = "no plate" }, user);
        Assert.Equal(HttpStatusCode.BadRequest, missing.Status);
        Assert.Equal(VehicleMessages.PlateRequired, missing.Message);
    }

    // Cars only: Motorbike stays in the enum but the API rejects it; motorbike plates are invalid
    [Fact]
    public async Task S07c_CarsOnly_MotorbikeRejected()
    {
        var user = NewUser();

        foreach (var type in new[] { "Motorbike", "2", "Truck" })
        {
            var create = await PostAsync<VehicleData>(AddUrl, new { licensePlate = NewPlate(), vehicleType = type }, user);
            Assert.Equal(HttpStatusCode.BadRequest, create.Status);
            Assert.Equal(VehicleMessages.VehicleTypeUnsupported, create.Message);
        }

        var motorbikePlate = await AddVehicleAsync(user, "59-X1 123.45");
        Assert.Equal(HttpStatusCode.BadRequest, motorbikePlate.Status);
        Assert.Equal(VehicleMessages.PlateInvalid, motorbikePlate.Message);

        var car = await PostAsync<VehicleData>(AddUrl, new { licensePlate = NewPlate(), vehicleType = "car" }, user);
        Assert.Equal(HttpStatusCode.Created, car.Status);
        Assert.Equal("Car", car.Data!.VehicleType);

        var update = await UpdateAsync(car.Data.Id, new { licensePlate = car.Data.LicensePlate, vehicleType = "Motorbike" }, user);
        Assert.Equal(HttpStatusCode.BadRequest, update.Status);
        Assert.Equal(VehicleMessages.VehicleTypeUnsupported, update.Message);
    }

    // Guid is the API id: the display code is not accepted as an id (route constraint)
    [Fact]
    public async Task S07b_VehicleCodeIsNotAnApiId()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);

        var byCode = await GetAsync<object>($"{Base}/{vehicle.VehicleCode}", user);
        Assert.Equal(HttpStatusCode.NotFound, byCode.Status);

        var putByCode = await PutAsync<object>($"{Base}/{vehicle.VehicleCode}", new { licensePlate = vehicle.LicensePlate }, user);
        Assert.Equal(HttpStatusCode.NotFound, putByCode.Status);
    }

    // 8
    [Fact]
    public async Task S08_SoftDelete_RemovedFromList_PlateAndCodeReusable()
    {
        var user = NewUser();
        var plate = NewPlate();
        var vehicle = await AddVehicleOkAsync(user, plate);

        Assert.Equal(HttpStatusCode.OK, (await RemoveAsync(vehicle.Id, user)).Status);

        Assert.DoesNotContain((await ListAsync(user)).Data!, v => v.Id == vehicle.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync<VehicleData>(ItemUrl(vehicle.Id), user)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await RemoveAsync(vehicle.Id, user)).Status);

        var stored = await Factory.WithDbAsync(db => db.Vehicles.AsNoTracking().SingleAsync(v => v.Id == vehicle.Id));
        Assert.False(stored.IsActive);
        Assert.NotNull(stored.DeletedAt);

        // Another account can register the plate again; it gets the same display code but a new id
        var other = NewUser();
        var again = await AddVehicleAsync(other, plate);
        Assert.Equal(HttpStatusCode.Created, again.Status);
        Assert.Equal(vehicle.VehicleCode, again.Data!.VehicleCode);
        Assert.NotEqual(vehicle.Id, again.Data.Id);

        // ...and edits by id hit the active vehicle, never the deleted one
        var edit = await UpdateKeepingPlateAsync(again.Data, other, customName: "Xe mới");
        Assert.Equal(HttpStatusCode.OK, edit.Status);
        Assert.Equal(1, await Factory.WithDbAsync(db =>
            db.Vehicles.CountAsync(v => v.VehicleCode == vehicle.VehicleCode && v.IsActive)));
    }

    // OR-USER-08: vehicle in use cannot be removed
    [Fact]
    public async Task S08b_VehicleInUse_CannotBeRemoved_400()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);
        Factory.Usage.MarkInUse(vehicle.Id);
        try
        {
            var remove = await RemoveAsync(vehicle.Id, user);
            Assert.Equal(HttpStatusCode.BadRequest, remove.Status);
            Assert.Equal(VehicleMessages.VehicleInUse, remove.Message);
            Assert.Contains((await ListAsync(user)).Data!, v => v.Id == vehicle.Id);
        }
        finally
        {
            Factory.Usage.Release(vehicle.Id);
        }
    }

    // Behind the ApiGateway the Location header points to the gateway host
    [Fact]
    public async Task Add_BehindGateway_LocationUsesForwardedHost()
    {
        var user = NewUser();
        using var request = new HttpRequestMessage(HttpMethod.Post, AddUrl)
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { licensePlate = NewPlate() })
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user.Token);
        request.Headers.Add("X-Forwarded-Host", "gateway.test:5169");

        using var response = await Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("gateway.test", response.Headers.Location!.Host);
        Assert.Equal(5169, response.Headers.Location.Port);
    }
}
