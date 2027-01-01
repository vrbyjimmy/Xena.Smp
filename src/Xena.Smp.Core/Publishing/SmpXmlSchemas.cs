// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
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

    // a name table never forgets a name: a set is thrown away after documents of so many characters
    private const long MaxCharactersPerSet = 8 * 1024 * 1024;
    private const string BaseUri = "xena-smp-schema:///";

    private static readonly Lazy<XmlSchemaSet> Set = new(Load);
    private static readonly System.Collections.Concurrent.ConcurrentBag<PooledSet> Pool = [];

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
        var pooled = Pool.TryTake(out var free) ? free : new PooledSet(Load());
        try
        {
            document.Validate(pooled.Set, (_, e) => errors.Add(e.Message), addSchemaInfo: true);
        }
        finally
        {
            pooled.Characters += CountCharacters(document);
            if (pooled.Characters < MaxCharactersPerSet)
            {
                Pool.Add(pooled);
            }
        }

        if (errors.Count == 0 && document.Root?.GetSchemaInfo()?.Validity != XmlSchemaValidity.Valid)
        {
            errors.Add($"The element '{document.Root?.Name}' is of no known schema");
        }

        return errors;
    }

    // each name counts once: a document repeats its namespaces, the name table does not
    private static long CountCharacters(XDocument document)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var count = 0L;
        foreach (var element in document.Descendants())
        {
            names.Add(element.Name.LocalName);
            names.Add(element.Name.NamespaceName);
            count += element.Nodes().OfType<XText>().Sum(t => (long)t.Value.Length);
            foreach (var attribute in element.Attributes())
            {
                names.Add(attribute.Name.LocalName);
                names.Add(attribute.Name.NamespaceName);
                names.Add(attribute.Value);
            }
        }

        return count + names.Sum(n => (long)n.Length);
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

    private sealed class PooledSet(XmlSchemaSet set)
    {
        public XmlSchemaSet Set => set;

        public long Characters { get; set; }
    }
}
