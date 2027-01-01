using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Xena.Smp.Data.Managers;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

/// <summary>The API of the administration beside the logins.</summary>
[TestClass]
public sealed class AdminApiTests : ManagementApiTestBase
{
    private const string NewPassword = "Brand-New-Pass3";

    internal override Dictionary<string, string?>? HostSettings => new() { ["Smp:Administration:LoginAttemptsPerMinute"] = "0" };

    // ---- rights

    [TestMethod]
    public async Task Everything_NeedsALogin_AndMostOfItAnAdministrator()
    {
        (string Method, string Path, bool Admin)[] calls =
        [
            ("GET", "/api/users", true), ("POST", "/api/users", true), ("GET", "/api/users/x", true), ("PUT", "/api/users/x", true), ("DELETE", "/api/users/x", true),
            ("PUT", "/api/users/x/password", true), ("POST", "/api/users/x/unlock", true), ("DELETE", "/api/users/x/two-factor", true),
            ("GET", "/api/users/x/api-tokens", true), ("POST", "/api/users/x/api-tokens", true), ("GET", "/api/api-tokens", true), ("POST", "/api/api-tokens/x/revoke", true), ("DELETE", "/api/api-tokens/x", true),
            ("GET", "/api/user-groups", true), ("POST", "/api/user-groups", true), ("GET", "/api/user-groups/x", true), ("PUT", "/api/user-groups/x", true), ("DELETE", "/api/user-groups/x", true),
            ("GET", "/api/roles", true), ("GET", "/api/audit", true), ("PUT", "/api/system-message", true), ("GET", "/api/jobs", true), ("GET", "/api/jobs/x", true), ("DELETE", "/api/jobs/x", true),
            ("GET", "/api/settings", false), ("PUT", "/api/settings", false), ("GET", "/api/account/two-factor", false), ("POST", "/api/account/two-factor", false),
            ("POST", "/api/account/two-factor/confirm", false), ("POST", "/api/account/two-factor/recovery-codes", false), ("POST", "/api/account/two-factor/disable", false), ("PUT", "/api/account/password", false),
            ("GET", "/api/form-options", false), ("GET", "/api/owners", false), ("GET", "/api/overview", false),
            ("GET", "/api/service-groups", false), ("POST", "/api/service-groups", false), ("GET", "/api/service-group?id=x", false), ("PUT", "/api/service-group?id=x", false),
            ("DELETE", "/api/service-group?id=x&deleteInSml=false", false),
            ("GET", "/api/endpoints", false), ("POST", "/api/endpoints", false), ("DELETE", "/api/endpoints?serviceGroupId=x&documentTypeId=x", false),
            ("GET", "/api/endpoint", false), ("PUT", "/api/endpoint", false), ("DELETE", "/api/endpoint", false),
            ("GET", "/api/redirects", false), ("POST", "/api/redirects", false), ("GET", "/api/redirect", false), ("PUT", "/api/redirect", false), ("DELETE", "/api/redirect", false),
            ("GET", "/api/business-cards", false), ("POST", "/api/business-cards", false), ("GET", "/api/business-card", false), ("PUT", "/api/business-card", false),
            ("DELETE", "/api/business-card", false), ("POST", "/api/business-card/push", false), ("POST", "/api/business-cards/push", false),
            ("GET", "/api/access-points", false), ("GET", "/api/access-points/x", false), ("POST", "/api/access-points", true), ("PUT", "/api/access-points/x", true), ("DELETE", "/api/access-points/x", true),
            ("GET", "/api/transport-profiles", false), ("POST", "/api/transport-profiles", false), ("PUT", "/api/transport-profile?id=x", false), ("DELETE", "/api/transport-profile?id=x", false),
            ("POST", "/api/access-points/x/use-for-matching-endpoints", true), ("GET", "/api/access-points/x/endpoint-count", false), ("GET", "/api/jobs/running", true),
            ("GET", "/api/smls", false), ("GET", "/api/smls/x", false), ("POST", "/api/smls", true), ("PUT", "/api/smls/x", true), ("DELETE", "/api/smls/x", true),
            ("GET", "/api/sml/registration", true), ("POST", "/api/sml/registration", true), ("PUT", "/api/sml/registration", true), ("DELETE", "/api/sml/registration", true),
            ("GET", "/api/sml/participant-count", true), ("POST", "/api/sml/certificate", true),
            ("GET", "/api/sml/comparisons", true), ("POST", "/api/sml/comparisons", true), ("GET", "/api/sml/comparisons/x", true), ("GET", "/api/sml/comparisons/x/participants", true),
            ("GET", "/api/sml/comparisons/x/report", true), ("POST", "/api/sml/comparisons/x/repair", true),
            ("GET", "/api/migrations", false), ("POST", "/api/migrations/outbound", false), ("POST", "/api/migrations/inbound", false), ("POST", "/api/migrations/x/renew", false),
            ("POST", "/api/migrations/x/cancel", false), ("POST", "/api/migrations/x/finalize", false), ("DELETE", "/api/migrations/x", false), ("POST", "/api/dns-check", false),
            ("POST", "/api/service-group/sml?id=x", false), ("DELETE", "/api/service-group/sml?id=x", false),
            ("GET", "/api/export/own", false), ("GET", "/api/export/service-group", false), ("GET", "/api/exports", true), ("POST", "/api/exports", true), ("GET", "/api/exports/x/file", true),
            ("POST", "/api/import", true), ("GET", "/api/import/x", true),
            ("GET", "/api/bulk-changes/url", true), ("GET", "/api/bulk-changes/url/value", true), ("POST", "/api/bulk-changes/url", true),
            ("GET", "/api/certificates", true), ("POST", "/api/certificates/reload", true), ("GET", "/api/problems", true), ("GET", "/api/configuration", true),
            ("GET", "/api/identifier-names/processes", false), ("POST", "/api/identifier-names/reload", true), ("POST", "/api/transport-profiles/defaults", false),
        ];
        var admin = await AdminAsync();
        await admin.CallAsync(HttpMethod.Post, "/api/users", NewUser("config@example.org", "ugconfig"), HttpStatusCode.Created);
        var config = new AdminApiClient(Host.Client);
        await config.LoginAsync("config@example.org", NewPassword);
        var anybody = new AdminApiClient(Host.Client);
        foreach (var (method, path, isAdmin) in calls)
        {
            await anybody.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", new HttpMethod(method), path, method is "GET" or "DELETE" ? null : "{}");
            using var response = await config.SendAsync(new HttpMethod(method), path, method is "GET" or "DELETE" ? null : "{}");
            Assert.AreEqual(isAdmin, response.StatusCode == HttpStatusCode.Forbidden, method + " " + path + " " + response.StatusCode);
        }
    }

