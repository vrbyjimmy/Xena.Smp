using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class ApiAuthenticationTests : ManagementApiTestBase
{
    [TestMethod]
    public async Task ReadOnlyNode_ChecksCredentialsWithoutWriting()
    {
        await Host.Get<ServiceGroupManager>().CreateAsync(UserId, Participant);
        using (var put = await SendAsync(HttpMethod.Put, Path(Participant) + "/customproperties/private/color", Basic(UserName), "blue", "text/plain"))
        {
            Assert.AreEqual(HttpStatusCode.NoContent, put.StatusCode);
        }

        // a token never used yet, and a password of an old algorithm of phoss-SMP ("password"), which a login stores anew
        var (_, secret) = await Host.Get<ApiTokenManager>().CreateAsync(UserId);
        await Db.ExecuteAsync($"""
            UPDATE smp_secuser SET pwalgo = 'PBKDF2_SHA256_1000_48', pwsalt = 'abdbfd67fc05bf70c71f35a0242e84932aaf74d171e0e46b8fe0c5c5a5133298',
            pwhash = '4354e3eb3bc6bbb1cf18a1c58ef850c81a232c005924e412d5ae7fbc7c25e31630d03309fa11c9fe7fc628b3cfd31f10' WHERE id = '{UserId}'
            """);
        await Db.RefuseWritesAsync();
        var reader = await StartAsync(new() { ["Smp:ReadOnly"] = "true" });
        foreach (var (auth, status) in new[] { (Bearer(secret), HttpStatusCode.OK), (Basic(UserName, "password"), HttpStatusCode.OK), (Basic(UserName, "wrong"), HttpStatusCode.NotFound), (null, HttpStatusCode.NotFound) })
        {
            using var response = await SendAsync(HttpMethod.Get, Path(Participant) + "/customproperties/color", auth, host: reader);
            Assert.AreEqual(status, response.StatusCode, auth?.Scheme);
        }
    }

    [TestMethod]
    public async Task Basic_UserNameWithNulIsRefused()
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/" + Participant.UriEncoded) { Content = new StringContent("<a/>") };
        request.Headers.Authorization = new("Basic", Convert.ToBase64String("a\0b:x"u8));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await Host.Client.SendAsync(request));
    }

    [TestMethod]
    public async Task MissingOrMalformedHeader_Is403()
    {
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant), null, ServiceGroupXml(Participant)));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant), new AuthenticationHeaderValue("Digest", "x"), ServiceGroupXml(Participant)));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant), new AuthenticationHeaderValue("Basic", "@@@"), ServiceGroupXml(Participant)));
        Assert.IsNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));
    }

    [TestMethod]
    public async Task Basic_WrongPasswordIs403WithoutDetails()
    {
        var response = await SendAsync(HttpMethod.Put, Path(Participant), Basic(UserName, "wrong"), ServiceGroupXml(Participant));
        await AssertStatusAsync(HttpStatusCode.Forbidden, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "Username and/or password are invalid!");
        response = await SendAsync(HttpMethod.Put, Path(Participant), Basic("nobody@example.org"), ServiceGroupXml(Participant));
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "Username and/or password are invalid!");
    }

    [TestMethod]
    public async Task Basic_CreatesAsTheUser()
    {
        await CreateByApiAsync(Participant);
        Assert.AreEqual(UserId, (await Host.Get<ServiceGroupManager>().GetAsync(Participant))!.OwnerId);
        var audit = await Db.GetAuditAsync();
        Assert.IsTrue(audit.Count > 0);

        await using var db = await Db.OpenAsync();
        Assert.IsTrue(db.AuditItems.Any(x => x.UserId == UserId), "the audit names the user of the request");
    }

    [TestMethod]
    public async Task Basic_CanBeTurnedOff()
    {
        var host = await StartAsync(new() { ["Smp:Rest:BasicAuthEnabled"] = "false" });
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant), Basic(UserName), ServiceGroupXml(Participant), host: host));
        var (_, secret) = await host.Get<ApiTokenManager>().CreateAsync(UserId, "ci");
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Path(Participant), Bearer(secret), ServiceGroupXml(Participant), host: host));
    }

    [TestMethod]
    public async Task Bearer_ValidRevokedExpired()
    {
        var tokens = Host.Get<ApiTokenManager>();
        var (token, secret) = await tokens.CreateAsync(UserId, "ci");
        StringAssert.StartsWith(secret, "xsmp_");
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Path(Participant), Bearer(secret), ServiceGroupXml(Participant)));
        Assert.IsNotNull((await tokens.GetAsync(token.Id))!.LastUsedDateTime);

        await tokens.RevokeAsync(token.Id);
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, Path(Participant), Bearer(secret)));

        var (_, expired) = await tokens.CreateAsync(UserId, "old", DateTimeOffset.UtcNow.AddMinutes(-1));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, Path(Participant), Bearer(expired)));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, Path(Participant), Bearer("xsmp_unknown")));
        Assert.IsNotNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));

        await using var db = await Db.OpenAsync();
        Assert.IsFalse(db.UserTokens.Any(x => x.AccessTokens!.Contains(secret)), "only the hash of a token is stored");
    }

    [TestMethod]
    public async Task DisabledUser_Is403BothWays()
    {
        var (_, secret) = await Host.Get<ApiTokenManager>().CreateAsync(UserId, "ci");
        await using (var scope = Host.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
            var user = (await users.FindByIdAsync(UserId))!;
            user.Disabled = true;
            await users.UpdateAsync(user);
        }

        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Put, Path(Participant), ServiceGroupXml(Participant)));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant), Bearer(secret), ServiceGroupXml(Participant)));
    }

    [TestMethod]
    public async Task TwoFactorUser_NeedsAToken()
    {
        var id = await CreateUserAsync(Host, "totp@example.org");
        await using (var scope = Host.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
            var user = (await users.FindByIdAsync(id))!;
            Assert.IsTrue((await users.ResetAuthenticatorKeyAsync(user)).Succeeded);
            Assert.IsTrue((await users.SetTwoFactorEnabledAsync(user, true)).Succeeded);
        }

        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant), Basic("totp@example.org"), ServiceGroupXml(Participant)));
        var (_, secret) = await Host.Get<ApiTokenManager>().CreateAsync(id, "ci");
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Path(Participant), Bearer(secret), ServiceGroupXml(Participant)));
    }

    [TestMethod]
    public async Task Basic_WrongPasswordsDoNotLockOutButALockoutHoldsForThePassword()
    {
        // a public read with wrong credentials of another user must not lock that user out
        for (var i = 0; i < 6; i++)
        {
            await Host.Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, Path(Participant) + "/customproperties") { Headers = { Authorization = Basic(UserName, "wrong") } });
            await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant), Basic(UserName, "wrong"), ServiceGroupXml(Participant)));
        }

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant), ServiceGroupXml(Participant)));
        var (_, secret) = await Host.Get<ApiTokenManager>().CreateAsync(UserId, "ci");

        await using (var scope = Host.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
            await users.SetLockoutEndDateAsync((await users.FindByIdAsync(UserId))!, DateTimeOffset.UtcNow.AddHours(1));
        }

        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Delete, Path(Participant)));
        Assert.IsNotNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));

        // wrong logins, which anyone can make, must not stop the programs of the user
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Delete, Path(Participant), Bearer(secret)));
    }

    [TestMethod]
    public async Task Basic_WrongPasswordsAreLimitedPerAddress()
    {
        var host = await StartAsync(new() { ["Smp:Administration:LoginAttemptsPerMinute"] = "3" });
        var (_, secret) = await host.Get<ApiTokenManager>().CreateAsync(UserId, "ci");
        for (var i = 0; i < 5; i++)
        {
            // right ones do not count
            await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/servicegroupids/all", Basic(UserName), host: host));
        }

        for (var i = 0; i < 3; i++)
        {
            await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Get, "/servicegroupids/all", Basic(i == 0 ? "nobody" : UserName, "wrong"), host: host));
        }

        var response = await SendAsync(HttpMethod.Get, "/servicegroupids/all", Basic(UserName), host: host);
        await AssertStatusAsync(HttpStatusCode.TooManyRequests, response);
        Assert.IsNotNull(response.Headers.RetryAfter);
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/servicegroupids/all", Bearer(secret), host: host));

        // a read that gives the owner more must not answer as if nobody had logged in
        await AssertStatusAsync(HttpStatusCode.TooManyRequests, await SendAsync(HttpMethod.Get, Path(Participant) + "/customproperties", Basic(UserName), host: host));

        // the administration has a count of its own
        await new AdminApiClient(host.Client).LoginAsync(AdminName);
    }

    [TestMethod]
    public async Task Basic_WrongPasswordsAtOnceAreLimitedToo()
    {
        var host = await StartAsync(new() { ["Smp:Administration:LoginAttemptsPerMinute"] = "3" });
        var responses = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => SendAsync(HttpMethod.Get, "/servicegroupids/all", Basic(UserName, "wrong"), host: host)));
        var tried = responses.Count(r => r.StatusCode == HttpStatusCode.Forbidden);
        Assert.IsInRange(3, 11, tried);
        Assert.AreEqual(60 - tried, responses.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));

        // many right ones at once wait for their turn
        var other = await StartAsync(new() { ["Smp:Administration:LoginAttemptsPerMinute"] = "3" });
        responses = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => SendAsync(HttpMethod.Get, "/servicegroupids/all", Basic(UserName), host: other)));
        Assert.IsTrue(responses.All(r => r.StatusCode == HttpStatusCode.OK));
    }

    [TestMethod]
    public async Task ErrorDetails_WhenConfigured()
    {
        var host = await StartAsync(new() { ["Smp:Rest:AuthErrorDetails"] = "true" });
        var response = await SendAsync(HttpMethod.Put, Path(Participant), null, ServiceGroupXml(Participant), host: host);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "Authorization");
    }

    [TestMethod]
    public async Task InitialAdministrator_OnlyInAnEmptyDatabase()
    {
        await using var empty = await TestDatabase.CreateAsync();
        var settings = new Dictionary<string, string?>
        {
            ["Smp:InitialAdministrator:UserName"] = "first@example.org",
            ["Smp:InitialAdministrator:Password"] = Password,
        };
        var host = await StartAsync(settings, empty);
        await StartAsync(settings, empty);
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/accesspoint/list", Basic("first@example.org"), host: host));

        // the database of the test has users already
        var other = await StartAsync(new() { ["Smp:InitialAdministrator:UserName"] = "second@example.org", ["Smp:InitialAdministrator:Password"] = Password });
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Get, "/accesspoint/list", Basic("second@example.org"), host: other));
    }

    [TestMethod]
    public async Task InitialAdministrator_RoleIsRepaired()
    {
        await using var empty = await TestDatabase.CreateAsync();
        var settings = new Dictionary<string, string?>
        {
            ["Smp:InitialAdministrator:UserName"] = "first@example.org",
            ["Smp:InitialAdministrator:Password"] = Password,
        };

        // a start that created the user and failed before the role
        var host = await StartAsync(database: empty);
        await CreateUserAsync(host, "first@example.org");
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Get, "/accesspoint/list", Basic("first@example.org"), host: host));

        host = await StartAsync(settings, empty);
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/accesspoint/list", Basic("first@example.org"), host: host));

        // never a user of another password or beside others
        await using var other = await TestDatabase.CreateAsync();
        host = await StartAsync(database: other);
        await CreateUserAsync(host, "first@example.org");
        await CreateUserAsync(host, "second@example.org");
        host = await StartAsync(settings, other);
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Get, "/accesspoint/list", Basic("first@example.org"), host: host));
    }

    [TestMethod]
    public async Task ServiceGroupUpdate_ChecksTheOwnerInItsTransaction()
    {
        await CreateByApiAsync(Participant);
        var manager = Host.Get<ServiceGroupManager>();
        using (SmpOwnerGuard.Require(AdminId))
        {
            await Assert.ThrowsExactlyAsync<SmpUnauthorizedException>(() => manager.UpdateAsync(Participant, AdminId, null, null, true));
            await Assert.ThrowsExactlyAsync<SmpUnauthorizedException>(() => manager.DeleteAsync(Participant));
            await Assert.ThrowsExactlyAsync<SmpUnauthorizedException>(() => manager.UpdateCustomPropertiesAsync(Participant, p => p));
            await Assert.ThrowsExactlyAsync<SmpUnauthorizedException>(() => Host.Get<ServiceInformationManager>().DeleteAsync(Participant, Invoice));
            await Assert.ThrowsExactlyAsync<SmpUnauthorizedException>(() => Host.Get<ServiceInformationManager>().DeleteAllOfServiceGroupAsync(Participant));
            await Assert.ThrowsExactlyAsync<SmpUnauthorizedException>(() => Host.Get<BusinessCardManager>().DeleteAsync(Participant));
        }

        Assert.AreEqual(UserId, (await manager.GetAsync(Participant))!.OwnerId);
        using (SmpOwnerGuard.Require(UserId))
        {
            await manager.UpdateAsync(Participant, UserId, null, null, true);
        }

        Assert.AreEqual(UserId, (await manager.GetAsync(Participant))!.OwnerId);
    }

    [TestMethod]
    public void Headers_AreParsed()
    {
        Assert.AreEqual("abc", Server.Security.SmpApiAuthenticator.GetBearerToken("Bearer abc"));
        Assert.AreEqual("abc", Server.Security.SmpApiAuthenticator.GetBearerToken("bearer   abc "));
        Assert.IsNull(Server.Security.SmpApiAuthenticator.GetBearerToken("Basic abc"));
        var basic = Server.Security.SmpApiAuthenticator.GetBasicCredentials("Basic " + Convert.ToBase64String("a:b:c"u8.ToArray()));
        Assert.AreEqual("a", basic!.Value.UserName);
        Assert.AreEqual("b:c", basic.Value.Password);
        Assert.IsNull(Server.Security.SmpApiAuthenticator.GetBasicCredentials("Basic " + Convert.ToBase64String("nocolon"u8.ToArray())));
        _ = typeof(SmpServerOptions);
    }
}
