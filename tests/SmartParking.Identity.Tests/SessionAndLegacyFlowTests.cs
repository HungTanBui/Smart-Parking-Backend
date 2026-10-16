using System.Net;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Tests.Infrastructure;

namespace SmartParking.Identity.Tests;

[Collection(IdentityApiCollection.Name)]
public class SessionAndLegacyFlowTests : ApiTestBase
{
    public SessionAndLegacyFlowTests(IdentityApiFactory factory) : base(factory) { }

    // 12
    [Fact]
    public async Task S12_SingleSession_SecondGoogleLogin_TerminatesOldAccessToken()
    {
        var email = NewEmail("session");
        var sub = NewSub();

        var first = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Session User", null));
        var second = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Session User", null));

        var oldProfile = await GetAsync<ProfileData>("/api/user/profile", first.Data!.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, oldProfile.Status);
        Assert.Equal(ErrorCodes.SessionTerminated, oldProfile.ErrorCode);

        var newProfile = await GetAsync<ProfileData>("/api/user/profile", second.Data!.AccessToken);
        Assert.Equal(HttpStatusCode.OK, newProfile.Status);

        // When Redis is available the single session lives in Redis (db 15 for tests)
        var redis = Factory.RedisDb();
        if (redis != null)
        {
            Assert.True(await redis.KeyExistsAsync($"session:user:{second.Data.User.UserId}"));
        }
    }

    // 12 (variant) - password login and Google login share the same single session
    [Fact]
    public async Task S12b_SingleSession_IsSharedBetweenPasswordAndGoogleLogin()
    {
        var email = NewEmail("mixed");
        await RegisterAsync(email);
        var passwordLogin = await PasswordLoginAsync(email);

        var googleLogin = await GoogleLoginAsync(new GoogleUserInfo(NewSub(), email, true, "Mixed", null));
        Assert.Equal(HttpStatusCode.OK, googleLogin.Status);

        var old = await GetAsync<ProfileData>("/api/user/profile", passwordLogin.Data!.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, old.Status);
        Assert.Equal(ErrorCodes.SessionTerminated, old.ErrorCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync<ProfileData>("/api/user/profile", googleLogin.Data!.AccessToken)).Status);
    }

    // 13
    [Fact]
    public async Task S13_RefreshToken_Rotates_AndOldRefreshTokenIsRejected()
    {
        var email = NewEmail("refresh");
        var login = await GoogleLoginAsync(new GoogleUserInfo(NewSub(), email, true, "Refresh User", null));
        Assert.Equal(HttpStatusCode.OK, login.Status);

        var refreshed = await PostAsync<LoginData>("/api/auth/refresh-token", new { refreshToken = login.Data!.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshed.Status);
        Assert.NotEqual(login.Data.RefreshToken, refreshed.Data!.RefreshToken);
        Assert.NotEqual(login.Data.AccessToken, refreshed.Data.AccessToken);
        Assert.Equal(login.Data.User.UserId, refreshed.Data.User.UserId);
        Assert.Equal(86400, refreshed.Data.ExpiresIn);

        var reused = await PostAsync<LoginData>("/api/auth/refresh-token", new { refreshToken = login.Data.RefreshToken });
        Assert.Equal(HttpStatusCode.BadRequest, reused.Status);
        Assert.Null(reused.Data);

        Assert.Equal(HttpStatusCode.OK, (await GetAsync<ProfileData>("/api/user/profile", refreshed.Data.AccessToken)).Status);
        Assert.Equal(ErrorCodes.SessionTerminated, (await GetAsync<ProfileData>("/api/user/profile", login.Data.AccessToken)).ErrorCode);
    }

    // 14
    [Fact]
    public async Task S14_LegacyPasswordFlow_RegisterVerifyLoginProfile_StillWorks()
    {
        var email = NewEmail("legacy");

        var register = await PostAsync<object>("/api/auth/register", new
        {
            email,
            fullName = "Legacy Flow User",
            password = DefaultPassword,
            confirmPassword = DefaultPassword
        });
        Assert.Equal(HttpStatusCode.Created, register.Status);
        var code = await Factory.Email.WaitForVerificationCodeAsync(email);

        // Not verified yet -> 403
        var early = await PasswordLoginAsync(email);
        Assert.Equal(HttpStatusCode.Forbidden, early.Status);
        Assert.Equal(AuthMessages.EmailNotVerified, early.Message);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync<object>("/api/auth/verify-email", new { email, code })).Status);

        var wrong = await PasswordLoginAsync(email, "WrongPass123!");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.Status);
        Assert.Equal(AuthMessages.InvalidCredentials, wrong.Message);

        var login = await PasswordLoginAsync(email);
        Assert.Equal(HttpStatusCode.OK, login.Status);
        Assert.Equal("User", login.Data!.User.Role);
        var token = login.Data.AccessToken;

        var profile = await GetAsync<ProfileData>("/api/user/profile", token);
        Assert.Equal(HttpStatusCode.OK, profile.Status);
        Assert.Equal("Legacy Flow User", profile.Data!.FullName);

        var updated = await PatchAsync<ProfileData>("/api/user/profile",
            new { fullName = "Legacy Renamed", phoneNumber = "0901234567", avatarUrl = (string?)null }, token);
        Assert.Equal(HttpStatusCode.OK, updated.Status);

        var after = await GetAsync<ProfileData>("/api/user/profile", token);
        Assert.Equal("Legacy Renamed", after.Data!.FullName);
        Assert.Equal("0901234567", after.Data.PhoneNumber);

        var dbUser = await FindUserByEmailAsync(email);
        Assert.True(dbUser!.HasPassword);
        Assert.Null(dbUser.GoogleSubject);

        // Logout ends the session
        Assert.Equal(HttpStatusCode.OK, (await PostAsync<object>("/api/auth/logout", new { }, token)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync<ProfileData>("/api/user/profile", token)).Status);
    }

    // 14 (variant) - register validation for unsupported domains is unchanged
    [Fact]
    public async Task S14b_Register_WithUnsupportedDomain_StillRejected()
    {
        var result = await PostAsync<object>("/api/auth/register", new
        {
            email = $"user{Guid.NewGuid():N}"[..12] + "@yahoo.com",
            fullName = "Yahoo Domain User",
            password = DefaultPassword,
            confirmPassword = DefaultPassword
        });

        Assert.Equal(HttpStatusCode.BadRequest, result.Status);
        Assert.Contains(AuthMessages.EmailDomainNotSupported, result.Errors!["email"]);
    }
}
