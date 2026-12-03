using Grpc.Core;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.API.Grpc;
using SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;
using SmartParking.Identity.Application.Features.Users.Queries.GetUserBasicInfo;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Identity.Tests.UnitTests.API;

public class IdentityGrpcServiceTests
{
    /// <summary>Bare call context; the service only reads the cancellation token.</summary>
    private sealed class FakeCallContext : ServerCallContext
    {
        protected override string MethodCore => "/identity.IdentityGrpc/GetUserById";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "ipv4:127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => new();
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotSupportedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }

    private static IdentityGrpcService CreateService(Mock<ISender> sender) => new(sender.Object, NullLogger<IdentityGrpcService>.Instance);

    [Fact]
    public async Task GetUserById_ReturnsNamePhoneAndEmail()
    {
        var id = Guid.NewGuid();
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.Is<GetUserBasicInfoQuery>(q => q.UserId == id), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserBasicInfo(id, "Staff 1", "0900000002", true, Roles.Staff, "staff@gmail.com"));

        var response = await CreateService(sender).GetUserById(new GetUserByIdRequest { UserId = id.ToString() }, new FakeCallContext());

        response.UserId.Should().Be(id.ToString());
        response.FullName.Should().Be("Staff 1");
        response.PhoneNumber.Should().Be("0900000002");
        response.IsActive.Should().BeTrue();
        response.Role.Should().Be(Roles.Staff);
        response.Email.Should().Be("staff@gmail.com");
    }

    [Fact]
    public async Task ListActiveStaff_SkipsLockedAccounts_AndNeverSendsEmail()
    {
        var active = User.CreateByAdmin("staff@gmail.com", "hash", "Staff 1", null, Roles.StaffId);
        var second = User.CreateByAdmin("staff2@gmail.com", "hash", "An Staff", "0900000003", Roles.StaffId);
        var locked = User.CreateByAdmin("locked@gmail.com", "hash", "Staff Locked", "0900000009", Roles.StaffId, isActive: false);
        var manager = User.CreateByAdmin("manager@gmail.com", "hash", "Chủ bãi", null, Roles.ManagerId);
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<User> { active, locked, manager, second });
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<ListActiveStaffQuery>(), It.IsAny<CancellationToken>()))
            .Returns((ListActiveStaffQuery q, CancellationToken ct) => new ListActiveStaffHandler(repo.Object).Handle(q, ct));

        var response = await CreateService(sender).ListActiveStaff(new ListActiveStaffRequest(), new FakeCallContext());

        response.Staff.Select(s => s.FullName).Should().Equal("An Staff", "Staff 1");
        response.Staff[1].UserId.Should().Be(active.UserId.ToString());
        response.Staff[1].PhoneNumber.Should().BeEmpty();
        response.ToString().Should().NotContain("@");
        sender.Verify(s => s.Send(It.IsAny<GetStaffUsersQuery>(), It.IsAny<CancellationToken>()), Times.Never,
            "the admin staff list calls Parking back; Parking is the caller here");
    }

    [Fact]
    public async Task GetUserById_UnknownUser_IsNotFound()
    {
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<GetUserBasicInfoQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync((UserBasicInfo?)null);

        var act = () => CreateService(sender).GetUserById(new GetUserByIdRequest { UserId = Guid.NewGuid().ToString() }, new FakeCallContext());

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.NotFound);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task GetUserById_BadId_IsInvalidArgument_WithoutQuerying(string userId)
    {
        var sender = new Mock<ISender>();

        var act = () => CreateService(sender).GetUserById(new GetUserByIdRequest { UserId = userId }, new FakeCallContext());

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
        sender.Verify(s => s.Send(It.IsAny<GetUserBasicInfoQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ValidateToken_IsNotOffered()
    {
        var act = () => CreateService(new Mock<ISender>()).ValidateToken(new ValidateTokenRequest { Token = "x" }, new FakeCallContext());

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.Unimplemented);
    }

    [Fact]
    public async Task GetUserBasicInfoHandler_MapsTheUser_OrReturnsNull()
    {
        var user = User.Create("staff@gmail.com", "hash", "Staff 1", "0900000002", Roles.StaffId);
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var handler = new GetUserBasicInfoHandler(repo.Object);

        var found = await handler.Handle(new GetUserBasicInfoQuery(user.UserId), CancellationToken.None);
        var missing = await handler.Handle(new GetUserBasicInfoQuery(Guid.NewGuid()), CancellationToken.None);

        found.Should().Be(new UserBasicInfo(user.UserId, "Staff 1", "0900000002", user.Status, Roles.Staff, "staff@gmail.com", user.CreatedAt, user.AvatarUrl));
        missing.Should().BeNull();
    }

    [Theory]
    [InlineData(Roles.AdminId, Roles.Admin)]
    [InlineData(Roles.ManagerId, Roles.Manager)]
    [InlineData(Roles.UserId, Roles.User)]
    public async Task GetUserBasicInfoHandler_ReportsTheRole(int roleId, string roleName)
    {
        var user = User.Create("someone@gmail.com", "hash", "Someone", null, roleId);
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var found = await new GetUserBasicInfoHandler(repo.Object).Handle(new GetUserBasicInfoQuery(user.UserId), CancellationToken.None);

        found!.Role.Should().Be(roleName);
    }
}
