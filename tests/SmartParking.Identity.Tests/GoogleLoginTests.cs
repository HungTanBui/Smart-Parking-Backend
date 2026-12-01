using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Tests.Infrastructure;

namespace SmartParking.Identity.Tests;

[Collection(IdentityApiCollection.Name)]
public class GoogleLoginTests : ApiTestBase
{
    public GoogleLoginTests(IdentityApiFactory factory) : base(factory) { }

    // 1
    [Fact]
    public async Task S01_FirstGoogleLogin_WithNewEmail_CreatesGoogleOnlyUser()
    {
        // Any domain is accepted for Google (not only gmail/outlook)
        var email = $"Google.New.{Guid.NewGuid():N}"[..24] + "@FPT.edu.vn";
        var sub = NewSub();

        var result = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Nguyen Google", "https://lh3.googleusercontent.com/a/avatar1"));

        Assert.Equal(HttpStatusCode.OK, result.Status);
        Assert.Equal(AuthMessages.LoginSuccess, result.Message);
        Assert.False(string.IsNullOrEmpty(result.Data!.AccessToken));
        Assert.False(string.IsNullOrEmpty(result.Data.RefreshToken));
        Assert.Equal("Bearer", result.Data.TokenType);
        Assert.Equal(Roles.User, result.Data.User.Role);
        Assert.Equal(email.ToLowerInvariant(), result.Data.User.Email);

        var user = await FindUserBySubAsync(sub);
        Assert.NotNull(user);
        Assert.Equal(result.Data.User.UserId, user!.UserId);
        Assert.Equal(email.ToLowerInvariant(), user.Email);
        Assert.Null(user.Password);
        Assert.False(user.HasPassword);
        Assert.Equal(Roles.UserId, user.RoleId);
        Assert.True(user.IsEmailVerified);
        Assert.True(user.Status);
        Assert.Equal("Nguyen Google", user.FullName);
        Assert.Equal("https://lh3.googleusercontent.com/a/avatar1", user.AvatarUrl);

        // The issued token is a working session
        var profile = await GetAsync<ProfileData>("/api/user/profile", result.Data.AccessToken);
        Assert.Equal(HttpStatusCode.OK, profile.Status);
        Assert.Equal("Nguyen Google", profile.Data!.FullName);
        Assert.Equal("https://lh3.googleusercontent.com/a/avatar1", profile.Data.AvatarUrl);
    }

