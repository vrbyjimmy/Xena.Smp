using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Tests;

/// <summary>A browser logged in to the administration: keeps the cookies as one would.</summary>
internal sealed class AdminApiClient(HttpClient client)
{
    private readonly CookieContainer _cookies = new();

    /// <summary>The value of the cookie of the login, to use it elsewhere.</summary>
    public Cookie? LoginCookie => _cookies.GetCookies(client.BaseAddress!)["__Secure-xena-smp"];

    public string? ForwardedFor { get; set; }

    public bool SendHeader { get; set; } = true;

    /// <summary>The <c>Set-Cookie</c> headers of the last answer.</summary>
    public IReadOnlyList<string> SetCookies { get; private set; } = [];

    public void Use(Cookie cookie) => _cookies.Add(client.BaseAddress!, new Cookie(cookie.Name, cookie.Value, "/") { Secure = true });

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
    {
        var url = new Uri(client.BaseAddress!, path);
        using var request = new HttpRequestMessage(method, url);
        if (_cookies.GetCookieHeader(url) is { Length: > 0 } cookie)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (SendHeader)
        {
            request.Headers.Add("X-Xena-Smp", "1");
        }

        if (ForwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", ForwardedFor);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body as string ?? JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json");
        }

        var response = await client.SendAsync(request);
        SetCookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? [.. values] : [];
        foreach (var value in SetCookies)
        {
            _cookies.SetCookies(url, value);
        }

        return response;
    }

    /// <summary>Sends a call that must have the status; returns the JSON of the answer.</summary>
    public async Task<JsonNode> CallAsync(HttpMethod method, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await SendAsync(method, path, body);
        await ManagementApiTestBase.AssertStatusAsync(expected, response);
        var text = await response.Content.ReadAsStringAsync();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    public Task<JsonNode> GetAsync(string path) => CallAsync(HttpMethod.Get, path);

    /// <summary>Sends a call that must be refused with the status and the code.</summary>
    public async Task RefusedAsync(HttpStatusCode status, string code, HttpMethod method, string path, object? body = null)
    {
        var json = await CallAsync(method, path, body, status);
        Assert.AreEqual(code, (string?)json["errors"]![0]!["code"], json.ToJsonString());
    }

    public Task<JsonNode> LoginAsync(string userName, string password = ManagementApiTestBase.Password, HttpStatusCode expected = HttpStatusCode.OK)
        => CallAsync(HttpMethod.Post, "/api/session", new { userName, password }, expected);

    /// <summary>Sets up the two-factor login; returns the secret and the recovery codes. Uses up the code of the slot before the current one.</summary>
    public async Task<(string Secret, string[] RecoveryCodes)> SetUpTwoFactorAsync(string password = ManagementApiTestBase.Password)
    {
        var secret = (string)(await CallAsync(HttpMethod.Post, "/api/account/two-factor", new { currentPassword = password }))["secret"]!;
        var codes = await CallAsync(HttpMethod.Post, "/api/account/two-factor/confirm", new { code = Code(secret, -1) });
        return (secret, [.. codes["recoveryCodes"]!.AsArray().Select(c => (string)c!)]);
    }

    /// <summary>The code of the authenticator app; each time slot has one that is accepted once.</summary>
    public static string Code(string secret, int slot = 0) => SmpTotp.ComputeCode(secret, SmpTotp.GetTimeSlot(DateTimeOffset.UtcNow) + slot)!;
}
