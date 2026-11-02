using System.Net;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Tests.Infrastructure;

namespace SmartParking.Identity.Tests;

/// <summary>
/// End-to-end checks that users receive Vietnamese messages and that status codes did not depend on the old English text.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public class MessageLanguageApiTests : ApiTestBase
{
    public MessageLanguageApiTests(IdentityApiFactory factory) : base(factory) { }

    // The middleware used to pick 409 by matching "already in use"; the status must survive the translation.
    [Fact]
    public async Task Register_WithEmailAlreadyInUse_Returns400WithVietnameseMessage()
    {
        var email = NewEmail("dup");
        await RegisterAsync(email);

        var again = await PostAsync<object>("/api/auth/register", new
        {
            email,
            fullName = "Nguyen Van Trung",
            password = DefaultPassword,
            confirmPassword = DefaultPassword
        });

        // The team uses 400 for conflicts; errorCode names the case
        Assert.Equal(HttpStatusCode.BadRequest, again.Status);
        Assert.Equal(ErrorCodes.EmailAlreadyInUse, again.ErrorCode);
        Assert.Equal(AuthMessages.EmailAlreadyInUse, again.Message);
    }

    [Fact]
    public async Task Login_WithWrongPassword_KeepsStatusAndCode_WithVietnameseMessage()
    {
        var result = await PasswordLoginAsync(NewEmail("aghost"), "Wrong123!");

        Assert.Equal(HttpStatusCode.Unauthorized, result.Status);
        Assert.Equal(ErrorCodes.InvalidCredentials, result.ErrorCode);
        Assert.Equal(AuthMessages.InvalidCredentials, result.Message);
    }

    [Fact]
    public async Task UnverifiedLogin_KeepsForbiddenStatus_WithVietnameseMessage()
    {
        var email = NewEmail("unverified");
        await RegisterAsync(email, verify: false);

        var result = await PasswordLoginAsync(email);

        Assert.Equal(HttpStatusCode.Forbidden, result.Status);
        Assert.Equal(AuthMessages.EmailNotVerified, result.Message);
    }

    // Missing fields fail in model binding, where the framework text would otherwise be English.
    [Fact]
    public async Task MissingFields_ReturnVietnameseValidationMessages()
    {
        var result = await PostAsync<object>("/api/auth/login", new { });

        Assert.Equal(HttpStatusCode.BadRequest, result.Status);
        Assert.Equal(CommonMessages.ValidationFailed, result.Message);
        Assert.All(result.Errors!.Values.SelectMany(v => v), m => Assert.Equal(CommonMessages.InvalidInputValue, m));
    }

    [Fact]
    public async Task NoToken_Returns401WithVietnameseMessage()
    {
        var result = await GetAsync<object>("/api/user/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, result.Status);
        Assert.Equal(AuthMessages.UnauthorizedAccess, result.Message);
    }

    [Fact]
    public async Task SuccessfulLogin_ReturnsVietnameseMessage()
    {
        var email = NewEmail("aok");
        await RegisterAsync(email);

        var login = await PasswordLoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, login.Status);
        Assert.Equal(AuthMessages.LoginSuccess, login.Message);
    }
}
