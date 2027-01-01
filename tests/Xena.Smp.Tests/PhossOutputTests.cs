using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Xena.Smp.Tests;

/// <summary>Compares the answers on a taken over database with those of the phoss-SMP that made it.</summary>
[TestClass]
public sealed partial class PhossOutputTests
{
    private static readonly XNamespace Ds = "http://www.w3.org/2000/09/xmldsig#";

    [TestMethod]
    [DataRow(PhossDatabase.Release, "peppol")]
    [DataRow(PhossDatabase.Release, "bdxr")]
    [DataRow(PhossDatabase.Release, "bdxr2")]
    [DataRow(PhossDatabase.AccessPoints, "peppol")]
    [DataRow(PhossDatabase.AccessPoints, "bdxr")]
    [DataRow(PhossDatabase.AccessPoints, "bdxr2")]
    public async Task Answers_AreThoseOfPhossSmp(string source, string restType)
    {
        await using var database = await PhossDatabase.CreateAsync(source);
        await using var host = await TakeoverTests.StartAsync(database, source, restType);
        var differences = new List<string>();
        foreach (var (name, expected) in JsonNode.Parse(PhossDatabase.ReadResource($"phoss-{source}-{restType}.json"))!.AsObject())
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("https://smp.example.org" + (string)expected!["path"]!));
            if ((bool)expected["auth"]!)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{PhossDatabase.AdminName}:{PhossDatabase.AdminPassword}")));
            }

            using var response = await host.Client.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            if (restType == "bdxr2" && (name.StartsWith("complete", StringComparison.Ordinal) || name.StartsWith("list", StringComparison.Ordinal)))
            {
                // OASIS BDXR SMP 2 has neither: phoss-SMP answers "500 Unsupported REST type specified!", here it is an error of the client
                Assert.AreEqual(500, (int)expected["status"]!);
                Assert.IsTrue((int)response.StatusCode is >= 400 and < 500, name);
                continue;
            }

            Compare(differences, name + " status", (string)expected["status"]!.ToString(), ((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture));
            Compare(differences, name + " type", name == "list" ? "text/xml;charset=UTF-8" : (string?)expected["type"], response.Content.Headers.ContentType?.ToString().Replace("; ", ";", StringComparison.Ordinal));
            Compare(differences, name, Normalize(WithoutUrl((string)expected["body"]!)), Normalize(body));
        }

        Assert.AreEqual(string.Empty, string.Join('\n', differences));
    }

    private static void Compare(List<string> differences, string name, string? expected, string? actual)
    {
        if (expected != actual)
        {
            var at = expected!.Zip(actual ?? string.Empty).TakeWhile(x => x.First == x.Second).Count();
            static string Cut(string? text, int at) => text is null ? "(nothing)" : text[Math.Max(0, Math.Min(at, text.Length) - 60)..Math.Min(text.Length, at + 120)];
            differences.Add($"MESSAGE {name}: expected …{Cut(expected, at)}… but was …{Cut(actual, at)}…");
        }
    }

    /// <summary>The text of an error without what phoss-SMP puts around it: its kind, which the status tells, and the URL of the request.</summary>
    private static string WithoutUrl(string body)
        => body.StartsWith('<') ? body : ErrorRegex().Replace(body, "$2");

    [GeneratedRegex("^(Not found: |Bad request: )?(.*?) at '?https://smp.example.org/.*$")]
    private static partial Regex ErrorRegex();

    /// <summary>
    /// The XML without the signature, which has another key (that it is valid is tested elsewhere), without prefixes, and
    /// with what has no order sorted: phoss-SMP writes it as the database gives it.
    /// </summary>
    private static string Normalize(string body)
    {
        if (!body.StartsWith('<'))
        {
            return body;
        }

        var document = XDocument.Parse(body);
        foreach (var signature in document.Descendants(Ds + "Signature").ToList())
        {
            signature.Remove();
        }

        // the order of attributes means nothing
        foreach (var element in document.Descendants())
        {
            element.ReplaceAttributes(element.Attributes().Where(a => !a.IsNamespaceDeclaration).OrderBy(a => a.Name.ToString(), StringComparer.Ordinal).ToList());
        }

        foreach (var parent in document.Descendants().Where(e => e.Name.LocalName is "ServiceEndpointList" or "ProcessMetadata" or "CompleteServiceGroup" or "servicegroupids" or "ServiceMetadataReferenceCollection" or "process" or "endpoint").Reverse().ToList())
        {
            parent.ReplaceNodes(parent.Elements().OrderBy(e => e.Name.LocalName, StringComparer.Ordinal).ThenBy(e => e.ToString(), StringComparer.Ordinal).ToList());
        }

        // the version of the program that wrote an export
        document.Root!.Attribute("smp-version")?.Remove();
        return document.Root!.ToString(SaveOptions.DisableFormatting);
    }
}
