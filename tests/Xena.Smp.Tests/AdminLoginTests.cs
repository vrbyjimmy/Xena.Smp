using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Tests;

/// <summary>The logins of the administration: password, two-factor code, lockout, cookies on several nodes.</summary>
[TestClass]
public sealed class AdminLoginTests : ManagementApiTestBase
{
    // the tests make many logins; the limit has a test of its own
    internal override Dictionary<string, string?>? HostSettings => new() { ["Smp:Administration:LoginAttemptsPerMinute"] = "0" };

    [TestMethod]
    public async Task Login_GivesTheUser_AndASafeCookie_AndLogoutEndsIt()
    {
        var browser = Browser();
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        var session = await browser.LoginAsync(AdminName);
        Assert.IsFalse((bool)session["twoFactorRequired"]!);
        Assert.AreEqual(AdminId, (string?)session["user"]!["id"]);
        Assert.IsTrue((bool)session["user"]!["isAdministrator"]!);
        var cookie = browser.SetCookies.Single();
        foreach (var part in new[] { "__Secure-xena-smp=", "secure", "httponly", "samesite=strict", "path=/" })
        {
            StringAssert.Contains(cookie, part);
        }

        Assert.IsFalse(cookie.Contains("expires", StringComparison.OrdinalIgnoreCase), "ends with the browser");
        using (var response = await browser.SendAsync(HttpMethod.Get, "/api/session"))
        {
            await AssertStatusAsync(HttpStatusCode.OK, response);
            Assert.IsTrue(response.Headers.CacheControl!.NoStore);
        }

        var copy = Browser();
        copy.Use(browser.LoginCookie!);
        await copy.GetAsync("/api/session");
        await browser.CallAsync(HttpMethod.Delete, "/api/session", expected: HttpStatusCode.NoContent);
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        await copy.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        Assert.AreEqual("1 true", (await Db.QueryAsync($"SELECT logincount || ' ' || (lastlogindt IS NOT NULL) FROM smp_secuser WHERE id = '{AdminId}'")).Single());
        var audit = await Db.QueryAsync("SELECT userid || ' ' || action FROM smp_audit WHERE actiontype = 'execute' ORDER BY id");
        CollectionAssert.AreEqual(new[] { $$"""{{AdminId}} {"login-user":["{{AdminId}}","{{AdminName}}"]}""", $$"""{{AdminId}} {"logout":["{{AdminId}}"]}""" }, audit);
    }

    [TestMethod]
    public async Task Login_Failed_TellsNothing()
    {
        await CreateUserAsync(Host, "disabled@example.org", change: u => u.Disabled = true);
        var browser = Browser();
        var wrong = await browser.LoginAsync(AdminName, "wrong", HttpStatusCode.Unauthorized);
        var unknown = await browser.LoginAsync("nobody", "wrong", HttpStatusCode.Unauthorized);
        var disabled = await browser.LoginAsync("disabled@example.org", "wrong", HttpStatusCode.Unauthorized);
        Assert.AreEqual(wrong.ToJsonString(), unknown.ToJsonString());
        Assert.AreEqual(wrong.ToJsonString(), disabled.ToJsonString());
        Assert.IsNull(browser.LoginCookie);

        // who knows the password may know more
        await browser.RefusedAsync(HttpStatusCode.Forbidden, "UserDisabled", HttpMethod.Post, "/api/session", new { userName = "disabled@example.org", password = Password });

        // a user without the role of the administration
        await browser.RefusedAsync(HttpStatusCode.Forbidden, "NoAccess", HttpMethod.Post, "/api/session", new { userName = UserName, password = Password });
        Assert.IsNull(browser.LoginCookie);
    }

