// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).
using System.Collections.Frozen;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Xena.Smp.Server;

/// <summary>The state of an identifier in the code lists of its owner.</summary>
public enum SmpIdentifierState
{
    /// <summary>To be used.</summary>
    Active,

    /// <summary>Not to be used for anything new.</summary>
    Deprecated,

    /// <summary>Not to be used any more.</summary>
    Removed,
}

/// <summary>An identifier with its readable name.</summary>
/// <param name="Id">The identifier (URI encoded).</param>
/// <param name="Name">The name.</param>
/// <param name="State">Its state.</param>
/// <param name="ProcessIds">The processes of a document type.</param>
public sealed record SmpIdentifierName(string Id, string Name, SmpIdentifierState State, IReadOnlyList<string> ProcessIds);

/// <summary>
/// The readable names of document types and processes (<c>NiceNameHandler</c> of phoss-SMP): the code lists of
/// Peppol that are a part of the program, or files of the same format.
/// </summary>
public sealed partial class SmpIdentifierNames
{
    private readonly SmpIdentifierNameOptions _options;
    private readonly ILogger<SmpIdentifierNames> _logger;
    private string _files = string.Empty;

    /// <summary>Loads them.</summary>
    public SmpIdentifierNames(IOptions<SmpServerOptions> options, ILogger<SmpIdentifierNames> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        (_options, _logger) = (options.Value.IdentifierNames, logger);
        Reload();
    }

    /// <summary>The document types by their identifiers.</summary>
    public IReadOnlyDictionary<string, SmpIdentifierName> DocumentTypes { get; private set; } = null!;

    /// <summary>The processes by their identifiers.</summary>
    public IReadOnlyDictionary<string, SmpIdentifierName> Processes { get; private set; } = null!;

    /// <summary>The files that could not be read, with the reason.</summary>
    public IReadOnlyList<(string Path, string Error)> Errors { get; private set; } = [];

    /// <summary>Loads them again. When a file can not be read, the names of before stay, at the start the built-in ones.</summary>
    public void Reload()
    {
        _files = GetFiles();
        var errors = new List<(string Path, string Error)>();
        DocumentTypes = Load(_options.DocumentTypesPath, "doctypeid-mapping.xml", DocumentTypes, errors);
        Processes = Load(_options.ProcessesPath, "processid-mapping.xml", Processes, errors);
        Errors = errors;
    }

    /// <summary>Loads them again when one of the files has changed.</summary>
    public void ReloadIfChanged()
    {
        if (GetFiles() != _files)
        {
            Reload();
        }
    }

    private IReadOnlyDictionary<string, SmpIdentifierName> Load(string? path, string builtIn, IReadOnlyDictionary<string, SmpIdentifierName>? former, List<(string Path, string Error)> errors)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                using var file = File.OpenRead(path);
                return Read(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or FormatException)
            {
                LogFailed(ex, path);
                errors.Add((path, ex.Message));
                if (former is not null)
                {
                    return former;
                }
            }
        }

        using var stream = typeof(SmpIdentifierNames).Assembly.GetManifestResourceStream("Xena.Smp.CodeLists/" + builtIn)!;
        return Read(stream);
    }

    private static FrozenDictionary<string, SmpIdentifierName> Read(Stream stream)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader).Root!.Elements("item")
            .Select(i => new SmpIdentifierName(
                i.Attribute("id")?.Value ?? throw new FormatException("An item has no ID"),
                i.Attribute("name")?.Value ?? string.Empty,
                ReadState(i),
                [.. i.Elements("procid").Select(p => p.Attribute("scheme")?.Value + "::" + p.Attribute("value")?.Value)]))
            .GroupBy(n => n.Id, StringComparer.Ordinal)
            .ToFrozenDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
    }

    // files of before the state have only whether it is deprecated
    private static SmpIdentifierState ReadState(XElement item) => item.Attribute("state")?.Value switch
    {
        "dep" => SmpIdentifierState.Deprecated,
        "rem" => SmpIdentifierState.Removed,
        null when item.Attribute("deprecated")?.Value == "true" => SmpIdentifierState.Deprecated,
        _ => SmpIdentifierState.Active,
    };

    private string GetFiles() => SmpFileState.Get(_options.DocumentTypesPath, _options.ProcessesPath);

    [LoggerMessage(Level = LogLevel.Error, Message = "The file of the names of identifiers '{Path}' can not be read; the names of before are used")]
    private partial void LogFailed(Exception exception, string path);
}
