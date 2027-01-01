using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Tests;

/// <summary>
/// ASP.NET Core Identity on the tables of phoss-SMP. The stored values of the tests of taken-over data were made by the
/// Java libraries of phoss-SMP.
/// </summary>
[TestClass]
public sealed class SecurityStoreTests : DatabaseTestBase
{
    private const string Password = "Secret-Pass1";
    private const string Unicode = "Příliš žluťoučký kůň 🐎";
    private const string Totp = "WI7OV26HXZSSZKKROOTN2LJTGCM6SRIO";

    private const string PhossTokens = """
        [{"token":"oldtoken/+x==","notbefore":"2026-01-02T03:04:05.678","notafter":"2026-02-03T04:05:06","revocation":{"revoked":true,"userid":"admin","dt":"2026-02-03T04:05:06","reason":"lost \"it\""}},{"token":"activetoken/+xV3kezgxdVyCsMOKwTEzUxD17cu78FmAC0dO9OMLjPBHe5RAk+bO6inUFyKrVw6zVeplafWHJxEvFQIkhL8pmK/4c","notbefore":"2026-06-30T22:54:46.61628892","revocation":{"revoked":false}}]
        """;

    private const string PhossToken = "activetoken/+xV3kezgxdVyCsMOKwTEzUxD17cu78FmAC0dO9OMLjPBHe5RAk+bO6inUFyKrVw6zVeplafWHJxEvFQIkhL8pmK/4c";

    private ApiTokenManager Tokens => Db.Get<ApiTokenManager>();

    [TestInitialize]
    public async Task CreatePredefinedAsync() => await Db.Get<SmpUserGroups>().CreatePredefinedAsync();

    // ---- data of phoss-SMP