    [TestMethod]
    public async Task Login_Failed_TakesAsLongForUnknownUsers()
    {
        foreach (var name in new[] { AdminName, "nobody" })
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            await Browser().LoginAsync(name, "wrong", HttpStatusCode.Unauthorized);
            Assert.IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(490), System.Diagnostics.Stopwatch.GetElapsedTime(start), name);
        }
    }

    [TestMethod]
    public async Task Login_EndsAfterTheLongestSession_AlsoWhenItIsUsed()
    {
        var clock = new TestClock();
        var host = await StartAsync(new() { ["Smp:Administration:LongestSession"] = "02:00:00", ["Smp:Administration:LoginAttemptsPerMinute"] = "0" }, services: s => s.AddSingleton<TimeProvider>(clock));
        var browser = Browser(host);
        await browser.LoginAsync(AdminName);
        for (var i = 0; i < 2; i++)
        {
            clock.Now += TimeSpan.FromMinutes(50);
            await browser.GetAsync("/api/session");
        }

        // a change of the login does not make it last longer
        await browser.CallAsync(HttpMethod.Put, "/api/account/password", new { currentPassword = Password, newPassword = "Other-Pass2" }, HttpStatusCode.NoContent);
        clock.Now += TimeSpan.FromMinutes(15);
        await browser.GetAsync("/api/session");
        clock.Now += TimeSpan.FromMinutes(6);
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
    }

    [TestMethod]
    public async Task Login_EndsWhenItWasNotUsedForTheTimeout()
    {
        var clock = new TestClock();
        var host = await StartAsync(new() { ["Smp:Administration:LoginAttemptsPerMinute"] = "0" }, services: s => s.AddSingleton<TimeProvider>(clock));
        var browser = Browser(host);
        await browser.LoginAsync(AdminName);
        clock.Now += TimeSpan.FromMinutes(20);
        await browser.GetAsync("/api/session");
        clock.Now += TimeSpan.FromMinutes(55);
        await browser.GetAsync("/api/session");
        Assert.HasCount(1, browser.SetCookies);

        // other calls neither extend a login nor write a cookie, also not when they are refused
        clock.Now += TimeSpan.FromMinutes(40);
        await browser.GetAsync("/api/settings");
        Assert.IsEmpty(browser.SetCookies);
        clock.Now += TimeSpan.FromMinutes(21);
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/settings");
        Assert.IsEmpty(browser.SetCookies);
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
    }

    [TestMethod]
    public async Task OldPassword_IsNoUse_WhenItIsReplacedDuringTheCheck()
    {
        var hasher = new PausingHasher();
        var host = await StartAsync(new() { ["Smp:Administration:LoginAttemptsPerMinute"] = "0" }, services: s => s.AddSingleton<IPasswordHasher<SmpUser>>(hasher));
        var browser = Browser(host);
        await browser.LoginAsync(AdminName);
        hasher.AfterCheck = () => ResetPasswordAsync("Other-Pass2");
        await Browser(host).LoginAsync(AdminName, expected: HttpStatusCode.Unauthorized);

        await browser.LoginAsync(AdminName, "Other-Pass2");
        hasher.AfterCheck = () => ResetPasswordAsync(Password);
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Post, "/api/account/two-factor", new { currentPassword = "Other-Pass2" });

        Task ResetPasswordAsync(string password) => WithUserAsync(AdminId, async (users, user) => await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), password));
    }

    [TestMethod]
    public async Task Login_ErrorDetails_AreAnOption()
    {
        var host = await StartAsync(new() { ["Smp:Administration:LoginErrorDetails"] = "true" });
        StringAssert.Contains((await Browser(host).LoginAsync("nobody", "x", HttpStatusCode.Unauthorized)).ToJsonString(), "does not exist");
    }

    [TestMethod]
    public async Task Login_FiveWrongPasswords_LockTheUserOut()
    {
        var browser = Browser();
        var other = Browser();
        await other.LoginAsync(AdminName);
        for (var i = 0; i < 5; i++)
        {
            await browser.LoginAsync(AdminName, "wrong", HttpStatusCode.Unauthorized);
        }

        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "LoginFailed", HttpMethod.Post, "/api/session", new { userName = AdminName, password = Password });

        // whoever guesses passwords can not throw a user out
        await other.GetAsync("/api/session");
        await WithUserAsync(AdminId, (users, user) => users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddSeconds(-1)));
        await browser.LoginAsync(AdminName);
    }

    [TestMethod]
    public async Task Login_RightPasswordAfterWrongOnes_StartsTheCountAgain()
    {
        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 4; i++)
            {
                await Browser().LoginAsync(AdminName, "wrong", HttpStatusCode.Unauthorized);
            }

            await Browser().LoginAsync(AdminName);
        }
    }

    [TestMethod]
    public async Task Login_ManyAtOnce_AllSucceed()
    {
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Browser().LoginAsync(AdminName)));
        Assert.AreNotEqual("0", (await Db.QueryAsync($"SELECT logincount FROM smp_secuser WHERE id = '{AdminId}'")).Single());
    }

    [TestMethod]
    public async Task Login_OldPasswordHash_IsRenewed()
    {
        // "password" as an old phoss-SMP stored it
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA512.HashData("password"u8));
        await Db.ExecuteAsync($"UPDATE smp_secuser SET pwalgo = 'SHA-512', pwsalt = '', pwhash = '{hash}', attrs = NULL WHERE id = '{AdminId}'");
        var browser = Browser();
        await browser.LoginAsync(AdminName, "password");
        await browser.GetAsync("/api/session");
        Assert.AreEqual(SmpPasswordHasher.DefaultAlgorithm, (await Db.QueryAsync($"SELECT pwalgo FROM smp_secuser WHERE id = '{AdminId}'")).Single());
    }

    [TestMethod]
    public async Task Cookie_IsValidOnEveryNode_AndEndsOnAllOfThemWithTheAccess()
    {
        var second = await StartAsync();
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        var elsewhere = Browser(second);
        elsewhere.Use(browser.LoginCookie!);
        await elsewhere.GetAsync("/api/users");

        // no administrator any more: still logged in, but at once without the rights
        await CreateUserAsync(Host, "second@example.org", admin: true);
        await WithUserAsync(AdminId, (users, user) =>
        {
            ((SmpUserManager)users).SetUserGroups(user, ["ugconfig"]);
            return users.UpdateAsync(user);
        });
        await elsewhere.RefusedAsync(HttpStatusCode.Forbidden, "NotAllowed", HttpMethod.Get, "/api/users");
        Assert.IsFalse((bool)(await elsewhere.GetAsync("/api/session"))["user"]!["isAdministrator"]!);

        await WithUserAsync(AdminId, (users, user) =>
        {
            user.Disabled = true;
            return users.UpdateAsync(user);
        });
        await elsewhere.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
    }

    [TestMethod]
    public async Task Cookie_IsNoLoginOfTheRestApi()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        using var response = await browser.SendAsync(HttpMethod.Get, "/accesspoint/list");
        await AssertStatusAsync(HttpStatusCode.Forbidden, response);
    }

    [TestMethod]
    public async Task Change_WithoutTheHeader_IsRefused()
    {
        var browser = Browser();
        browser.SendHeader = false;
        await browser.RefusedAsync(HttpStatusCode.BadRequest, "MissingRequestHeader", HttpMethod.Post, "/api/session", new { userName = AdminName, password = Password });
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("no json")]
    [DataRow("""{"userName":null,"password":"x"}""")]
    [DataRow("""{"userName":"a\u0000","password":"x"}""")]
    [DataRow("""{"userName":"a\ud800","password":"x"}""")]
    public async Task Login_InvalidBody_IsABadRequest(string body)
        => await Browser().RefusedAsync(HttpStatusCode.BadRequest, "InvalidRequest", HttpMethod.Post, "/api/session", body);

    [TestMethod]
    public async Task ReadOnlyNode_HasNoAdministration()
    {
        var host = await StartAsync(new() { ["Smp:ReadOnly"] = "true" });
        using var response = await Browser(host).SendAsync(HttpMethod.Post, "/api/session", new { userName = AdminName, password = Password });
        await AssertStatusAsync(HttpStatusCode.NotFound, response);
    }

    [TestMethod]
    public async Task Attempts_AreLimitedPerClientAddress()
    {
        var host = await StartAsync(new() { ["Smp:Administration:LoginAttemptsPerMinute"] = "3" });
        var browser = Browser(host);
        browser.ForwardedFor = "198.51.100.1";
        for (var i = 0; i < 3; i++)
        {
            await browser.LoginAsync("nobody" + i, "x", HttpStatusCode.Unauthorized);
        }

        await browser.RefusedAsync(HttpStatusCode.TooManyRequests, "TooManyAttempts", HttpMethod.Post, "/api/session", new { userName = AdminName, password = Password });

        // refused before the body is read
        await browser.RefusedAsync(HttpStatusCode.TooManyRequests, "TooManyAttempts", HttpMethod.Post, "/api/session", "no JSON");
        browser.ForwardedFor = "198.51.100.2";
        await browser.LoginAsync(AdminName);
    }

    // ---- two-factor login

    [TestMethod]
    public async Task TwoFactor_AsksForTheCode_OnAnyNode_AndTakesItOnce()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        Assert.IsNull((await browser.GetAsync("/api/account/two-factor"))["twoFactor"]);
        await browser.RefusedAsync(HttpStatusCode.BadRequest, "PasswordMismatch", HttpMethod.Post, "/api/account/two-factor", new { currentPassword = "wrong" });
        var setup = await browser.CallAsync(HttpMethod.Post, "/api/account/two-factor", new { currentPassword = Password });
        var secret = (string)setup["secret"]!;
        Assert.AreEqual($"otpauth://totp/Xena.Smp:admin%40example.org?secret={secret}&issuer=Xena.Smp&algorithm=SHA1&digits=6&period=30", (string?)setup["uri"]);

        // not asked for before it is confirmed
        Assert.IsFalse((bool)(await Browser().LoginAsync(AdminName))["twoFactorRequired"]!);
        await browser.RefusedAsync(HttpStatusCode.BadRequest, "InvalidCode", HttpMethod.Post, "/api/account/two-factor/confirm", new { code = "abc" });
        var codes = await browser.CallAsync(HttpMethod.Post, "/api/account/two-factor/confirm", new { code = AdminApiClient.Code(secret, -1) });
        Assert.AreEqual(10, codes["recoveryCodes"]!.AsArray().Count);
        Assert.IsTrue((bool)(await browser.GetAsync("/api/session"))["user"]!["twoFactorEnabled"]!, "the browser stays logged in");

        var second = Browser();
        var session = await second.LoginAsync(AdminName);
        Assert.IsTrue((bool)session["twoFactorRequired"]!);
        Assert.IsNull(session["user"]);
        await second.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        await second.RefusedAsync(HttpStatusCode.Unauthorized, "InvalidCode", HttpMethod.Post, "/api/session/two-factor", new { code = "wrong" });
        var code = AdminApiClient.Code(secret);
        await second.CallAsync(HttpMethod.Post, "/api/session/two-factor", new { code = " " + code[..3] + " " + code[3..] });
        await second.GetAsync("/api/session");

        var third = Browser();
        await third.LoginAsync(AdminName);
        await third.RefusedAsync(HttpStatusCode.Unauthorized, "InvalidCode", HttpMethod.Post, "/api/session/two-factor", new { code });
    }

    [TestMethod]
    public async Task TwoFactor_SwitchedOffInTheConfiguration_IsNotAskedFor()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        await browser.SetUpTwoFactorAsync();
        var host = await StartAsync(new() { ["Smp:Administration:TwoFactorEnabled"] = "false" });
        var other = new AdminApiClient(host.Client);
        Assert.IsFalse((bool)(await other.LoginAsync(AdminName))["twoFactorRequired"]!);
        await other.RefusedAsync(HttpStatusCode.Conflict, "TwoFactorNotUsed", HttpMethod.Post, "/api/account/two-factor", new { currentPassword = Password });
        Assert.IsTrue((bool)(await Browser().LoginAsync(AdminName))["twoFactorRequired"]!);
    }

    [TestMethod]
    public async Task Help_IsOpenAsTheUserOrTheSettingsSay()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        async Task<bool> IsOpenAsync() => (bool)(await browser.GetAsync("/api/session"))["user"]!["helpExpanded"]!;
        Assert.IsFalse(await IsOpenAsync());
        var settings = (await browser.GetAsync("/api/settings")).AsObject();
        settings["extendedHelpEnabled"] = true;
        await browser.CallAsync(HttpMethod.Put, "/api/settings", settings);
        Assert.IsTrue(await IsOpenAsync());

        // what the user has chosen counts more
        await browser.CallAsync(HttpMethod.Put, "/api/account/help", new { expanded = true }, HttpStatusCode.NoContent);
        await browser.CallAsync(HttpMethod.Put, "/api/account/help", new { expanded = false }, HttpStatusCode.NoContent);
        Assert.IsFalse(await IsOpenAsync());
        await Browser().RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Put, "/api/account/help", new { expanded = true });
    }

    [TestMethod]
    public async Task TwoFactor_RecoveryCode_WorksOnce()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        var (_, codes) = await browser.SetUpTwoFactorAsync();
        var second = Browser();
        await second.LoginAsync(AdminName);
        var session = await second.CallAsync(HttpMethod.Post, "/api/session/two-factor", new { code = codes[0].ToUpperInvariant() });
        Assert.AreEqual(9, (int)session["user"]!["recoveryCodeCount"]!);
        var third = Browser();
        await third.LoginAsync(AdminName);
        await third.RefusedAsync(HttpStatusCode.Unauthorized, "InvalidCode", HttpMethod.Post, "/api/session/two-factor", new { code = codes[0] });

        var renewed = await browser.CallAsync(HttpMethod.Post, "/api/account/two-factor/recovery-codes", new { currentPassword = Password });
        Assert.AreEqual(10, renewed["recoveryCodes"]!.AsArray().Count);
        await third.RefusedAsync(HttpStatusCode.Unauthorized, "InvalidCode", HttpMethod.Post, "/api/session/two-factor", new { code = codes[1] });
    }

    [TestMethod]
    public async Task TwoFactor_RecoveryCode_CountsAlsoWhenTheUserChangesMeanwhile()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        var (_, codes) = await browser.SetUpTwoFactorAsync();
        await using var scope = Host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        var user = (await users.FindByIdAsync(AdminId))!;
        await WithUserAsync(AdminId, (other, changed) => other.AccessFailedAsync(changed));
        Assert.IsTrue((await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0])).Succeeded);
        Assert.IsFalse((await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0])).Succeeded);
    }

    [TestMethod]
    public async Task TwoFactor_IsSwitchedOnWithRecoveryCodesOrNotAtAll()
    {
        await using var scope = Host.Services.CreateAsyncScope();
        var users = (SmpUserManager)scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        var user = (await users.FindByIdAsync(AdminId))!;
        Assert.IsTrue((await users.ResetAuthenticatorKeyAsync(user)).Succeeded);
        await WithUserAsync(AdminId, (other, changed) => other.AccessFailedAsync(changed));
        Assert.IsFalse((await users.EnableTwoFactorAsync(user, 10)).Result.Succeeded);
        user = (await users.FindByIdAsync(AdminId))!;
        Assert.IsFalse(await users.GetTwoFactorEnabledAsync(user));
        Assert.IsTrue((await users.EnableTwoFactorAsync(user, 10)).Result.Succeeded);
        Assert.AreEqual(10, await users.CountRecoveryCodesAsync(user));
    }

    [TestMethod]
    public async Task TwoFactor_WrongCodes_LockTheUserOut_AlsoWithTheRightPasswordInBetween()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        var (secret, _) = await browser.SetUpTwoFactorAsync();
        var attacker = Browser();
        for (var i = 0; i < 5; i++)
        {
            await attacker.LoginAsync(AdminName);
            await attacker.RefusedAsync(HttpStatusCode.Unauthorized, "InvalidCode", HttpMethod.Post, "/api/session/two-factor", new { code = "wrong" });
        }

        await attacker.RefusedAsync(HttpStatusCode.Unauthorized, "LoginFailed", HttpMethod.Post, "/api/session/two-factor", new { code = AdminApiClient.Code(secret) });
        await attacker.LoginAsync(AdminName, expected: HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task TwoFactor_CodeWithoutThePassword_IsRefused()
    {
        var browser = Browser();
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "LoginExpired", HttpMethod.Post, "/api/session/two-factor", new { code = "123456" });

        // the password was changed between the two steps
        await browser.LoginAsync(AdminName);
        var (secret, _) = await browser.SetUpTwoFactorAsync();
        var second = Browser();
        await second.LoginAsync(AdminName);
        await browser.CallAsync(HttpMethod.Put, "/api/account/password", new { currentPassword = Password, newPassword = "Other-Pass2" }, HttpStatusCode.NoContent);
        await second.RefusedAsync(HttpStatusCode.Unauthorized, "LoginExpired", HttpMethod.Post, "/api/session/two-factor", new { code = AdminApiClient.Code(secret) });
    }

    [TestMethod]
    public async Task TwoFactor_Disabled_LeavesNothing()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        await browser.SetUpTwoFactorAsync();
        await browser.RefusedAsync(HttpStatusCode.Conflict, "TwoFactorEnabled", HttpMethod.Post, "/api/account/two-factor/confirm", new { code = "123456" });
        await browser.CallAsync(HttpMethod.Post, "/api/account/two-factor/disable", new { currentPassword = Password }, HttpStatusCode.NoContent);
        Assert.AreEqual("0", (await Db.QueryAsync("SELECT count(*) FROM smp_sectotp")).Single());
        Assert.IsFalse((bool)(await Browser().LoginAsync(AdminName))["twoFactorRequired"]!);
        await browser.RefusedAsync(HttpStatusCode.Conflict, "TwoFactorDisabled", HttpMethod.Post, "/api/account/two-factor/recovery-codes", new { currentPassword = Password });
    }

    // ---- the own password

    [TestMethod]
    public async Task Password_Changed_EndsTheOtherLogins()
    {
        var browser = Browser();
        var other = Browser();
        await browser.LoginAsync(AdminName);
        await other.LoginAsync(AdminName);
        await browser.RefusedAsync(HttpStatusCode.BadRequest, "PasswordMismatch", HttpMethod.Put, "/api/account/password", new { currentPassword = "wrong", newPassword = "Other-Pass2" });
        await browser.RefusedAsync(HttpStatusCode.BadRequest, "PasswordTooShort", HttpMethod.Put, "/api/account/password", new { currentPassword = Password, newPassword = "aB1-" });
        await other.GetAsync("/api/session");
        await browser.CallAsync(HttpMethod.Put, "/api/account/password", new { currentPassword = Password, newPassword = "Other-Pass2" }, HttpStatusCode.NoContent);
        await browser.GetAsync("/api/session");
        await other.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        await other.LoginAsync(AdminName, expected: HttpStatusCode.Unauthorized);
        await other.LoginAsync(AdminName, "Other-Pass2");
    }

    [TestMethod]
    public async Task Password_GuessedInAnOpenBrowser_LocksOut()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        for (var i = 0; i < 5; i++)
        {
            await browser.RefusedAsync(HttpStatusCode.BadRequest, "PasswordMismatch", HttpMethod.Post, "/api/account/two-factor", new { currentPassword = "wrong" });
        }

        await browser.RefusedAsync(HttpStatusCode.BadRequest, "LockedOut", HttpMethod.Post, "/api/account/two-factor", new { currentPassword = Password });
        Assert.AreEqual("6", (await Db.QueryAsync("SELECT count(*) FROM smp_audit WHERE success = false AND action LIKE '%confirm-password%'")).Single());
    }

    [TestMethod]
    public async Task Password_RightOneInAnOpenBrowser_StartsTheCountAgain()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 4; i++)
            {
                await browser.RefusedAsync(HttpStatusCode.BadRequest, "PasswordMismatch", HttpMethod.Post, "/api/account/two-factor/disable", new { currentPassword = "wrong" });
            }

            await browser.CallAsync(HttpMethod.Post, "/api/account/two-factor/disable", new { currentPassword = Password }, HttpStatusCode.NoContent);
        }
    }

    [TestMethod]
    public async Task Password_ManyTriedAtOnce_TheRightOneIsNoUseAfterTheLockout()
    {
        var browser = Browser();
        await browser.LoginAsync(AdminName);
        var cookie = browser.LoginCookie!;
        await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            var copy = Browser();
            copy.Use(cookie);
            using var response = await copy.SendAsync(HttpMethod.Post, "/api/account/two-factor/disable", new { currentPassword = "wrong" });
            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        }));
        await browser.RefusedAsync(HttpStatusCode.BadRequest, "LockedOut", HttpMethod.Post, "/api/account/two-factor/disable", new { currentPassword = Password });
    }

    private AdminApiClient Browser(SmpTestHost? host = null) => new((host ?? Host).Client);

    /// <summary>Does something once, right after a password was checked.</summary>
    private sealed class PausingHasher : IPasswordHasher<SmpUser>
    {
        private readonly SmpPasswordHasher _hasher = new();

        public Func<Task>? AfterCheck { get; set; }

        public string HashPassword(SmpUser user, string password) => _hasher.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(SmpUser user, string hashedPassword, string providedPassword)
        {
            var result = _hasher.VerifyHashedPassword(user, hashedPassword, providedPassword);
            var afterCheck = AfterCheck;
            AfterCheck = null;
            if (afterCheck is not null)
            {
                Task.Run(afterCheck).GetAwaiter().GetResult();
            }

            return result;
        }
    }

    private async Task WithUserAsync(string id, Func<UserManager<SmpUser>, SmpUser, Task<IdentityResult>> change)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        var result = await change(users, (await users.FindByIdAsync(id))!);
        Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
    }
}
