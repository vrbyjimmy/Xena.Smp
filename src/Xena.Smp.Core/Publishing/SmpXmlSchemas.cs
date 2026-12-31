// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace Xena.Smp.Publishing;

/// <summary>
/// The published schemas of Peppol SMP 1, OASIS BDXR SMP 1 and 2 and of the three versions of the Peppol Directory
/// business card, embedded in this assembly, compiled once into one schema set.
/// </summary>
public static class SmpXmlSchemas
{
    private const string ResourcePrefix = "Xena.Smp.Schemas/";
    private const string BaseUri = "xena-smp-schema:///";

    private static readonly Lazy<XmlSchemaSet> Set = new(Load);
    private static readonly System.Collections.Concurrent.ConcurrentBag<XmlSchemaSet> Pool = [];

    /// <summary>The compiled schema set of all specifications. Do not change it.</summary>
    public static XmlSchemaSet All => Set.Value;

    /// <summary>
    /// The errors of a document against the schemas, none if it is valid. A root element of no known schema is an
    /// error too.
    /// </summary>
    public static IReadOnlyList<string> Validate(XDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var errors = new List<string>();

        // a validation adds names to the name table of its set, which is not thread-safe: one set per running validation
        var set = Pool.TryTake(out var pooled) ? pooled : Load();
        try
        {
            document.Validate(set, (_, e) => errors.Add(e.Message), addSchemaInfo: true);
        }
        finally
        {
            Pool.Add(set);
        }

        if (errors.Count == 0 && document.Root?.GetSchemaInfo()?.Validity != XmlSchemaValidity.Valid)
        {
            errors.Add($"The element '{document.Root?.Name}' is of no known schema");
        }

        return errors;
    }

    private static XmlSchemaSet Load()
    {
        var assembly = typeof(SmpXmlSchemas).Assembly;
        var resolver = new ResourceResolver(assembly);
        var set = new XmlSchemaSet { XmlResolver = resolver };

        // the schemas themselves are trusted: xmldsig declares a DTD, nothing outside the assembly is read
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = resolver };
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            // the common files of OASIS BDXR SMP 2 come in by their schemaLocation
            var path = name[ResourcePrefix.Length..].Replace('\\', '/');
            if (path.StartsWith("bdxr2/common/", StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = XmlReader.Create(stream, settings, BaseUri + path);
            set.Add(null, reader);
        }

        set.Compile();
        return set;
    }

    /// <summary>Resolves the relative schema locations to the embedded files; nothing else.</summary>
    private sealed class ResourceResolver(Assembly assembly) : XmlResolver
    {
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            if (absoluteUri.Scheme + ":///" == BaseUri && (ofObjectToReturn is null || ofObjectToReturn == typeof(Stream)))
            {
                var path = absoluteUri.AbsolutePath.TrimStart('/');
                var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n[ResourcePrefix.Length..].Replace('\\', '/') == path);
                if (name is not null)
                {
                    return assembly.GetManifestResourceStream(name);
                }
            }

            throw new XmlException($"The schema '{absoluteUri}' is not embedded");
        }
    }
}
