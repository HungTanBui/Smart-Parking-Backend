using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Tests.Infrastructure;

namespace SmartParking.Vehicle.Tests;

[Collection(VehicleApiCollection.Name)]
public class VehicleImageApiTests : VehicleApiTestBase
{
    public VehicleImageApiTests(VehicleApiFactory factory) : base(factory) { }

    private async Task<string?> StoredImagePathAsync(Guid vehicleId) =>
        await Factory.WithDbAsync(db => db.Vehicles.AsNoTracking().Where(v => v.Id == vehicleId).Select(v => v.ImageObjectPath).SingleAsync());

    // 9
    [Fact]
    public async Task S09a_UploadValidJpg_ThenGetImage_ReturnsSameBytes()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);
        var jpg = JpegBytes();

        var upload = await UploadImageAsync(vehicle.Id, jpg, "car.jpg", "image/jpeg", user);

        Assert.Equal(HttpStatusCode.OK, upload.Status);
        Assert.True(upload.Data!.HasImage);
        Assert.Equal(ImageUrl(vehicle.Id), upload.Data.ImageUrl);

        var path = await StoredImagePathAsync(vehicle.Id);
        Assert.StartsWith($"vehicles/{vehicle.Id:N}/", path);
        Assert.EndsWith(".jpg", path);
        Assert.True(Factory.Images.Contains(path!));

        using var image = await GetImageAsync(vehicle.Id, user);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(jpg, await image.Content.ReadAsByteArrayAsync());
    }

    // 9 - PNG detected from content, not from the name / content type
    [Fact]
    public async Task S09b_UploadPng_DetectedFromContent()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);

        Assert.Equal(HttpStatusCode.OK, (await UploadImageAsync(vehicle.Id, PngBytes(), "photo.jpeg", "application/octet-stream", user)).Status);

        using var image = await GetImageAsync(vehicle.Id, user);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(".png", await StoredImagePathAsync(vehicle.Id));
    }

    // 9 - checked BEFORE upload: nothing reaches storage
    [Fact]
    public async Task S09c_FakeJpg_TextContent_Returns400_AndNothingUploaded()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);
        var before = Factory.Images.Count;

        var upload = await UploadImageAsync(vehicle.Id, Encoding.UTF8.GetBytes("this is not an image"), "car.jpg", "image/jpeg", user);

        Assert.Equal(HttpStatusCode.BadRequest, upload.Status);
        Assert.Equal(VehicleMessages.ImageInvalid, upload.Message);
        Assert.Equal(before, Factory.Images.Count);
        Assert.Null(await StoredImagePathAsync(vehicle.Id));
    }

    // 9
    [Fact]
    public async Task S09d_ImageOver5MB_Returns400_Exactly5MBAccepted()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);

        var tooBig = await UploadImageAsync(vehicle.Id, JpegBytes(5 * 1024 * 1024 + 1), "big.jpg", "image/jpeg", user);
        Assert.Equal(HttpStatusCode.BadRequest, tooBig.Status);
        Assert.Equal(VehicleMessages.ImageInvalid, tooBig.Message);

        Assert.Equal(HttpStatusCode.OK, (await UploadImageAsync(vehicle.Id, JpegBytes(5 * 1024 * 1024), "limit.jpg", "image/jpeg", user)).Status);
    }

    // 9
    [Fact]
    public async Task S09e_OtherUsersImage_Get_Upload_Delete_Returns404()
    {
        var owner = NewUser();
        var vehicle = await AddVehicleOkAsync(owner);
        Assert.Equal(HttpStatusCode.OK, (await UploadImageAsync(vehicle.Id, JpegBytes(), "car.jpg", "image/jpeg", owner)).Status);
        var stranger = NewUser();

        using var get = await GetImageAsync(vehicle.Id, stranger);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);

        var upload = await UploadImageAsync(vehicle.Id, JpegBytes(), "car.jpg", "image/jpeg", stranger);
        Assert.Equal(HttpStatusCode.NotFound, upload.Status);
        Assert.Equal(VehicleMessages.VehicleNotFound, upload.Message);

        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync<object>(ImageUrl(vehicle.Id), stranger)).Status);

        using var ownerGet = await GetImageAsync(vehicle.Id, owner);
        Assert.Equal(HttpStatusCode.OK, ownerGet.StatusCode);
    }

    [Fact]
    public async Task ReplaceImage_DeletesOldImageFromStorage()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);

        await UploadImageAsync(vehicle.Id, JpegBytes(), "a.jpg", "image/jpeg", user);
        var first = await StoredImagePathAsync(vehicle.Id);
        await UploadImageAsync(vehicle.Id, PngBytes(), "b.png", "image/png", user);
        var second = await StoredImagePathAsync(vehicle.Id);

        Assert.NotEqual(first, second);
        Assert.False(Factory.Images.Contains(first!));
        Assert.True(Factory.Images.Contains(second!));
    }

    [Fact]
    public async Task DeleteImage_ThenGetReturns404()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);
        await UploadImageAsync(vehicle.Id, JpegBytes(), "a.jpg", "image/jpeg", user);
        var path = await StoredImagePathAsync(vehicle.Id);

        var delete = await DeleteAsync<VehicleData>(ImageUrl(vehicle.Id), user);
        Assert.Equal(HttpStatusCode.OK, delete.Status);
        Assert.False(delete.Data!.HasImage);
        Assert.False(Factory.Images.Contains(path!));

        var get = await GetAsync<object>(ImageUrl(vehicle.Id), user);
        Assert.Equal(HttpStatusCode.NotFound, get.Status);
        Assert.Equal(VehicleMessages.ImageNotFound, get.Message);

        var again = await DeleteAsync<object>(ImageUrl(vehicle.Id), user);
        Assert.Equal(HttpStatusCode.NotFound, again.Status);
    }

    [Fact]
    public async Task RemoveVehicle_AlsoDeletesItsImage()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);
        await UploadImageAsync(vehicle.Id, JpegBytes(), "a.jpg", "image/jpeg", user);
        var path = await StoredImagePathAsync(vehicle.Id);

        Assert.Equal(HttpStatusCode.OK, (await RemoveAsync(vehicle.Id, user)).Status);

        Assert.False(Factory.Images.Contains(path!));
        Assert.Null(await StoredImagePathAsync(vehicle.Id));
    }

    [Fact]
    public async Task ImageMissingInStorage_Returns404_Not500()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);
        await UploadImageAsync(vehicle.Id, JpegBytes(), "a.jpg", "image/jpeg", user);
        Factory.Images.RemoveOutOfBand((await StoredImagePathAsync(vehicle.Id))!);

        var get = await GetAsync<object>(ImageUrl(vehicle.Id), user);

        Assert.Equal(HttpStatusCode.NotFound, get.Status);
        Assert.Equal(VehicleMessages.ImageNotFound, get.Message);
    }

    [Fact]
    public async Task StorageNotConfigured_ImageEndpoints500_CrudStillWorks()
    {
        var user = NewUser();
        var vehicle = await AddVehicleOkAsync(user);

        Factory.Images.IsConfigured = false;
        try
        {
            var upload = await UploadImageAsync(vehicle.Id, JpegBytes(), "a.jpg", "image/jpeg", user);
            Assert.Equal(HttpStatusCode.InternalServerError, upload.Status);
            Assert.Equal(VehicleMessages.ImageStorageNotConfigured, upload.Message);

            var get = await GetAsync<object>(ImageUrl(vehicle.Id), user);
            Assert.Equal(HttpStatusCode.InternalServerError, get.Status);
            Assert.Equal(VehicleMessages.ImageStorageNotConfigured, get.Message);

            Assert.Equal(HttpStatusCode.InternalServerError, (await DeleteAsync<object>(ImageUrl(vehicle.Id), user)).Status);

            // CRUD unaffected
            Assert.Equal(HttpStatusCode.Created, (await AddVehicleAsync(user, NewPlate())).Status);
            Assert.Equal(HttpStatusCode.OK, (await ListAsync(user)).Status);
            Assert.Equal(HttpStatusCode.OK, (await UpdateKeepingPlateAsync(vehicle, user, customName: "Vẫn sửa được")).Status);
            Assert.Equal(HttpStatusCode.OK, (await RemoveAsync(vehicle.Id, user)).Status);
        }
        finally
        {
            Factory.Images.IsConfigured = true;
        }
    }
}