    [TestMethod]
    [DataRow("PBKDF2_SHA256_100000_48", "2a3beff6580785d0691d70b46e3838f48e9f932ec787b181253cda2ee6ceb635", "55741cf140611615e3a9ca3ca5536d674bd552c7b238401ac31e721690b5770004388312a9c488b5b8d568505beda61c", "password")]
    [DataRow("PBKDF2_SHA256_100000_48", "659e1ac865655dee972de4913dc4d4212c97c4faf6c72df5367ed92b74a37675", "eff41515e6970395b317c1ca34cb5cc17f1172dbd64b8ab4a20a3dd74a2904b6e391d78271bb76feed00535dcc92e40e", Unicode)]
    [DataRow("PBKDF2_SHA256_1000_48", "abdbfd67fc05bf70c71f35a0242e84932aaf74d171e0e46b8fe0c5c5a5133298", "4354e3eb3bc6bbb1cf18a1c58ef850c81a232c005924e412d5ae7fbc7c25e31630d03309fa11c9fe7fc628b3cfd31f10", "password")]
    [DataRow("PBKDF2_SHA256_1000_48", "82f4a2fa074e3017fbafd8ec48f6bb13a8fe2ab90f7e5b508510bb028fa7ce79", "d1d1bf924bc901636da5c1b4d7d6be14890464d804b6442165f891631a779ba62e8f6eeb61a431974ffb06399901287a", Unicode)]
    [DataRow("PBKDF2_1000_48", "b9cac69fca00f9ea90903c4cc3aff148a83defc77b62f7500d8a9d90f78c5397", "b506a29ab277f9863ffffe66515200c348d69f408b7426779107922d408de06b452042c504f0b258136cc8c714e4316e", "password")]
    [DataRow("PBKDF2_1000_48", "6b2817be12d491823f3753e4f7af4e9c02bac62730401b2d45ea0faafedc9ab7", "4fc94a8acf8ffcb0e2c7b4cb73869efc5839f0b26b05f005a763f2388bd5012a7e6da19cb9002ba3040f273b710c4089", Unicode)]
    [DataRow("SHA-512", "7de0c1fac6584b573f0e7245837640997e12145999bfd8eb07c8f2d70d34bc10", "b109f3bbbc244eb82441917ed06d618b9008dd09b3befd1b5e07394c706a8bb980b1d7785e5976ec049b46df5f1326af5a2ea6d103fd07c95385ffab0cacbc86", "password")]
    public async Task Password_OfPhossSmp_IsAcceptedAndStoredAnew(string algorithm, string salt, string hash, string password)
    {
        await InsertPhossUserAsync("100", "old@example.org", algorithm, salt, hash);
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByNameAsync("old@example.org"))!;
            Assert.IsFalse(await users.CheckPasswordAsync(user, password + "x"));
            Assert.IsTrue(await users.CheckPasswordAsync(user, password));
        });

        var row = (await Db.QueryAsync("SELECT pwalgo || '|' || pwsalt || '|' || pwhash FROM smp_secuser")).Single().Split('|');
        Assert.AreEqual("PBKDF2_SHA256_100000_48", row[0]);
        if (algorithm == row[0])
        {
            Assert.AreEqual(hash, row[2], "nothing to store anew");
        }
        else
        {
            Assert.AreNotEqual(hash, row[2]);
            Assert.AreEqual(64, row[1].Length);
            Assert.AreEqual(96, row[2].Length);
        }

        await WithUsersAsync(async users => Assert.IsTrue(await users.CheckPasswordAsync((await users.FindByIdAsync("100"))!, password)));
    }

    [TestMethod]
    public async Task User_OfPhossSmp_KeepsItsDataAndAttributes()
    {
        await InsertPhossUserAsync("admin", "Admin@helger.com", attributes: """{"b/x":"1","a":"ž/\"'<>\n"}""");
        await Db.ExecuteAsync("UPDATE smp_secusergroup SET userids = '[\"admin\",\"100/1\"]' WHERE id = 'ugadmin'");
        string stamp = null!;
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByNameAsync("admin@HELGER.com"))!;
            stamp = await users.GetSecurityStampAsync(user);
            Assert.IsNotEmpty(stamp);
            CollectionAssert.AreEquivalent(new[] { SmpRoles.Administrator, SmpRoles.Config, SmpRoles.WritableRestApi }, (await users.GetRolesAsync(user)).ToArray());
            user.FirstName = "Ada";
            Success(await users.UpdateAsync(user));
        });

        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByIdAsync("admin"))!;
            Assert.AreEqual("Ada", user.FirstName);
            Assert.AreEqual(stamp, await users.GetSecurityStampAsync(user), "the stamp of a user without one does not change by itself");
            Assert.AreEqual("1", SmpAttributes.Get(user.Attributes, "b/x"));
            Assert.AreEqual("ž/\"'<>\n", SmpAttributes.Get(user.Attributes, "a"));
            Success(await users.ChangePasswordAsync(user, "password", Password));
            Assert.AreNotEqual(stamp, await users.GetSecurityStampAsync(user));
        });
    }

    [TestMethod]
    public async Task Users_WhoseNamesDifferInCase_LogInWithTheirExactName()
    {
        await InsertPhossUserAsync("1", "Anna");
        await InsertPhossUserAsync("2", "anna");
        await InsertPhossUserAsync("3", "gone", deleted: true);
        await WithUsersAsync(async users =>
        {
            Assert.AreEqual("1", (await users.FindByNameAsync("Anna"))!.Id);
            Assert.AreEqual("2", (await users.FindByNameAsync("anna"))!.Id);
            Assert.IsNull(await users.FindByNameAsync("ANNA"), "never one of several by chance");
            Assert.IsNull(await users.FindByNameAsync("gone"));

            // both can still be changed
            var user = (await users.FindByIdAsync("2"))!;
            user.LastName = "B";
            Success(await users.UpdateAsync(user));
        });
    }

    [TestMethod]
    public async Task Token_OfPhossSmp_IsAcceptedUntilRevoked()
    {
        await InsertPhossUserAsync("admin", "admin");
        await Db.ExecuteAsync($"INSERT INTO smp_secusertoken (id, creationdt, userid, attrs, accesstokens) VALUES ('5', '2026-01-02 03:04:05', 'admin', '{{\"x\":\"y\"}}', '{PhossTokens.Trim()}')");

        Assert.IsNull(await Tokens.FindValidAsync("oldtoken/+x=="), "only the last one counts");
        Assert.IsNull(await Tokens.FindValidAsync("activetoken"), "no part of a token");
        Assert.IsNull(await Tokens.FindValidAsync("revoked"));
        var found = await Tokens.FindValidAsync(PhossToken);
        Assert.AreEqual("admin", found?.UserId);
        var token = (await Tokens.GetAsync("5"))!;
        Assert.AreEqual(Db.Clock.Now, token.LastUsedDateTime);
        Assert.AreEqual(new DateTimeOffset(2026, 6, 30, 22, 54, 46, TimeSpan.Zero).AddTicks(6162889), token.NotBeforeDateTime);

        Db.Clock.Advance();
        Assert.IsTrue(await Tokens.RevokeAsync("5"));
        Assert.IsFalse(await Tokens.RevokeAsync("5"));
        Assert.IsNull(await Tokens.FindValidAsync(PhossToken));
        Assert.AreEqual(Db.Clock.Now.AddTicks(-(Db.Clock.Now.Ticks % 10)), (await Tokens.GetAsync("5"))!.RevocationDateTime);
        var stored = (await Db.QueryAsync("SELECT accesstokens::json #>> '{0,revocation,reason}' || '|' || (accesstokens::json #>> '{1,revocation,revoked}') || '|' || (attrs::json ->> 'x') FROM smp_secusertoken")).Single();
        Assert.AreEqual("lost \"it\"|true|y", stored);
    }

    [TestMethod]
    [DataRow("""[]""")]
    [DataRow("""not json: "t" """)]
    [DataRow("""[{"token":"t","notbefore":"2026-01-01T00:00:00","notafter":"soon","revocation":{"revoked":false}}]""")]
    [DataRow("""[{"token":"t","notbefore":"2026-01-01T00:00:00"}]""")]
    [DataRow("""[{"token":"t","notbefore":"2027-01-01T00:00:00","revocation":{"revoked":false}}]""")]
    [DataRow("""[{"token":"t","notbefore":"2026-01-01T00:00:00","notafter":"2026-07-01T10:20:30","revocation":{"revoked":false}}]""")]
    [DataRow("""[{"token":"t","notbefore":"2026-01-01T00:00:00","revocation":{"revoked":true}}]""")]
    [DataRow("""[{"token":"t","notbefore":"2026-01-01T00:00:00","revocation":{"revoked":false}},{"token":"u","notbefore":"2026-01-01T00:00:00","revocation":{"revoked":false}}]""")]
    public async Task Token_DamagedOrNotValid_IsRefused(string stored)
    {
        await InsertPhossUserAsync("admin", "admin");
        await Db.ExecuteAsync($"INSERT INTO smp_secusertoken (id, userid, accesstokens) VALUES ('5', 'admin', '{stored}')");
        Assert.IsNull(await Tokens.FindValidAsync("t"));
        Assert.HasCount(1, await Tokens.GetAllOfUserAsync("admin"));
    }

    // ---- API tokens

    [TestMethod]
    public async Task Token_StoresOnlyAHash_WhichIsNoToken()
    {
        var id = await CreateUserAsync("a");
        var (token, secret) = await Tokens.CreateAsync(id, " ci ", Db.Clock.Now.AddDays(1));
        Assert.AreEqual("ci", token.Description);
        var stored = (await Db.QueryAsync("SELECT accesstokens::json #>> '{0,token}' FROM smp_secusertoken")).Single();
        StringAssert.StartsWith(stored, SmpAccessTokens.HashMarker);
        Assert.IsNull(await Tokens.FindValidAsync(stored));
        Assert.AreEqual(token.Id, (await Tokens.FindValidAsync(secret))?.Id);

        Db.Clock.Now = Db.Clock.Now.AddDays(1);
        Assert.IsNull(await Tokens.FindValidAsync(secret));
    }

    [TestMethod]
    public async Task Token_Deleted_StaysAsARow()
    {
        var id = await CreateUserAsync("a");
        var (token, secret) = await Tokens.CreateAsync(id);
        Assert.IsTrue(await Tokens.DeleteAsync(token.Id));
        Assert.IsFalse(await Tokens.DeleteAsync(token.Id));
        Assert.IsNull(await Tokens.FindValidAsync(secret));
        Assert.IsNull(await Tokens.GetAsync(token.Id));
        Assert.IsEmpty(await Tokens.GetAllOfUserAsync(id));
        Assert.AreEqual("1", (await Db.QueryAsync("SELECT count(*) FROM smp_secusertoken WHERE deletedt IS NOT NULL")).Single());
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => Tokens.CreateAsync("nobody"));
    }

    [TestMethod]
    public async Task Token_UsedByManyAtOnce_WhileRevoked_StaysRevoked()
    {
        var (token, secret) = await Tokens.CreateAsync(await CreateUserAsync("a"));
        var uses = Enumerable.Range(0, 8).Select(_ => Tokens.FindValidAsync(secret)).ToArray();
        Assert.IsTrue(await Tokens.RevokeAsync(token.Id));
        await Task.WhenAll(uses);
        Assert.IsNull(await Tokens.FindValidAsync(secret));
        Assert.IsTrue((await Tokens.GetAsync(token.Id))!.Revoked);
    }

    // ---- users and roles

    [TestMethod]
    public async Task Predefined_AreCreatedOnce_AndAGroupKeepsWhatItHas()
    {
        await Db.ExecuteAsync("DELETE FROM smp_secrole; DELETE FROM smp_secusergroup WHERE id <> 'ugadmin'; UPDATE smp_secusergroup SET name = 'Admins', userids = '[\"7\"]', roleids = '[\"config\",\"own\"]'");
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Db.Get<SmpUserGroups>().CreatePredefinedAsync()));
        Assert.AreEqual("3", (await Db.QueryAsync("SELECT count(*) FROM smp_secrole")).Single());
        CollectionAssert.AreEqual(
            new[] { """ugadmin Admins ["7"] ["config","own","radmin","writablerestapi"]""", """ugconfig Config user - ["config"]""", """ugwritablerestapi Writable REST API users - ["writablerestapi"]""" },
            await Db.QueryAsync("SELECT id || ' ' || name || ' ' || coalesce(userids, '-') || ' ' || roleids FROM smp_secusergroup ORDER BY id"));
    }

    [TestMethod]
    public async Task Role_IsGivenByTheUserGroup()
    {
        var id = await CreateUserAsync("a");
        var other = await CreateUserAsync("b");
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByIdAsync(id))!;
            Success(await users.AddToRoleAsync(user, SmpRoles.Config));
            CollectionAssert.AreEqual(new[] { SmpRoles.Config }, (await users.GetRolesAsync(user)).ToArray());
            Success(await users.AddToRoleAsync(user, SmpRoles.Administrator));
            Assert.IsTrue(await users.IsInRoleAsync(user, SmpRoles.WritableRestApi));
            Assert.AreEqual(id, (await users.GetUsersInRoleAsync(SmpRoles.Administrator)).Single().Id);
            Assert.AreEqual(SmpUserStore.LastAdministratorCode, (await users.RemoveFromRoleAsync(user, SmpRoles.Administrator)).Errors.Single().Code);
            Success(await users.AddToRoleAsync((await users.FindByIdAsync(other))!, SmpRoles.Administrator));
            Success(await users.RemoveFromRoleAsync(user, SmpRoles.Administrator));
            Assert.IsFalse(await users.IsInRoleAsync(user, SmpRoles.Administrator));
            Assert.IsFalse(await users.IsInRoleAsync(user, SmpRoles.WritableRestApi));
            Assert.IsTrue(await users.IsInRoleAsync(user, SmpRoles.Config));
            Assert.IsFalse((await users.AddToRoleAsync(user, "unknown")).Succeeded);
        });
        Assert.AreEqual($"[\"{id}\"]", (await Db.QueryAsync("SELECT userids FROM smp_secusergroup WHERE id = 'ugconfig'")).Single());
        Assert.AreEqual($"[\"{other}\"]", (await Db.QueryAsync("SELECT userids FROM smp_secusergroup WHERE id = 'ugadmin'")).Single());
    }

    [TestMethod]
    public async Task Role_NamedAdministrator_OfAnotherGroup_MakesNoAdministrator()
    {
        var id = await CreateUserAsync("a");
        await Db.ExecuteAsync($"INSERT INTO smp_secrole (id, name) VALUES ('77', 'administrator'); INSERT INTO smp_secusergroup (id, name, userids, roleids) VALUES ('78', 'x', '[\"{id}\"]', '[\"77\"]')");
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByIdAsync(id))!;
            Assert.IsFalse(await users.IsInRoleAsync(user, SmpRoles.Administrator));
            Assert.IsEmpty(await users.GetRolesAsync(user));
        });
    }

    [TestMethod]
    public async Task UserName_IsTakenOnce_AlsoByNodesAtOnceAndByDeletedUsers()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => TryCreateAsync(i % 2 == 0 ? "same@example.org" : "SAME@example.org")));
        Assert.AreEqual(1, results.Count(r => r.Succeeded));
        await WithUsersAsync(async users => Success(await users.DeleteAsync((await users.FindByNameAsync("same@example.org"))!)));
        await WithUsersAsync(async users => Assert.IsNull(await users.FindByNameAsync("same@example.org")));
        Assert.IsFalse((await TryCreateAsync("same@example.org")).Succeeded);
        Assert.AreEqual("1", (await Db.QueryAsync("SELECT count(*) FROM smp_secuser WHERE deletedt IS NOT NULL AND deleteuserid IS NOT NULL")).Single());
    }

    [TestMethod]
    public async Task User_ChangedElsewhere_IsNotOverwritten()
    {
        var id = await CreateUserAsync("a");
        await WithUsersAsync(async users =>
        {
            var first = (await users.FindByIdAsync(id))!;
            var second = (await users.FindByIdAsync(id))!;
            first.Disabled = true;
            Success(await users.UpdateAsync(first));
            second.FirstName = "x";
            Assert.AreEqual("ConcurrencyFailure", (await users.UpdateAsync(second)).Errors.Single().Code);
            Assert.AreEqual("ConcurrencyFailure", (await users.DeleteAsync(second)).Errors.Single().Code);
            first.LastName = "y";
            Success(await users.UpdateAsync(first));
        });
        Assert.AreEqual("true|NULL|y", (await Db.QueryAsync("SELECT disabled || '|' || coalesce(firstname, 'NULL') || '|' || lastname FROM smp_secuser")).Single());
    }

    [TestMethod]
    public async Task Lockout_CountsAndEnds()
    {
        var id = await CreateUserAsync("a");
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByIdAsync(id))!;
            for (var i = 0; i < users.Options.Lockout.MaxFailedAccessAttempts; i++)
            {
                Assert.IsFalse(await users.IsLockedOutAsync(user));
                Success(await users.AccessFailedAsync(user));
            }
        });
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByIdAsync(id))!;
            Assert.IsTrue(await users.IsLockedOutAsync(user));
            Assert.IsNull(user.LastModificationDateTime, "a login is no change of the user");
            Success(await users.SetLockoutEndDateAsync(user, null));
            Assert.IsFalse(await users.IsLockedOutAsync(user));
        });
    }

    [TestMethod]
    public async Task Lockout_CountsFailedLoginsAtTheSameTime()
    {
        var id = await CreateUserAsync("a");
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => WithUsersAsync(async users => Success(await users.AccessFailedAsync((await users.FindByIdAsync(id))!)))));
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByIdAsync(id))!;
            Assert.AreEqual(4, await users.GetAccessFailedCountAsync(user));
            var outdated = (await users.FindByIdAsync(id))!;
            Success(await users.AccessFailedAsync(user));
            Assert.IsTrue(await users.IsLockedOutAsync(user));
            user.FirstName = "x";
            Success(await users.UpdateAsync(user));
            Success(await users.ResetAccessFailedCountAsync(outdated));
            outdated.FirstName = "y";
            Assert.IsFalse((await users.UpdateAsync(outdated)).Succeeded);
        });
    }

    [TestMethod]
    [DataRow("İpek", null)]
    [DataRow("Žofie", "C")]
    [DataRow("Žofie", "C.UTF-8")]
    public async Task UserName_ThatTheDatabaseLowersOtherwise_IsFoundAndTakenOnce(string name, string? characters)
    {
        await using var database = await TestDatabase.CreateAsync(characters: characters);
        await using var scope = database.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        Success(await users.CreateAsync(new SmpUser { UserName = name, Email = name }, Password));
        Assert.IsNotNull(await users.FindByNameAsync(name));
        Assert.IsNotNull(await users.FindByEmailAsync(name));
        Assert.IsFalse((await users.CreateAsync(new SmpUser { UserName = name }, Password)).Succeeded);
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<SmpRole>>();
        Success(await roles.CreateAsync(new SmpRole(name)));
        Assert.IsNotNull(await roles.FindByNameAsync(name));
        Assert.IsFalse((await roles.CreateAsync(new SmpRole(name))).Succeeded);
    }

    [TestMethod]
    public async Task User_SavedAgain_WithFinerTimes_IsNoChange()
    {
        Db.Clock.Now = Db.Clock.Now.AddTicks(7);
        await WithUsersAsync(async users =>
        {
            var user = new SmpUser { UserName = "a" };
            Success(await users.CreateAsync(user, Password));
            Success(await users.AddToRoleAsync(user, SmpRoles.Config));
        });
        Assert.AreEqual("NULL", (await Db.QueryAsync("SELECT lastmoddt FROM smp_secuser")).Single());
        Assert.IsFalse((await Db.GetAuditAsync()).Any(a => a.Contains("set-all", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Role_ChangedElsewhere_IsNotOverwritten()
    {
        await using var scope = Db.Services.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<SmpRole>>();
        Success(await roles.CreateAsync(new SmpRole("r")));
        var first = (await roles.FindByNameAsync("r"))!;
        var second = (await roles.FindByNameAsync("R"))!;
        first.Description = "1";
        Success(await roles.UpdateAsync(first));
        first.Description = "2";
        Success(await roles.UpdateAsync(first));
        second.Description = "3";
        Assert.AreEqual("ConcurrencyFailure", (await roles.UpdateAsync(second)).Errors.Single().Code);
        Assert.IsFalse((await roles.DeleteAsync(second)).Succeeded);
        Assert.AreEqual("2", (await roles.FindByNameAsync("r"))!.Description);
        Success(await roles.DeleteAsync(first));
    }

    [TestMethod]
    public async Task Role_IsGivenByThePredefinedGroupFirst()
    {
        var id = await CreateUserAsync("a");
        await Db.ExecuteAsync("INSERT INTO smp_secusergroup (id, name, roleids) VALUES ('100', 'x', '[\"config\"]')");
        await WithUsersAsync(async users => Success(await users.AddToRoleAsync((await users.FindByIdAsync(id))!, SmpRoles.Config)));
        Assert.AreEqual("ugconfig", (await Db.QueryAsync("SELECT id FROM smp_secusergroup WHERE userids IS NOT NULL")).Single());
    }

    // ---- two-factor logins

    [TestMethod]
    [DataRow(58_000_000L, "840028")]
    [DataRow(59_200_000L, "543410")]
    public async Task Totp_OfPhossSmp_AcceptsACodeOnce(long slot, string code)
    {
        await InsertPhossUserAsync("admin", "admin");
        await Db.ExecuteAsync($"INSERT INTO smp_sectotp (userid, secret, enabled, regdt) VALUES ('admin', '{Totp}', true, '2026-01-01')");
        Db.Clock.Now = DateTimeOffset.FromUnixTimeSeconds((slot + 2) * SmpTotp.PeriodSeconds);
        Assert.IsFalse(await VerifyAsync(code), "too late");
        Db.Clock.Now = DateTimeOffset.FromUnixTimeSeconds((slot + 1) * SmpTotp.PeriodSeconds);

        // sent to several nodes at once
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => VerifyAsync(code)));
        Assert.AreEqual(1, results.Count(r => r));
        Assert.IsFalse(await VerifyAsync(code));
        Assert.AreEqual(slot.ToString(CultureInfo.InvariantCulture), (await Db.QueryAsync("SELECT lastslot FROM smp_sectotp")).Single());
        Assert.IsTrue(await VerifyAsync(SmpTotp.ComputeCode(Totp, slot + 1)!), "the next code");
    }

    [TestMethod]
    public async Task RecoveryCode_OfPhossSmp_IsAcceptedOnce()
    {
        await InsertPhossUserAsync("admin", "admin");
        await Db.ExecuteAsync($"""
            INSERT INTO smp_sectotp (userid, secret, enabled, regdt, reccodes) VALUES ('admin', '{Totp}', true, '2026-01-01',
            '88e75d00a451fe64db191d50e4d9c81abf2cc62536873f65a4769df7494874bc7dbe7fc98e7a7ae09f3b96e550baec629760fc8d043b45e11359fd698d4b87b8' || chr(10) ||
            'd3fe8ffeee651a1b3bcbee51573601cdee7241fa8fd785f373f45ae28f1e8c5498c11356d03a316fc6f39675dd2f866c5e2c81e93e5bafb0bbabd88daf504336')
            """);
        Assert.IsFalse(await RedeemAsync("aaaa-bbbb-cccc-dddd"));
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RedeemAsync("juh4-e84p-gvh1-porp")));
        Assert.AreEqual(1, results.Count(r => r));
        Assert.IsTrue(await RedeemAsync("HAOOF4YS2YAU4U7Q"));
        Assert.AreEqual("NULL", (await Db.QueryAsync("SELECT reccodes FROM smp_sectotp")).Single());
    }

    [TestMethod]
    public async Task TwoFactor_IsSetUpConfirmedAndTurnedOff()
    {
        var id = await CreateUserAsync("a");
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByIdAsync(id))!;
            Assert.IsFalse((await users.SetTwoFactorEnabledAsync(user, true)).Succeeded, "no key yet");
            Success(await users.ResetAuthenticatorKeyAsync(user));
            Assert.IsFalse(await users.GetTwoFactorEnabledAsync(user));
            var key = (await users.GetAuthenticatorKeyAsync(user))!;
            var code = SmpTotp.ComputeCode(key, SmpTotp.GetTimeSlot(Db.Clock.Now))!;
            Assert.IsTrue(await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code));
            Success(await users.SetTwoFactorEnabledAsync(user, true));
            Assert.IsTrue(await users.GetTwoFactorEnabledAsync(user));
            var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.ToArray();
            Assert.HasCount(10, codes);
            Assert.AreEqual(10, await users.CountRecoveryCodesAsync(user));
            Success(await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[3]));
            Assert.IsFalse((await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[3])).Succeeded);
            Assert.AreEqual(9, await users.CountRecoveryCodesAsync(user));

            // a new key ends the old one with its codes
            Success(await users.ResetAuthenticatorKeyAsync(user));
            Assert.AreEqual(0, await users.CountRecoveryCodesAsync(user));
            Assert.IsFalse(await users.GetTwoFactorEnabledAsync(user));
        });
        var audit = string.Join('\n', await Db.GetAuditAsync());
        StringAssert.Contains(audit, "SmpUserTotp");
        Assert.IsFalse(audit.Contains(Password, StringComparison.Ordinal));
    }

    private static void Success(IdentityResult result) => Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Code + " " + e.Description)));

    /// <summary>Runs with the user manager of a request.</summary>
    private async Task WithUsersAsync(Func<UserManager<SmpUser>, Task> action)
    {
        await using var scope = Db.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>());
    }

    private async Task<IdentityResult> TryCreateAsync(string name)
    {
        IdentityResult result = null!;
        await WithUsersAsync(async users => result = await users.CreateAsync(new SmpUser { UserName = name }, Password));
        return result;
    }

    private async Task<string> CreateUserAsync(string name)
    {
        Success(await TryCreateAsync(name));
        await using var db = await Db.OpenAsync();
        return (await db.Users.SingleAsync(u => u.UserName == name)).Id;
    }

    private async Task<bool> VerifyAsync(string code)
    {
        var valid = false;
        await WithUsersAsync(async users => valid = await users.VerifyTwoFactorTokenAsync((await users.FindByIdAsync("admin"))!, TokenOptions.DefaultAuthenticatorProvider, code));
        return valid;
    }

    private async Task<bool> RedeemAsync(string code)
    {
        var valid = false;
        await WithUsersAsync(async users => valid = (await users.RedeemTwoFactorRecoveryCodeAsync((await users.FindByIdAsync("admin"))!, code)).Succeeded);
        return valid;
    }

    /// <summary>A user as phoss-SMP stores it, of the password "password" unless given.</summary>
    private Task InsertPhossUserAsync(
        string id,
        string name,
        string algorithm = "PBKDF2_SHA256_1000_48",
        string salt = "abdbfd67fc05bf70c71f35a0242e84932aaf74d171e0e46b8fe0c5c5a5133298",
        string hash = "4354e3eb3bc6bbb1cf18a1c58ef850c81a232c005924e412d5ae7fbc7c25e31630d03309fa11c9fe7fc628b3cfd31f10",
        string? attributes = null,
        bool deleted = false)
        => Db.ExecuteAsync($"""
            INSERT INTO smp_secuser (id, creationdt, creationuserid, loginname, pwalgo, pwsalt, pwhash, logincount, failedlogins, disabled, attrs, deletedt)
            VALUES ('{id}', '2026-01-02 03:04:05', '$SYSTEM$', '{name}', '{algorithm}', '{salt}', '{hash}', 3, 0, false,
            {(attributes is null ? "NULL" : "'" + attributes.Replace("'", "''", StringComparison.Ordinal) + "'")}, {(deleted ? "now()" : "NULL")})
            """);
}
