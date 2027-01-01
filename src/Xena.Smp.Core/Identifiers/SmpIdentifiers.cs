// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports the identifier value types of peppol-commons (https://github.com/phax/peppol-commons),
// Copyright Philip Helger. Licensed under the Apache License, Version 2.0 (see LICENSE).

namespace Xena.Smp.Identifiers;

/// <summary>Common shape of all SMP identifiers: a scheme and a value.</summary>
public interface ISmpIdentifier
{
    /// <summary>The identifier scheme, e.g. <c>iso6523-actorid-upis</c>. Never empty for the Peppol policy.</summary>
    string Scheme { get; }

    /// <summary>The identifier value.</summary>
    string Value { get; }

    /// <summary>The URI form <c>scheme::value</c> (not percent encoded), as stored and shown by phoss-SMP.</summary>
    string UriEncoded { get; }
}

/// <summary>A participant identifier (the ID of a service group).</summary>
public sealed record ParticipantIdentifier(string Scheme, string Value) : ISmpIdentifier
{
    /// <inheritdoc/>
    public string UriEncoded => SmpIdentifierHelper.GetUriEncoded(Scheme, Value);

    /// <inheritdoc/>
    public override string ToString() => UriEncoded;
}

/// <summary>A document type identifier.</summary>
public sealed record DocumentTypeIdentifier(string Scheme, string Value) : ISmpIdentifier
{
    /// <inheritdoc/>
    public string UriEncoded => SmpIdentifierHelper.GetUriEncoded(Scheme, Value);

    /// <inheritdoc/>
    public override string ToString() => UriEncoded;
}

/// <summary>A process identifier.</summary>
public sealed record ProcessIdentifier(string Scheme, string Value) : ISmpIdentifier
{
    /// <inheritdoc/>
    public string UriEncoded => SmpIdentifierHelper.GetUriEncoded(Scheme, Value);

    /// <inheritdoc/>
    public override string ToString() => UriEncoded;
}

/// <summary>Helpers shared by all identifiers.</summary>
public static class SmpIdentifierHelper
{
    /// <summary>The separator between scheme and value in the URI form.</summary>
    public const string UrlSchemeValueSeparator = "::";

    /// <summary>Returns <c>scheme::value</c>; an empty scheme gives <c>::value</c>, as in peppol-commons.</summary>
    public static string GetUriEncoded(string? scheme, string value) => (scheme ?? string.Empty) + UrlSchemeValueSeparator + value;

    /// <summary>Returns the percent encoded URI form.</summary>
    public static string GetUriPercentEncoded(string? scheme, string value) => Uri.EscapeDataString(GetUriEncoded(scheme, value));

    /// <summary>
    /// Splits <c>scheme::value</c> at the first separator. Returns <c>null</c> when the separator is missing.
    /// Validation of scheme and value is the job of the identifier factory.
    /// </summary>
    public static (string Scheme, string Value)? SplitUriEncoded(string? uriEncoded)
    {
        if (string.IsNullOrEmpty(uriEncoded))
        {
            return null;
        }

        var index = uriEncoded.IndexOf(UrlSchemeValueSeparator, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        return (uriEncoded[..index], uriEncoded[(index + UrlSchemeValueSeparator.Length)..]);
    }

    /// <summary>Parses a participant identifier from its URI form without validation.</summary>
    public static ParticipantIdentifier? ParseParticipant(string? uriEncoded)
        => SplitUriEncoded(uriEncoded) is { } parts ? new ParticipantIdentifier(parts.Scheme, parts.Value) : null;

    /// <summary>Parses a document type identifier from its URI form without validation.</summary>
    public static DocumentTypeIdentifier? ParseDocumentType(string? uriEncoded)
        => SplitUriEncoded(uriEncoded) is { } parts ? new DocumentTypeIdentifier(parts.Scheme, parts.Value) : null;

    /// <summary>Parses a process identifier from its URI form without validation.</summary>
    public static ProcessIdentifier? ParseProcess(string? uriEncoded)
        => SplitUriEncoded(uriEncoded) is { } parts ? new ProcessIdentifier(parts.Scheme, parts.Value) : null;
}
