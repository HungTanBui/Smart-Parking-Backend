using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Payment.Tests.UnitTests.Auditing;

/// <summary>
/// Tests who <see cref="HttpAuditContext"/> reports as the actor for user requests and internal calls.
/// </summary>
public class HttpAuditContextTests
{
    /// <summary>
    /// Builds an audit context over a request with the given user.
    /// </summary>
    /// <param name="user">Signed-in user, or an anonymous principal for internal calls.</param>
    /// <returns>The audit context.</returns>
    private static HttpAuditContext ContextFor(ClaimsPrincipal user) =>
        new(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } });

    /// <summary>
    /// Builds a signed-in principal like the JWT bearer handler does.
    /// </summary>
    /// <param name="userId">User id claim.</param>
    /// <param name="role">Role claim.</param>
    /// <returns>The principal.</returns>
    private static ClaimsPrincipal SignedIn(Guid userId, string role) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role)], "Bearer"));

    /// <summary>
    /// An internal call without a user token reports the actor the handler named.
    /// </summary>
    [Fact]
    public void Internal_call_uses_the_named_actor()
    {
        var staff = Guid.NewGuid();
        var context = ContextFor(new ClaimsPrincipal(new ClaimsIdentity()));

        context.Use(staff, "Staff");

        context.ActorUserId.Should().Be(staff);
        context.ActorRole.Should().Be("Staff");
    }

    /// <summary>
    /// A signed-in user is never replaced by a named actor.
    /// </summary>
    [Fact]
    public void Signed_in_user_wins_over_a_named_actor()
    {
        var user = Guid.NewGuid();
        var context = ContextFor(SignedIn(user, "Manager"));

        context.Use(Guid.NewGuid(), "Staff");

        context.ActorUserId.Should().Be(user);
        context.ActorRole.Should().Be("Manager");
    }

    /// <summary>
    /// Without a user or a named actor the row stays attributed to the system; an empty id names nobody.
    /// </summary>
    [Fact]
    public void Without_user_or_named_actor_the_actor_is_null()
    {
        var context = ContextFor(new ClaimsPrincipal(new ClaimsIdentity()));

        context.Use(Guid.Empty, "Staff");

        context.ActorUserId.Should().BeNull();
        context.ActorRole.Should().BeNull();
    }

    /// <summary>
    /// The registered override and audit context are the same per-scope instance, so a named actor reaches the rows.
    /// </summary>
    [Fact]
    public void Registration_shares_one_instance_per_scope()
    {
        var services = new ServiceCollection();
        services.AddAuditTrail<PaymentDbContext>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var staff = Guid.NewGuid();

        scope.ServiceProvider.GetRequiredService<IAuditActorOverride>().Use(staff, null);

        scope.ServiceProvider.GetRequiredService<IAuditContext>().ActorUserId.Should().Be(staff);
    }
}
