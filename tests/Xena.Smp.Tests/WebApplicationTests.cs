// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;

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

        foreach (var path in new[] { "/", "/admin", "/smp/", "/smp/admin" })
        {
            using var redirect = await host.Client.GetAsync(path);
            Assert.AreEqual(HttpStatusCode.Found, redirect.StatusCode, path);
            Assert.AreEqual("admin/", redirect.Headers.Location!.OriginalString);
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
}
