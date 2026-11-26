using FluentValidation;
using MediatR;
using SmartParking.Notification.Application.Common.Behaviors;

namespace SmartParking.Notification.Tests.Application;

public class ValidationBehaviorEdgeCaseTests
{
    private sealed record Request(string Name) : IRequest<string>;

    /// <summary>Checks validation fails before delegation and forwards the original token for valid requests.</summary>
    /// <param name="hasValidator">Whether a validator is registered.</param>
    /// <param name="name">The input name.</param>
    /// <returns>The pipeline assertion task.</returns>
    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "valid")]
    [InlineData(true, "")]
    public async Task Handle_ValidationOutcome_RejectsInvalidOrInvokesNext(bool hasValidator, string name)
    {
        var validator = new InlineValidator<Request>(); validator.RuleFor(r => r.Name).NotEmpty();
        var behavior = new ValidationBehavior<Request, string>(hasValidator ? [validator] : []);
        using var cts = new CancellationTokenSource(); var next = new Mock<RequestHandlerDelegate<string>>();
        next.Setup(n => n(cts.Token)).ReturnsAsync("response");
        var act = () => behavior.Handle(new(name), next.Object, cts.Token);
        if (hasValidator && name.Length == 0) { (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().Contain(e => e.PropertyName == "Name"); next.Verify(n => n(It.IsAny<CancellationToken>()), Times.Never); }
        else { (await act()).Should().Be("response"); next.Verify(n => n(cts.Token), Times.Once); }
    }
}
