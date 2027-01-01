// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

/// <summary>How the server serves the files of the web application of the administration.</summary>
[TestClass]
public class WebApplicationTests
{
    private readonly string _webRoot = Directory.CreateTempSubdirectory("xena-smp-web").FullName;

    private static string ConnectionString => "Host=localhost;Database=unused";

    [TestCleanup]
    public void DeleteFiles() => Directory.Delete(_webRoot, true);

    [TestMethod]
    public async Task Files_AreServedWithTheirHeaders()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "admin", "assets"));
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "admin", "index.html"), "<!doctype html>start");
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "admin", "assets", "a-1.js"), "1");
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "secret.txt"), "secret");
        await using var host = await SmpTestHost.StartAsync(ConnectionString, pathBase: "/smp", webRoot: _webRoot);

        foreach (var (path, target) in new[] { ("/", "public/"), ("/admin", "admin/"), ("/smp/", "public/"), ("/smp/admin", "admin/"), ("/smp/public", "public/") })
        {
            using var redirect = await host.Client.GetAsync(path);
            Assert.AreEqual(HttpStatusCode.Found, redirect.StatusCode, path);
            Assert.AreEqual(target, redirect.Headers.Location!.OriginalString);
        }

        foreach (var path in new[] { "/admin/", "/smp/admin/", "/admin/index.html" })
        {
            using var index = await host.Client.GetAsync(path);
            Assert.AreEqual("<!doctype html>start", await index.Content.ReadAsStringAsync(), path);
            Assert.AreEqual("text/html", index.Content.Headers.ContentType!.MediaType);
            Assert.AreEqual("no-cache", index.Headers.CacheControl!.ToString());
            Assert.Contains("script-src 'self'", index.Headers.GetValues("Content-Security-Policy").Single());
            Assert.AreEqual("nosniff", index.Headers.GetValues("X-Content-Type-Options").Single());
        }

        using var asset = await host.Client.GetAsync("/admin/assets/a-1.js");
        Assert.AreEqual("text/javascript", asset.Content.Headers.ContentType!.MediaType);
        Assert.Contains("immutable", asset.Headers.CacheControl!.ToString());

        foreach (var path in new[] { "/admin/assets/a-2.js", "/admin/../secret.txt", "/admin/%2e%2e/secret.txt", "/admin/nothing" })
        {
            using var missing = await host.Client.GetAsync(path);
            Assert.AreNotEqual(HttpStatusCode.OK, missing.StatusCode, path);
        }

        using var post = await host.Client.PostAsync("/admin/", null);
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, post.StatusCode);
    }

    [TestMethod]
    public async Task WithoutTheWebApplication_ItSaysSo()
    {
        await using var host = await SmpTestHost.StartAsync(ConnectionString, webRoot: _webRoot);
        using var response = await host.Client.GetAsync("/admin/");
        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("SkipWebApplication", await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task ReadOnlyNode_HasNone()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "admin"));
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "admin", "index.html"), "start");
        await using var host = await SmpTestHost.StartAsync(ConnectionString, new Dictionary<string, string?> { ["Smp:ReadOnly"] = "true" }, webRoot: _webRoot);
        using var response = await host.Client.GetAsync("/admin/");
        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<(string Html, HttpResponseMessage Response)> GetPublicPageAsync(SmpTestHost host)
    {
        var response = await host.Client.GetAsync("/public/");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadAsStringAsync(), response);
    }

    [TestMethod]
    [DataRow("42", "1.2.3+0123456789abcdef", "42")]
    [DataRow(" ", "1.2.3+0123456789abcdef", "01234567")]
    [DataRow(null, "1.2.3", null)]
    public void BuildNumber_IsThatOfTheBuildOrItsCommit(string? number, string version, string? expected) => Assert.AreEqual(expected, SmpBuild.GetNumber(number, version));

    [TestMethod]
    public async Task PublicPage_TellsWhatTheConfigurationSays()
    {
        await using (var host = await SmpTestHost.StartAsync(ConnectionString))
        {
            var (html, response) = await GetPublicPageAsync(host);
            Assert.Contains("Peppol SMP 1 REST API", html);
            Assert.DoesNotContain("admin", html);
            Assert.DoesNotContain("Log in", html);
            Assert.Contains("Xena.Smp " + SmpBuild.Text + " with", html);
            Assert.Contains("href=\"favicon.svg\"", html);
            using var icon = await host.Client.GetAsync("/public/favicon.svg");
            Assert.AreEqual("image/svg+xml", icon.Content.Headers.ContentType!.MediaType);
            Assert.StartsWith("<svg", await icon.Content.ReadAsStringAsync());
            Assert.Contains("../public/favicon.svg", await host.Client.GetStringAsync(Xena.Smp.Server.Rest.SmpApiReference.PagePath + "/"));
            Assert.Contains("github.com/vrbyjimmy/Xena.Smp", html);
            Assert.Contains("Created by", html);
            Assert.DoesNotContain("test system", html);
            Assert.DoesNotContain("Imprint", html);
            Assert.DoesNotContain("<img", html);
            Assert.DoesNotContain("report-uri", response.Headers.GetValues("Content-Security-Policy").Single());
            using var css = await host.Client.GetAsync("/public/style.css");
            Assert.AreEqual("text/css", css.Content.Headers.ContentType!.MediaType);
            using var logo = await host.Client.GetAsync("/public/logo");
            Assert.AreEqual(HttpStatusCode.NotFound, logo.StatusCode);
            using var report = await host.Client.PostAsync("/smp-cspreporting", new StringContent("{}"));
            Assert.AreNotEqual(HttpStatusCode.NoContent, report.StatusCode);
            var application = System.Text.Json.Nodes.JsonNode.Parse(await host.Client.GetStringAsync("/api/application"))!;
            Assert.AreEqual("Xena.Smp", (string?)application["name"]);
            Assert.AreEqual(SmpBuild.Version, (string?)application["version"]);
            Assert.AreEqual(SmpBuild.Number, (string?)application["build"]);
            Assert.IsTrue((bool)application["twoFactorEnabled"]!);
        }

        var file = Path.Combine(_webRoot, "logo.svg");
        await File.WriteAllTextAsync(file, "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        await using var other = await SmpTestHost.StartAsync(ConnectionString, new Dictionary<string, string?>
        {
            ["Smp:ReadOnly"] = "true",
            ["Smp:RestType"] = "bdxr2",
            ["Smp:IdentifierType"] = "bdxr2",
            ["Smp:Appearance:ApplicationName"] = "My <SMP>",
            ["Smp:Appearance:TestVersion"] = "true",
            ["Smp:Appearance:LogoPath"] = file,
            ["Smp:Appearance:ShowSource"] = "false",
            ["Smp:Appearance:ShowAuthor"] = "false",
            ["Smp:Appearance:ShowApplicationName"] = "false",
            ["Smp:Appearance:ImprintText"] = "Who \"we\" are",
            ["Smp:Appearance:ImprintUrl"] = "https://example.org/?a=1&b=2",
            ["Smp:Appearance:ImprintInNewTab"] = "true",
            ["Smp:Administration:ContentSecurity:ReportOnly"] = "true",
            ["Smp:Administration:ContentSecurity:ReportingEnabled"] = "true",
        });
        {
            var (html, response) = await GetPublicPageAsync(other);
            Assert.Contains("<strong>My &lt;SMP&gt;</strong>", html);
            Assert.Contains("<title>My &lt;SMP&gt;</title>", html);
            Assert.Contains("<img src=\"../public/logo\"", html);
            Assert.Contains("OASIS BDXR SMP 2", html);
            Assert.Contains("test system", html);
            Assert.DoesNotContain("../admin/", html);
            Assert.DoesNotContain("github.com", html);
            Assert.DoesNotContain("Created by", html);
            Assert.Contains("<a href=\"https://example.org/?a=1&amp;b=2\" target=\"_blank\" rel=\"noopener noreferrer\">Who &quot;we&quot; are</a>", html);
            Assert.IsFalse(response.Headers.Contains("Content-Security-Policy"));
            Assert.Contains("report-uri /smp-cspreporting", response.Headers.GetValues("Content-Security-Policy-Report-Only").Single());
            using var logo = await other.Client.GetAsync("/public/logo");
            Assert.AreEqual("image/svg+xml", logo.Content.Headers.ContentType!.MediaType);
            Assert.Contains("sandbox", logo.Headers.GetValues("Content-Security-Policy").Single());
            using var report = await other.Client.PostAsync("/smp-cspreporting", new StringContent("{}"));
            Assert.AreEqual(HttpStatusCode.NoContent, report.StatusCode);
        }
    }
}
