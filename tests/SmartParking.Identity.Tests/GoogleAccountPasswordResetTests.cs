using System.Net;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Tests.Infrastructure;

namespace SmartParking.Identity.Tests;

[Collection(IdentityApiCollection.Name)]
public class GoogleAccountPasswordResetTests : ApiTestBase
{
    public GoogleAccountPasswordResetTests(IdentityApiFactory factory) : base(factory) { }

    [Fact]
    public async Task GoogleOnlyAccount_ForgotAndResetPassword_ThenPasswordLoginAndChangePasswordWork()
    {
        var email = NewEmail("gforgot");
        var sub = NewSub();
        const string firstPassword = "FirstPass123!";
        const string changedPassword = "ChangedPass456@";

        // Account created by Google has no password
        var google = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Google Forgot User", null));
        Assert.Equal(HttpStatusCode.OK, google.Status);
        Assert.Null((await FindUserBySubAsync(sub))!.Password);

        // Forgot password -> OTP -> verify -> reset
        var forgot = await PostAsync<object>("/api/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.OK, forgot.Status);
        var code = await Factory.Email.WaitForResetCodeAsync(email);

        var verify = await PostAsync<object>("/api/auth/verify-reset-code", new { email, code });
        Assert.Equal(HttpStatusCode.OK, verify.Status);

        var reset = await PostAsync<object>("/api/auth/reset-password",
            new { email, code, newPassword = firstPassword, confirmPassword = firstPassword });
        Assert.Equal(HttpStatusCode.OK, reset.Status);

        var afterReset = await FindUserByEmailAsync(email);
        Assert.True(afterReset!.HasPassword);
        Assert.Equal(sub, afterReset.GoogleSubject);
        Assert.True(afterReset.IsEmailVerified);

        // The OTP is single-use
        var reuse = await PostAsync<object>("/api/auth/reset-password",
            new { email, code, newPassword = "Another123!", confirmPassword = "Another123!" });
        Assert.Equal(HttpStatusCode.BadRequest, reuse.Status);

        // Login with email + new password
        var login = await PasswordLoginAsync(email, firstPassword);
        Assert.Equal(HttpStatusCode.OK, login.Status);
        Assert.Equal(afterReset.UserId, login.Data!.User.UserId);

        // Change password now works (no more ChangePasswordNotSet)
        var change = await PostAsync<object>("/api/user/profile/change-password",
            new { oldPassword = firstPassword, newPassword = changedPassword }, login.Data.AccessToken);
        Assert.Equal(HttpStatusCode.OK, change.Status);
        Assert.NotEqual(AuthMessages.ChangePasswordNotSet, change.Message);

        // Old password rejected, new password accepted, Google login still linked to the same account
        var oldLogin = await PasswordLoginAsync(email, firstPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.Status);
        Assert.Equal(AuthMessages.InvalidCredentials, oldLogin.Message);

        var newLogin = await PasswordLoginAsync(email, changedPassword);
        Assert.Equal(HttpStatusCode.OK, newLogin.Status);

        var googleAgain = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Google Forgot User", null));
        Assert.Equal(HttpStatusCode.OK, googleAgain.Status);
        Assert.Equal(afterReset.UserId, googleAgain.Data!.User.UserId);
    }
}
