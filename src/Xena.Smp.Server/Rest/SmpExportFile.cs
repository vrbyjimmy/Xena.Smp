// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).
using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Xena.Smp.Server.Rest;

/// <summary>The file of an export as the result of its job: compressed, as it can be large.</summary>
internal static class SmpExportFile
{
    private const string Root = "export";
    private const string ServiceGroups = "servicegroups";
    private const string BusinessCards = "businesscards";

    public static XElement Create(XDocument document, int serviceGroupCount, int businessCardCount)
    {
        using var buffer = new MemoryStream();
        using (var zip = new GZipStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            document.Save(zip);
        }

        return new XElement(
            Root,
            new XAttribute(ServiceGroups, serviceGroupCount),
            new XAttribute(BusinessCards, businessCardCount),
            Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length));
    }

    public static Stream Open(string result)
        => new GZipStream(new MemoryStream(Convert.FromBase64String(XElement.Parse(result).Value)), CompressionMode.Decompress);

    public static string Describe(string result)
    {
        var root = XElement.Parse(result);
        return string.Create(CultureInfo.InvariantCulture, $"Service groups: {root.Attribute(ServiceGroups)?.Value}{Environment.NewLine}Business cards: {root.Attribute(BusinessCards)?.Value}");
    }
}