    // 1 (variant) - FullName falls back to the part before @ when Google has no name
    [Fact]
    public async Task S01b_FirstGoogleLogin_WithoutName_UsesEmailLocalPart()
    {
        var email = NewEmail("noname");
        var sub = NewSub();

        var result = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "  ", null));

        Assert.Equal(HttpStatusCode.OK, result.Status);
        var user = await FindUserBySubAsync(sub);
        Assert.Equal(email.Split('@')[0], user!.FullName);
        Assert.Null(user.AvatarUrl);
    }

    // 2
    [Fact]
    public async Task S02_SecondGoogleLogin_WithSameSub_ReusesUser_EvenIfGoogleEmailChanged()
    {
        var email = NewEmail("same");
        var sub = NewSub();

        var first = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Same Sub User", null));
        var second = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Same Sub User", null));

        Assert.Equal(HttpStatusCode.OK, second.Status);
        Assert.Equal(first.Data!.User.UserId, second.Data!.User.UserId);
        Assert.Equal(1, await CountUsersAsync(email));

        // Identified by "sub", not email: a changed Google email still maps to the same account
        var changedEmail = NewEmail("changed");
        var third = await GoogleLoginAsync(new GoogleUserInfo(sub, changedEmail, true, "Same Sub User", null));
        Assert.Equal(HttpStatusCode.OK, third.Status);
        Assert.Equal(first.Data.User.UserId, third.Data!.User.UserId);
        Assert.Equal(0, await CountUsersAsync(changedEmail));
        Assert.Equal(1, await Factory.WithDbAsync(db => db.Users.CountAsync(u => u.GoogleSubject == sub)));
    }

    // 3
    [Fact]
    public async Task S03_EmailMatchesVerifiedPasswordUser_LinksAndKeepsPasswordNameAvatar()
    {
        var email = NewEmail("link");
        await RegisterAsync(email, "Ten Dang Ky Goc");

        // Give the account an avatar so we can check it is not overwritten
        var login = await PasswordLoginAsync(email);
        var patch = await PatchAsync<ProfileData>("/api/user/profile",
            new { fullName = (string?)null, phoneNumber = (string?)null, avatarUrl = "https://lh3.googleusercontent.com/a/my-own-avatar" },
            login.Data!.AccessToken);
        Assert.Equal(HttpStatusCode.OK, patch.Status);

        var before = await FindUserByEmailAsync(email);
        var sub = NewSub();

        var google = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Ten Tu Google", "https://lh3.googleusercontent.com/a/other"));

        Assert.Equal(HttpStatusCode.OK, google.Status);
        Assert.Equal(before!.UserId, google.Data!.User.UserId);

        var after = await FindUserByEmailAsync(email);
        Assert.Equal(sub, after!.GoogleSubject);
        Assert.Equal(before.Password, after.Password);
        Assert.Equal("Ten Dang Ky Goc", after.FullName);
        Assert.Equal("https://lh3.googleusercontent.com/a/my-own-avatar", after.AvatarUrl);
        Assert.Equal(1, await CountUsersAsync(email));

        // Both sign-in methods keep working
        var passwordAgain = await PasswordLoginAsync(email);
        Assert.Equal(HttpStatusCode.OK, passwordAgain.Status);
        var googleAgain = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Ten Tu Google", null));
        Assert.Equal(before.UserId, googleAgain.Data!.User.UserId);
    }

    // 4
    [Fact]
    public async Task S04_EmailMatchesUnverifiedUser_LinksAndMarksEmailVerified()
    {
        var email = NewEmail("unver");
        await RegisterAsync(email, "Chua Xac Thuc", verify: false);

        var before = await FindUserByEmailAsync(email);
        Assert.False(before!.IsEmailVerified);

        var sub = NewSub();
        var google = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Google Name", "https://lh3.googleusercontent.com/a/pic"));

        Assert.Equal(HttpStatusCode.OK, google.Status);
        var after = await FindUserByEmailAsync(email);
        Assert.True(after!.IsEmailVerified);
        Assert.Equal(sub, after.GoogleSubject);
        Assert.Equal(before.Password, after.Password);
        Assert.Equal("Chua Xac Thuc", after.FullName);
        // Avatar was empty, so it is filled from Google
        Assert.Equal("https://lh3.googleusercontent.com/a/pic", after.AvatarUrl);

        // Password login now works too (email is verified)
        Assert.Equal(HttpStatusCode.OK, (await PasswordLoginAsync(email)).Status);
    }

    // 5
    [Fact]
    public async Task S05_EmailWithDifferentCase_LinksToSameUser()
    {
        var email = NewEmail("case");
        await RegisterAsync(email);
        var before = await FindUserByEmailAsync(email);

        var sub = NewSub();
        var google = await GoogleLoginAsync(new GoogleUserInfo(sub, "  " + email.ToUpperInvariant() + " ", true, "Case User", null));

        Assert.Equal(HttpStatusCode.OK, google.Status);
        Assert.Equal(before!.UserId, google.Data!.User.UserId);
        Assert.Equal(sub, (await FindUserByEmailAsync(email))!.GoogleSubject);
        Assert.Equal(1, await Factory.WithDbAsync(db => db.Users.CountAsync(u => u.Email.ToLower() == email)));
    }

    // 6
    [Fact]
    public async Task S06_DeactivatedUser_IsRejected_AndNotLinked()
    {
        var email = NewEmail("locked");
        await RegisterAsync(email);
        await Factory.WithDbAsync(async db =>
        {
            var u = await db.Users.FirstAsync(x => x.Email == email);
            u.Deactivate();
            await db.SaveChangesAsync();
        });

        var google = await GoogleLoginAsync(new GoogleUserInfo(NewSub(), email, true, "Locked", null));

        Assert.Equal(HttpStatusCode.Forbidden, google.Status);
        Assert.Equal(AuthMessages.AccountDeactivated, google.Message);
        Assert.Null(google.Data);
        Assert.Null((await FindUserByEmailAsync(email))!.GoogleSubject);
    }

    // 6 (variant) - account locked after it was already linked
    [Fact]
    public async Task S06b_DeactivatedGoogleLinkedUser_IsRejected()
    {
        var email = NewEmail("locked2");
        var sub = NewSub();
        Assert.Equal(HttpStatusCode.OK, (await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Locked Two", null))).Status);

        await Factory.WithDbAsync(async db =>
        {
            var u = await db.Users.FirstAsync(x => x.GoogleSubject == sub);
            u.Deactivate();
            await db.SaveChangesAsync();
        });

        var again = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Locked Two", null));
        Assert.Equal(HttpStatusCode.Forbidden, again.Status);
        Assert.Equal(AuthMessages.AccountDeactivated, again.Message);
    }

    // 7
    [Fact]
    public async Task S07_GoogleEmailNotVerified_IsRejected_AndNoUserCreated()
    {
        var email = NewEmail("notver");
        var sub = NewSub();

        var result = await GoogleLoginAsync(new GoogleUserInfo(sub, email, false, "Not Verified", null));

        Assert.Equal(HttpStatusCode.BadRequest, result.Status);
        Assert.Equal(AuthMessages.GoogleEmailNotVerified, result.Message);
        Assert.Null(await FindUserBySubAsync(sub));
        Assert.Equal(0, await CountUsersAsync(email));
    }

    // 8
    [Fact]
    public async Task S08a_EmptyIdToken_Returns400Validation()
    {
        var result = await GoogleLoginAsync("");

        Assert.Equal(HttpStatusCode.BadRequest, result.Status);
        Assert.NotNull(result.Errors);
        Assert.Contains(AuthMessages.GoogleIdTokenRequired, result.Errors!["idToken"]);
    }

    // 8
    [Fact]
    public async Task S08b_InvalidIdToken_Returns401_Not500()
    {
        var result = await GoogleLoginAsync("this-is-not-a-google-token");

        Assert.Equal(HttpStatusCode.Unauthorized, result.Status);
        Assert.Equal(AuthMessages.GoogleTokenInvalid, result.Message);
    }

    // 10
    [Fact]
    public async Task S10_GoogleOnlyAccount_PasswordLogin_ReturnsGenericInvalidCredentials()
    {
        var email = NewEmail("nopwd");
        Assert.Equal(HttpStatusCode.OK, (await GoogleLoginAsync(new GoogleUserInfo(NewSub(), email, true, "No Password", null))).Status);

        var result = await PasswordLoginAsync(email, "Whatever123!");

        // Same answer as a wrong password, so the response does not reveal that the email has an account.
        Assert.Equal(HttpStatusCode.Unauthorized, result.Status);
        Assert.Equal(AuthMessages.InvalidCredentials, result.Message);
    }

    // 11
    [Fact]
    public async Task S11_GoogleOnlyAccount_ChangePasswordRejected_ThenForgotResetEnablesPasswordLogin()
    {
        var email = NewEmail("reset");
        var sub = NewSub();
        var google = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Reset Flow", null));
        Assert.Equal(HttpStatusCode.OK, google.Status);

        var change = await PostAsync<object>("/api/user/profile/change-password",
            new { oldPassword = "Anything123!", newPassword = "NewPass123!" }, google.Data!.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, change.Status);
        Assert.Equal(AuthMessages.ChangePasswordNotSet, change.Message);

        var forgot = await PostAsync<object>("/api/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.OK, forgot.Status);
        var code = await Factory.Email.WaitForResetCodeAsync(email);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync<object>("/api/auth/verify-reset-code", new { email, code })).Status);
        var reset = await PostAsync<object>("/api/auth/reset-password",
            new { email, code, newPassword = "FirstPass123!", confirmPassword = "FirstPass123!" });
        Assert.Equal(HttpStatusCode.OK, reset.Status);

        var user = await FindUserByEmailAsync(email);
        Assert.True(user!.HasPassword);
        Assert.Equal(sub, user.GoogleSubject);

        Assert.Equal(HttpStatusCode.OK, (await PasswordLoginAsync(email, "FirstPass123!")).Status);
        Assert.Equal(HttpStatusCode.OK, (await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Reset Flow", null))).Status);
    }

    /// <summary>
    /// Verifies that after a Google-linked user is soft-deleted, the same Google subject can sign in
    /// again and provision a fresh account without colliding with the soft-deleted user's unique index.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task S12_SoftDeletedGoogleUser_CanRegisterAgainWithSameGoogleSubject()
    {
        var email = NewEmail("softdel");
        var sub = NewSub();

        var first = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Original User", null));
        Assert.Equal(HttpStatusCode.OK, first.Status);
        var originalId = first.Data!.User.UserId;

        await Factory.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.UserId == originalId);
            user.SoftDelete();
            return await db.SaveChangesAsync();
        });

        var second = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "New User", null));
        Assert.Equal(HttpStatusCode.OK, second.Status);
        Assert.NotEqual(originalId, second.Data!.User.UserId);
        Assert.Equal(1, await Factory.WithDbAsync(db => db.Users.IgnoreQueryFilters().CountAsync(u => u.GoogleSubject == sub)));
    }
}
