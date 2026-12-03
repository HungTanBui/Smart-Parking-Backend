using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Infrastructure.Identity;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Parking.Tests.Infrastructure;

public class IdentityStaffDirectoryTests
{
    private static AsyncUnaryCall<GetUserByIdResponse> Reply(GetUserByIdResponse response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    private static AsyncUnaryCall<GetUserByIdResponse> Fail(StatusCode code) =>
        new(Task.FromException<GetUserByIdResponse>(new RpcException(new Status(code, code.ToString()))),
            Task.FromResult(new Metadata()), () => new Status(code, code.ToString()), () => new Metadata(), () => { });

    private static Mock<IdentityGrpc.IdentityGrpcClient> ClientAnswering(Func<string, AsyncUnaryCall<GetUserByIdResponse>> answer)
    {
        var client = new Mock<IdentityGrpc.IdentityGrpcClient>();
        client.Setup(c => c.GetUserByIdAsync(It.IsAny<GetUserByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((GetUserByIdRequest r, Metadata _, DateTime? _, CancellationToken _) => answer(r.UserId));
        return client;
    }

    [Fact]
    public async Task FoundUsers_AreMapped_BlankPhoneBecomesNull_UnknownIdsAreSkipped()
    {
        var an = Guid.NewGuid();
        var binh = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        var client = ClientAnswering(id =>
            id == an.ToString() ? Reply(new GetUserByIdResponse { UserId = id, FullName = "Nguyễn An", PhoneNumber = "0900000002", IsActive = true })
            : id == binh.ToString() ? Reply(new GetUserByIdResponse { UserId = id, FullName = "Trần Bình", PhoneNumber = "", IsActive = false })
            : Fail(StatusCode.NotFound));

        var result = await new IdentityStaffDirectory(client.Object, NullLogger<IdentityStaffDirectory>.Instance)
            .GetByIdsAsync([an, binh, unknown, an], CancellationToken.None);

        result.Available.Should().BeTrue();
        result.Found.Keys.Should().BeEquivalentTo([an, binh]);
        result.Found[an].PhoneNumber.Should().Be("0900000002");
        result.Found[binh].PhoneNumber.Should().BeNull();
        result.Found[binh].IsActive.Should().BeFalse();
        client.Verify(c => c.GetUserByIdAsync(It.IsAny<GetUserByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task IdentityUnreachable_MarksTheResultUnavailable()
    {
        var client = ClientAnswering(_ => Fail(StatusCode.Unavailable));

        var result = await new IdentityStaffDirectory(client.Object, NullLogger<IdentityStaffDirectory>.Instance)
            .GetByIdsAsync([Guid.NewGuid()], CancellationToken.None);

        result.Available.Should().BeFalse();
        result.Found.Should().BeEmpty();
    }

    private static IdentityStaffDirectory Directory(Mock<IdentityGrpc.IdentityGrpcClient> client) =>
        new(client.Object, NullLogger<IdentityStaffDirectory>.Instance);

    [Fact]
    public async Task Find_ReturnsTheRole_NullForUnknown_AndThrowsUnavailableWhenIdentityIsDown()
    {
        var staff = Guid.NewGuid();
        var down = Guid.NewGuid();
        var client = ClientAnswering(id =>
            id == staff.ToString() ? Reply(new GetUserByIdResponse { UserId = id, FullName = "Staff 1", IsActive = true, Role = "Staff" })
            : id == down.ToString() ? Fail(StatusCode.Unavailable)
            : Fail(StatusCode.NotFound));

        (await Directory(client).FindAsync(staff, CancellationToken.None))!.Role.Should().Be("Staff");
        (await Directory(client).FindAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
        await Directory(client).Invoking(d => d.FindAsync(down, CancellationToken.None)).Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public async Task ListActiveStaff_MapsAndSortsByName_SkipsBadIds_AndThrowsUnavailableWhenIdentityIsDown()
    {
        var an = Guid.NewGuid();
        var binh = Guid.NewGuid();
        var response = new ListActiveStaffResponse();
        response.Staff.Add(new StaffSummary { UserId = binh.ToString(), FullName = "Trần Bình", PhoneNumber = "" });
        response.Staff.Add(new StaffSummary { UserId = "not-a-guid", FullName = "Lỗi" });
        response.Staff.Add(new StaffSummary { UserId = an.ToString(), FullName = "Nguyễn An", PhoneNumber = "0900000002" });
        var client = new Mock<IdentityGrpc.IdentityGrpcClient>();
        client.Setup(c => c.ListActiveStaffAsync(It.IsAny<ListActiveStaffRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<ListActiveStaffResponse>(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));

        var staff = await Directory(client).ListActiveStaffAsync(CancellationToken.None);

        staff.Select(s => s.UserId).Should().Equal(an, binh);
        staff[0].PhoneNumber.Should().Be("0900000002");
        staff[1].PhoneNumber.Should().BeNull();
        staff.Should().OnlyContain(s => s.IsActive && s.Role == "Staff");

        var downClient = new Mock<IdentityGrpc.IdentityGrpcClient>();
        downClient.Setup(c => c.ListActiveStaffAsync(It.IsAny<ListActiveStaffRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "down")));
        await Directory(downClient).Invoking(d => d.ListActiveStaffAsync(CancellationToken.None)).Should().ThrowAsync<ServiceUnavailableException>();
    }
}