    [TestMethod]
    public async Task UnknownPath_IsNotFound()
    {
        var admin = await AdminAsync();
        using var response = await admin.SendAsync(HttpMethod.Get, "/api/nothing");
        await AssertStatusAsync(HttpStatusCode.NotFound, response);
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidRequest", HttpMethod.Get, "/api/users?search=%00");
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidRequest", HttpMethod.Get, "/api/users?take=x");
    }

    // ---- users

    [TestMethod]
    public async Task User_IsCreatedChangedAndDeleted()
    {
        var admin = await AdminAsync();
        var user = await admin.CallAsync(HttpMethod.Post, "/api/users", NewUser(" new@example.org ", "ugconfig"), HttpStatusCode.Created);
        var id = (string)user["id"]!;
        Assert.AreEqual("new@example.org", (string?)user["userName"]);
        CollectionAssert.AreEqual(new[] { "ugconfig" }, Texts(user["groupIds"]));
        var browser = new AdminApiClient(Host.Client);
        await browser.LoginAsync("new@example.org", NewPassword);
        Assert.AreEqual(1, (int)(await admin.GetAsync("/api/users/" + id))["loginCount"]!);

        var change = Change(user);
        change["firstName"] = "Nová";
        change["groupIds"] = new JsonArray("ugadmin", "ugwritablerestapi");
        var changed = await admin.CallAsync(HttpMethod.Put, "/api/users/" + id, change);
        Assert.AreEqual("Nová", (string?)changed["firstName"]);
        CollectionAssert.AreEqual(new[] { "ugadmin", "ugwritablerestapi" }, Texts(changed["groupIds"]));
        await browser.GetAsync("/api/users");

        await admin.RefusedAsync(HttpStatusCode.Conflict, "DuplicateUserName", HttpMethod.Post, "/api/users", NewUser("NEW@example.org"));
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "UnknownUserGroup", HttpMethod.Post, "/api/users", NewUser("other@example.org", "nothing"));
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "PasswordTooShort", HttpMethod.Post, "/api/users", new { userName = "o", email = "", firstName = "", lastName = "", description = "", locale = "", disabled = false, groupIds = Array.Empty<string>(), password = "aB-1" });
        Assert.AreEqual("0", (await Db.QueryAsync("SELECT count(*) FROM smp_secuser WHERE loginname IN ('o', 'other@example.org')")).Single());

        await admin.CallAsync(HttpMethod.Delete, "/api/users/" + id, expected: HttpStatusCode.NoContent);
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, "/api/users/" + id);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Delete, "/api/users/" + id);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "DuplicateUserName", HttpMethod.Post, "/api/users", NewUser("new@example.org"));
        var audit = await Db.GetAuditAsync();
        CollectionAssert.Contains(audit, $$"""modify {"usergroup":["unassign-user","ugconfig","{{id}}"]}""");
        CollectionAssert.Contains(audit, $$"""delete {"user":["{{id}}"]}""");
    }

    [TestMethod]
    public async Task User_LeftOutProperty_IsRefused()
    {
        var admin = await AdminAsync();
        var change = Change(await admin.GetAsync("/api/users/" + UserId));
        change.Remove("disabled");
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidRequest", HttpMethod.Put, "/api/users/" + UserId, change);
    }

    [TestMethod]
    public async Task Users_ArePagedAndSearched()
    {
        var admin = await AdminAsync();
        await CreateUserAsync(Host, "zoe@example.org", change: u => (u.FirstName, u.LastName) = ("Zoé", "O_Neil"));
        var page = await admin.GetAsync("/api/users?skip=1&take=1");
        Assert.AreEqual(3, (int)page["totalCount"]!);
        Assert.AreEqual(UserName, (string?)page["items"]!.AsArray().Single()!["userName"]);
        foreach (var search in new[] { "ZOE@", "zoé o_n", "O_Neil" })
        {
            Assert.AreEqual(1, (int)(await admin.GetAsync("/api/users?search=" + Uri.EscapeDataString(search)))["totalCount"]!, search);
        }

        Assert.AreEqual(0, (int)(await admin.GetAsync("/api/users?search=" + Uri.EscapeDataString("z%e")))["totalCount"]!);
    }

    [TestMethod]
    public async Task User_NewPassword_EndsItsLoginsAndItsLockout()
    {
        var admin = await AdminAsync();
        await CreateUserAsync(Host, "second@example.org", admin: true);
        var second = new AdminApiClient(Host.Client);
        await second.LoginAsync("second@example.org");
        var id = (string)(await second.GetAsync("/api/session"))["user"]!["id"]!;
        for (var i = 0; i < 5; i++)
        {
            await new AdminApiClient(Host.Client).LoginAsync("second@example.org", "wrong", HttpStatusCode.Unauthorized);
        }

        Assert.IsNotNull((await admin.GetAsync("/api/users/" + id))["lockedOutUntil"]);
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "PasswordTooShort", HttpMethod.Put, $"/api/users/{id}/password", new { password = "aB-1" });
        await admin.CallAsync(HttpMethod.Put, $"/api/users/{id}/password", new { password = NewPassword }, HttpStatusCode.NoContent);
        Assert.IsNull((await admin.GetAsync("/api/users/" + id))["lockedOutUntil"]);
        await second.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        await second.LoginAsync("second@example.org", NewPassword);
    }

    [TestMethod]
    public async Task OutdatedForm_DoesNotUndoTheChangeOfAnotherAdministrator()
    {
        var admin = await AdminAsync();
        var id = await CreateUserAsync(Host, "second@example.org", admin: true);
        var outdated = Change(await admin.GetAsync("/api/users/" + id));
        var change = Change(await admin.GetAsync("/api/users/" + id));

        // a login is no change
        await new AdminApiClient(Host.Client).LoginAsync("second@example.org");
        change["disabled"] = true;
        change["groupIds"] = new JsonArray();
        await admin.CallAsync(HttpMethod.Put, "/api/users/" + id, change);
        outdated["email"] = "new@example.org";
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, "/api/users/" + id, outdated);
        var user = await admin.GetAsync("/api/users/" + id);
        Assert.IsTrue((bool)user["disabled"]!);
        Assert.AreEqual(0, user["groupIds"]!.AsArray().Count);

        var version = await VersionAsync(admin, "ugconfig");
        await admin.CallAsync(HttpMethod.Put, "/api/user-groups/ugconfig", new { version, name = "Editors", description = "", roleIds = new[] { "config" } });
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, "/api/user-groups/ugconfig", new { version, name = "Others", description = "", roleIds = new[] { "config" } });
    }

    [TestMethod]
    public async Task User_DisabledAndEnabledAgain_HasToLogInAgain()
    {
        var admin = await AdminAsync();
        var id = await CreateUserAsync(Host, "second@example.org", admin: true);
        var second = new AdminApiClient(Host.Client);
        await second.LoginAsync("second@example.org");
        foreach (var disabled in new[] { true, false })
        {
            var change = Change(await admin.GetAsync("/api/users/" + id));
            change["disabled"] = disabled;
            await admin.CallAsync(HttpMethod.Put, "/api/users/" + id, change);
        }

        await second.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        await second.LoginAsync("second@example.org");
    }

    [TestMethod]
    public async Task User_OwnLogin_IsNotChangedWithoutTheCurrentPassword()
    {
        var admin = await AdminAsync();
        await admin.RefusedAsync(HttpStatusCode.Conflict, "OwnUser", HttpMethod.Put, $"/api/users/{AdminId}/password", new { password = NewPassword });
        await admin.RefusedAsync(HttpStatusCode.Conflict, "OwnUser", HttpMethod.Post, $"/api/users/{AdminId}/unlock");
        var token = $"/api/users/{AdminId}/api-tokens";
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidRequest", HttpMethod.Post, token, """{"description":null,"expirationDateTime":null}""");
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "PasswordMismatch", HttpMethod.Post, token, """{"description":null,"expirationDateTime":null,"currentPassword":"x"}""");
        await admin.CallAsync(HttpMethod.Post, token, new { description = "own", expirationDateTime = (string?)null, currentPassword = Password }, HttpStatusCode.Created);
        await admin.SetUpTwoFactorAsync();
        await admin.RefusedAsync(HttpStatusCode.Conflict, "OwnUser", HttpMethod.Delete, $"/api/users/{AdminId}/two-factor");
        Assert.IsTrue((bool)(await new AdminApiClient(Host.Client).LoginAsync(AdminName))["twoFactorRequired"]!);
    }

    [TestMethod]
    public async Task User_Unlocked_CanLogInAgain()
    {
        var admin = await AdminAsync();
        var id = await CreateUserAsync(Host, "second@example.org", admin: true);
        var second = new AdminApiClient(Host.Client);
        for (var i = 0; i < 5; i++)
        {
            await second.LoginAsync("second@example.org", "wrong", HttpStatusCode.Unauthorized);
        }

        await second.LoginAsync("second@example.org", expected: HttpStatusCode.Unauthorized);
        await admin.CallAsync(HttpMethod.Post, $"/api/users/{id}/unlock", expected: HttpStatusCode.NoContent);
        await second.LoginAsync("second@example.org");
    }

    [TestMethod]
    public async Task User_LostTwoFactorDevice_IsHelpedByAnAdministrator()
    {
        var admin = await AdminAsync();
        var id = await CreateUserAsync(Host, "second@example.org", admin: true);
        var second = new AdminApiClient(Host.Client);
        await second.LoginAsync("second@example.org");
        await second.SetUpTwoFactorAsync();
        var info = (await admin.GetAsync("/api/users/" + id))["twoFactor"]!;
        Assert.IsTrue((bool)info["enabled"]!);
        Assert.AreEqual(10, (int)info["recoveryCodeCount"]!);
        await admin.CallAsync(HttpMethod.Delete, $"/api/users/{id}/two-factor", expected: HttpStatusCode.NoContent);
        await second.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        Assert.IsFalse((bool)(await second.LoginAsync("second@example.org"))["twoFactorRequired"]!);
    }

    [TestMethod]
    public async Task LastAdministrator_CanNotBeTakenAway()
    {
        var admin = await AdminAsync();
        await admin.RefusedAsync(HttpStatusCode.Conflict, "OwnUser", HttpMethod.Delete, "/api/users/" + AdminId);
        var own = Change(await admin.GetAsync("/api/users/" + AdminId));
        own["disabled"] = true;
        await admin.RefusedAsync(HttpStatusCode.Conflict, "OwnUser", HttpMethod.Put, "/api/users/" + AdminId, own);
        own["disabled"] = false;
        own["groupIds"] = new JsonArray("ugconfig");
        await admin.RefusedAsync(HttpStatusCode.Conflict, "LastAdministrator", HttpMethod.Put, "/api/users/" + AdminId, own);
        CollectionAssert.AreEqual(new[] { "ugadmin" }, Texts((await admin.GetAsync("/api/users/" + AdminId))["groupIds"]));

        // two administrators who remove each other at the same time: one stays
        var id = await CreateUserAsync(Host, "second@example.org", admin: true);
        var second = new AdminApiClient(Host.Client);
        await second.LoginAsync("second@example.org");
        var results = await Task.WhenAll(admin.SendAsync(HttpMethod.Delete, "/api/users/" + id), second.SendAsync(HttpMethod.Delete, "/api/users/" + AdminId));
        Assert.AreEqual(1, results.Count(r => r.StatusCode == HttpStatusCode.NoContent), string.Join(", ", results.Select(r => r.StatusCode)));
        Assert.AreEqual("1", (await Db.QueryAsync($"SELECT count(*) FROM smp_secuser WHERE id IN ('{id}', '{AdminId}') AND deletedt IS NULL")).Single());
    }

    // ---- user groups and roles

    [TestMethod]
    public async Task UserGroup_IsCreatedChangedAndDeleted()
    {
        var admin = await AdminAsync();
        var group = await admin.CallAsync(HttpMethod.Post, "/api/user-groups", new { name = "Operators", description = "", roleIds = new[] { "config" } }, HttpStatusCode.Created);
        var id = (string)group["id"]!;
        Assert.IsFalse((bool)group["isPredefined"]!);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, "/api/user-groups", new { name = "OPERATORS", description = "", roleIds = Array.Empty<string>() });
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "BadRequest", HttpMethod.Post, "/api/user-groups", new { name = "x", description = "", roleIds = new[] { "nothing" } });
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "BadRequest", HttpMethod.Post, "/api/user-groups", new { name = " ", description = "", roleIds = Array.Empty<string>() });

        var user = await admin.CallAsync(HttpMethod.Post, "/api/users", NewUser("operator@example.org", id), HttpStatusCode.Created);
        var browser = new AdminApiClient(Host.Client);
        await browser.LoginAsync("operator@example.org", NewPassword);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Delete, "/api/user-groups/" + id);
        await admin.CallAsync(HttpMethod.Put, "/api/user-groups/" + id, new { version = group["version"], name = "Operators 2", description = "d", roleIds = Array.Empty<string>() });
        await browser.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        CollectionAssert.AreEqual(new[] { (string)user["id"]! }, Texts((await admin.GetAsync("/api/user-groups/" + id))["userIds"]), "the users stay");

        var change = Change(user);
        change["groupIds"] = new JsonArray();
        await admin.CallAsync(HttpMethod.Put, "/api/users/" + user["id"], change);
        await admin.CallAsync(HttpMethod.Delete, "/api/user-groups/" + id, expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, "/api/user-groups/" + id);
        Assert.AreEqual(3, (await admin.GetAsync("/api/user-groups")).AsArray().Count);
        CollectionAssert.Contains(await Db.GetAuditAsync(), $$"""modify {"usergroup":["unassign-role","{{id}}","config"]}""");
    }

    [TestMethod]
    public async Task UserGroup_Predefined_KeepsItsRoles()
    {
        var admin = await AdminAsync();
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Delete, "/api/user-groups/ugconfig");
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Put, "/api/user-groups/ugadmin", new { version = await VersionAsync(admin, "ugadmin"), name = "Administrators", description = "", roleIds = new[] { "radmin" } });
        var changed = await admin.CallAsync(HttpMethod.Put, "/api/user-groups/ugconfig", new { version = await VersionAsync(admin, "ugconfig"), name = "Editors", description = "d", roleIds = new[] { "config", "writablerestapi" } });
        Assert.AreEqual("Editors", (string?)changed["name"]);
        var roles = (await admin.GetAsync("/api/roles")).AsArray();
        CollectionAssert.AreEquivalent(new[] { "radmin", "config", "writablerestapi" }, roles.Select(r => (string?)r!["id"]).ToArray());
    }

    // ---- API tokens

    [TestMethod]
    public async Task ApiToken_IsShownOnce_AndRevoked()
    {
        var admin = await AdminAsync();
        var created = await admin.CallAsync(HttpMethod.Post, $"/api/users/{UserId}/api-tokens", new { description = "ERP", expirationDateTime = "2099-01-01T00:00:00+02:00", currentPassword = Password }, HttpStatusCode.Created);
        var secret = (string)created["secret"]!;
        var id = (string)created["token"]!["id"]!;
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Path(Participant), Bearer(secret), ServiceGroupXml(Participant)));
        var list = await admin.GetAsync("/api/api-tokens");
        var token = list["items"]!.AsArray().Single()!;
        Assert.AreEqual(UserName, (string?)token["userName"]);
        Assert.IsTrue((bool)token["isValid"]!);
        Assert.IsNotNull(token["lastUsedDateTime"]);
        Assert.IsFalse(list.ToJsonString().Contains(secret, StringComparison.Ordinal));

        await admin.CallAsync(HttpMethod.Post, $"/api/api-tokens/{id}/revoke", expected: HttpStatusCode.NoContent);
        Assert.IsTrue((bool)(await admin.GetAsync($"/api/users/{UserId}/api-tokens"))[0]!["revoked"]!);
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, Path(Participant), Bearer(secret)));
        await admin.CallAsync(HttpMethod.Delete, "/api/api-tokens/" + id, expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Delete, "/api/api-tokens/" + id);
        Assert.AreEqual(0, (int)(await admin.GetAsync("/api/api-tokens"))["totalCount"]!);

        await admin.RefusedAsync(HttpStatusCode.BadRequest, "BadRequest", HttpMethod.Post, $"/api/users/{UserId}/api-tokens", new { description = "", expirationDateTime = "2020-01-01T00:00:00Z", currentPassword = Password });
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Post, "/api/users/nobody/api-tokens", new { description = (string?)null, expirationDateTime = (string?)null, currentPassword = Password });
    }

    // ---- settings, system message, audit, jobs

    [TestMethod]
    public async Task Settings_AreCheckedAndSaved()
    {
        var admin = await AdminAsync();
        var settings = (await admin.GetAsync("/api/settings")).AsObject();
        settings["smlEnabled"] = true;
        settings["smlInfoId"] = null;
        settings["directoryHostName"] = "directory";
        var refused = await admin.CallAsync(HttpMethod.Put, "/api/settings", settings, HttpStatusCode.BadRequest);
        CollectionAssert.AreEqual(new[] { "SmlMissing", "DirectoryHostNameInvalid" }, refused["errors"]!.AsArray().Select(e => (string?)e!["code"]).ToArray());
        settings["smlInfoId"] = "nothing";
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "UnknownSml", HttpMethod.Put, "/api/settings", settings);
        settings["smlInfoId"] = "peppoltest";
        settings["directoryHostName"] = "https://test-directory.peppol.eu";
        settings["restWritableApiDisabled"] = true;
        await admin.CallAsync(HttpMethod.Put, "/api/settings", settings);
        var saved = await Host.Get<SettingsManager>().GetAsync();
        Assert.AreEqual("True peppoltest https://test-directory.peppol.eu True", $"{saved.SmlEnabled} {saved.SmlInfoId} {saved.DirectoryHostName} {saved.RestWritableApiDisabled}");

        // the form is outdated by its own change
        settings["smlEnabled"] = false;
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, "/api/settings", settings);
        Assert.IsTrue((await Host.Get<SettingsManager>().GetAsync()).SmlEnabled);
        settings.Remove("restWritableApiDisabled");
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidRequest", HttpMethod.Put, "/api/settings", settings);
    }

    [TestMethod]
    public async Task SystemMessage_IsShownToEverybody()
    {
        var admin = await AdminAsync();
        var anybody = new AdminApiClient(Host.Client);
        Assert.IsNull((await anybody.GetAsync("/api/system-message"))["message"]);
        await admin.CallAsync(HttpMethod.Put, "/api/system-message", new { type = "warning", message = "Maintenance at 8" });
        var message = await anybody.GetAsync("/api/system-message");
        Assert.AreEqual("warning Maintenance at 8", $"{message["type"]} {message["message"]}");
        await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Host.Get<SystemMessageManager>().SetAsync(SystemMessageType.Error, "m" + i)));
        Assert.AreEqual("e 1", (await Db.QueryAsync("SELECT max(messagetype) || ' ' || count(*) FROM smp_sys_message")).Single());
        await admin.CallAsync(HttpMethod.Put, "/api/system-message", new { type = "info", message = "" });
        Assert.IsNull((await anybody.GetAsync("/api/system-message"))["message"]);
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidRequest", HttpMethod.Put, "/api/system-message", """{"type":7,"message":""}""");
    }

    [TestMethod]
    public async Task Audit_IsPagedAndFiltered()
    {
        var admin = await AdminAsync();
        await admin.CallAsync(HttpMethod.Put, "/api/system-message", new { type = "info", message = "Übung 100%" });
        var first = await admin.GetAsync("/api/audit?take=2");
        var newest = first["items"]![0]!;
        Assert.AreEqual($$"""{{AdminName}} execute true {"update-system-message":["i","Übung 100%"]}""", $"{newest["userName"]} {newest["type"]} {newest["success"]} {newest["action"]}");
        List<int> ids = [];
        int? next = null;
        do
        {
            var page = await admin.GetAsync("/api/audit?take=2" + (next is null ? "" : "&before=" + next));
            ids.AddRange(page["items"]!.AsArray().Select(i => (int)i!["id"]!));
            next = (int?)page["next"];
        }
        while (next is not null);
        CollectionAssert.AreEqual((await Db.QueryAsync("SELECT id FROM smp_audit ORDER BY id DESC")).ConvertAll(int.Parse), ids);

        Assert.AreEqual(1, await CountAsync("text=" + Uri.EscapeDataString("üBUNG 100%")));
        Assert.AreEqual(0, await CountAsync("text=" + Uri.EscapeDataString("Übung%")));
        Assert.AreEqual(2, await CountAsync("type=execute&userId=" + AdminId));
        Assert.AreEqual(0, await CountAsync("success=false"));
        Assert.AreEqual(0, await CountAsync("from=2099-01-01T00:00:00%2B02:00"));
        Assert.AreEqual(ids.Count, await CountAsync("to=2099-01-01T00:00:00%2B02:00"));

        async Task<int> CountAsync(string filter) => (await admin.GetAsync("/api/audit?take=500&" + filter))["items"]!.AsArray().Count;
    }

    [TestMethod]
    public async Task Jobs_AreListedWithoutTheirResults()
    {
        var admin = await AdminAsync();
        var jobs = Host.Get<LongRunningJobManager>();
        var start = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        await jobs.AddAsync(new SmpJobResult("j1", "sml-sync", "Compare <result> & more", start, start.AddMinutes(5), true, AdminId, LongRunningJobManager.ResultXml, "<r/>"));
        await jobs.AddAsync(new SmpJobResult("j2", "sml-repair", "", start.AddHours(1), start.AddHours(2), false, "gone", LongRunningJobManager.ResultText, "text"));
        var list = await admin.GetAsync("/api/jobs");
        Assert.AreEqual(2, (int)list["totalCount"]!);
        var first = list["items"]![1]!;
        Assert.AreEqual(
            $"j1 sml-sync Compare <result> & more 2026-12-01T08:05:00+00:00 true {AdminName}",
            $"{first["id"]} {first["jobType"]} {first["description"]} {first["end"]} {first["success"]} {first["userName"]}");
        Assert.IsNull(first["result"]);
        Assert.AreEqual("<r/>", (string?)(await admin.GetAsync("/api/jobs/j1"))["result"]);
        await admin.CallAsync(HttpMethod.Delete, "/api/jobs/j1", expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, "/api/jobs/j1");
    }

    // ---- the address of the client

    [TestMethod]
    [DataRow("203.0.113.9", "198.51.100.1", null, "203.0.113.9", DisplayName = "not trusted: its header is ignored")]
    [DataRow("10.0.0.1", null, null, "10.0.0.1", DisplayName = "no header")]
    [DataRow("10.0.0.1", "1.2.3.4, 198.51.100.1", null, "198.51.100.1", DisplayName = "the first one is what the client wrote")]
    [DataRow("::ffff:10.0.0.1", "198.51.100.1, 10.0.0.2", null, "198.51.100.1", DisplayName = "two proxies")]
    [DataRow("10.0.0.1", "198.51.100.1:4711", null, "198.51.100.1", DisplayName = "with a port")]
    [DataRow("10.0.0.1", null, "for=\"[2001:db8::1]:4711\";proto=https", "2001:db8::1", DisplayName = "Forwarded")]
    [DataRow("10.0.0.1", "198.51.100.1", "for=1.2.3.4", "10.0.0.1", DisplayName = "one of them comes from the client")]
    [DataRow("10.0.0.1", "198.51.100.1", "proto=https", "198.51.100.1", DisplayName = "Forwarded tells only the protocol")]
    [DataRow("10.0.0.1", null, "for=1.2.3.4;x=\", for=198.51.100.1", "10.0.0.1", DisplayName = "the client hides what the proxy appended")]
    [DataRow("10.0.0.1", null, "for=1.2.3.4;x=\", for=\"[2001:db8::1]\"", "10.0.0.1", DisplayName = "the client hides a quoted address")]
    [DataRow("10.0.0.1", "unknown", null, "10.0.0.1", DisplayName = "unreadable")]
    public void ClientAddress_ComesFromTheTrustedProxy(string remote, string? xForwardedFor, string? forwarded, string expected)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        if (xForwardedFor is not null)
        {
            context.Request.Headers["X-Forwarded-For"] = xForwardedFor;
        }

        if (forwarded is not null)
        {
            context.Request.Headers["Forwarded"] = forwarded;
        }

        Assert.AreEqual(expected, SmpClientAddress.Get(context, [System.Net.IPNetwork.Parse("10.0.0.0/8")])!.ToString());
    }

    private static object NewUser(string name, params string[] groupIds)
        => new { userName = name, email = name, firstName = "First", lastName = "", description = "", locale = "en_US", disabled = false, groupIds, password = NewPassword };

    private static string[] Texts(JsonNode? list) => [.. list!.AsArray().Select(x => (string)x!)];

    private static async Task<string> VersionAsync(AdminApiClient admin, string groupId) => (string)(await admin.GetAsync("/api/user-groups/" + groupId))["version"]!;

    private static JsonObject Change(JsonNode user)
        => new(new[] { "version", "userName", "email", "firstName", "lastName", "description", "locale", "disabled", "groupIds" }.Select(n => KeyValuePair.Create(n, user[n]?.DeepClone())));

    private async Task<AdminApiClient> AdminAsync()
    {
        var browser = new AdminApiClient(Host.Client);
        await browser.LoginAsync(AdminName);
        return browser;
    }
}
