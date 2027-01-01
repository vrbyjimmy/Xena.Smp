// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports the identifier factories of peppol-commons (https://github.com/phax/peppol-commons),
// Copyright Philip Helger. Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text;

namespace Xena.Smp.Identifiers;

/// <summary>
/// Creates and checks identifiers by the rules of one network (Peppol, OASIS BDXR, ...). Every identifier that the SMP
/// takes from a request, a payload or the administration is created by the factory of the configured
/// <see cref="SmpIdentifierType"/>: an invalid one is <c>null</c>, and the value of a case insensitive scheme is made lower
/// case, so that the same participant is always stored and found under the same identifier.
/// </summary>
/// <remarks>An identifier without scheme has the scheme <see cref="string.Empty"/>.</remarks>
public abstract class SmpIdentifierFactory
{
    /// <summary>The type of this factory.</summary>
    public abstract SmpIdentifierType Type { get; }

    // ---- participants

    /// <summary>Whether a participant identifier needs a scheme.</summary>
    public virtual bool IsParticipantIdentifierSchemeMandatory => false;

    /// <summary>The scheme of a participant identifier created without one, or <c>null</c>.</summary>
    public virtual string? DefaultParticipantIdentifierScheme => null;

    /// <summary>Whether the values of participant identifiers of the scheme ignore case (and are stored lower case).</summary>
    public virtual bool IsParticipantIdentifierCaseInsensitive(string? scheme) => false;

    /// <summary>Whether the scheme of a participant identifier is valid.</summary>
    public virtual bool IsParticipantIdentifierSchemeValid(string? scheme) => true;

    /// <summary>Whether the value of a participant identifier of the scheme is valid.</summary>
    public virtual bool IsParticipantIdentifierValueValid(string? scheme, string? value) => true;

    /// <summary>The participant identifier, or <c>null</c> if scheme or value are invalid.</summary>
    public virtual ParticipantIdentifier? CreateParticipantIdentifier(string? scheme, string? value)
    {
        var caseInsensitive = IsParticipantIdentifierCaseInsensitive(NullNotEmpty(scheme));
        var realScheme = caseInsensitive ? GetUnifiedValue(NullNotEmpty(scheme)) : NullNotEmpty(scheme);
        var realValue = NullNotEmpty(caseInsensitive ? GetUnifiedValue(value) : value);
        return IsParticipantIdentifierSchemeValid(realScheme) && IsParticipantIdentifierValueValid(realScheme, realValue) && realValue is not null
            ? new ParticipantIdentifier(realScheme ?? string.Empty, realValue)
            : null;
    }

    /// <summary>The participant identifier with the default scheme, or <c>null</c>.</summary>
    public ParticipantIdentifier? CreateParticipantIdentifierWithDefaultScheme(string? value)
        => CreateParticipantIdentifier(DefaultParticipantIdentifierScheme, value);

    /// <summary>The participant identifier of the URI form <c>scheme::value</c>, or <c>null</c>.</summary>
    public ParticipantIdentifier? ParseParticipantIdentifier(string? uriEncoded)
        => SmpIdentifierHelper.SplitUriEncoded(uriEncoded) is { } parts ? CreateParticipantIdentifier(parts.Scheme, parts.Value) : null;

    /// <summary>The same participant as created by this factory (validated and with the right case), or <c>null</c>.</summary>
    public ParticipantIdentifier? Normalize(ParticipantIdentifier? id) => id is null ? null : CreateParticipantIdentifier(id.Scheme, id.Value);

    // ---- document types

    /// <summary>Whether a document type identifier needs a scheme.</summary>
    public virtual bool IsDocumentTypeIdentifierSchemeMandatory => false;

    /// <summary>The scheme of a document type identifier created without one, or <c>null</c>.</summary>
    public virtual string? DefaultDocumentTypeIdentifierScheme => null;

    /// <summary>The scheme for a document type identifier value without scheme, or <c>null</c>.</summary>
    public virtual string? GetDefaultDocumentTypeIdentifierScheme(string? value) => DefaultDocumentTypeIdentifierScheme;

    /// <summary>Whether the values of document type identifiers of the scheme ignore case.</summary>
    public virtual bool IsDocumentTypeIdentifierCaseInsensitive(string? scheme) => false;

    /// <summary>Whether the scheme of a document type identifier is valid.</summary>
    public virtual bool IsDocumentTypeIdentifierSchemeValid(string? scheme) => true;

    /// <summary>Whether the value of a document type identifier of the scheme is valid.</summary>
    public virtual bool IsDocumentTypeIdentifierValueValid(string? scheme, string? value) => true;

    /// <summary>The document type identifier, or <c>null</c> if scheme or value are invalid.</summary>
    public virtual DocumentTypeIdentifier? CreateDocumentTypeIdentifier(string? scheme, string? value)
    {
        var realScheme = NullNotEmpty(scheme);
        var realValue = NullNotEmpty(IsDocumentTypeIdentifierCaseInsensitive(realScheme) ? GetUnifiedValue(value) : value);
        return IsDocumentTypeIdentifierSchemeValid(realScheme) && IsDocumentTypeIdentifierValueValid(realScheme, realValue) && realValue is not null
            ? new DocumentTypeIdentifier(realScheme ?? string.Empty, realValue)
            : null;
    }

    /// <summary>The document type identifier with the default scheme, or <c>null</c>.</summary>
    public DocumentTypeIdentifier? CreateDocumentTypeIdentifierWithDefaultScheme(string? value)
        => CreateDocumentTypeIdentifier(GetDefaultDocumentTypeIdentifierScheme(value), value);

    /// <summary>The document type identifier of the URI form <c>scheme::value</c>, or <c>null</c>.</summary>
    public DocumentTypeIdentifier? ParseDocumentTypeIdentifier(string? uriEncoded)
        => SmpIdentifierHelper.SplitUriEncoded(uriEncoded) is { } parts ? CreateDocumentTypeIdentifier(parts.Scheme, parts.Value) : null;

    /// <summary>The same document type as created by this factory, or <c>null</c>.</summary>
    public DocumentTypeIdentifier? Normalize(DocumentTypeIdentifier? id) => id is null ? null : CreateDocumentTypeIdentifier(id.Scheme, id.Value);

    // ---- processes

    /// <summary>Whether a process identifier needs a scheme.</summary>
    public virtual bool IsProcessIdentifierSchemeMandatory => true;

    /// <summary>The scheme of a process identifier created without one, or <c>null</c>.</summary>
    public virtual string? DefaultProcessIdentifierScheme => null;

    /// <summary>Whether the values of process identifiers of the scheme ignore case.</summary>
    public virtual bool IsProcessIdentifierCaseInsensitive(string? scheme) => false;

    /// <summary>Whether the scheme of a process identifier is valid.</summary>
    public virtual bool IsProcessIdentifierSchemeValid(string? scheme) => true;

    /// <summary>Whether the value of a process identifier of the scheme is valid.</summary>
    public virtual bool IsProcessIdentifierValueValid(string? scheme, string? value) => true;

    /// <summary>The process identifier, or <c>null</c> if scheme or value are invalid.</summary>
    public virtual ProcessIdentifier? CreateProcessIdentifier(string? scheme, string? value)
    {
        var realScheme = NullNotEmpty(scheme);
        var realValue = NullNotEmpty(IsProcessIdentifierCaseInsensitive(realScheme) ? GetUnifiedValue(value) : value);
        return IsProcessIdentifierSchemeValid(realScheme) && IsProcessIdentifierValueValid(realScheme, realValue) && realValue is not null
            ? new ProcessIdentifier(realScheme ?? string.Empty, realValue)
            : null;
    }

    /// <summary>The process identifier with the default scheme, or <c>null</c>.</summary>
    public ProcessIdentifier? CreateProcessIdentifierWithDefaultScheme(string? value)
        => CreateProcessIdentifier(DefaultProcessIdentifierScheme, value);

    /// <summary>The process identifier of the URI form <c>scheme::value</c>, or <c>null</c>.</summary>
    public ProcessIdentifier? ParseProcessIdentifier(string? uriEncoded)
        => SmpIdentifierHelper.SplitUriEncoded(uriEncoded) is { } parts ? CreateProcessIdentifier(parts.Scheme, parts.Value) : null;

    /// <summary>The same process as created by this factory, or <c>null</c>.</summary>
    public ProcessIdentifier? Normalize(ProcessIdentifier? id) => id is null ? null : CreateProcessIdentifier(id.Scheme, id.Value);

    // ---- helpers

    /// <summary>The value in lower case (invariant), as peppol-commons unifies case insensitive values.</summary>
    protected static string? GetUnifiedValue(string? value) => value?.ToLowerInvariant();

    /// <summary><c>null</c> for an empty string.</summary>
    protected static string? NullNotEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>Whether all characters are of ISO-8859-1.</summary>
    protected static bool IsIso88591(string value)
    {
        foreach (var c in value)
        {
            if (c > 0xFF)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The factory of the type.</summary>
    public static SmpIdentifierFactory Of(SmpIdentifierType type) => type switch
    {
        SmpIdentifierType.Peppol => PeppolIdentifierFactory.Instance,
        SmpIdentifierType.PeppolLax => PeppolIdentifierFactory.LaxInstance,
        SmpIdentifierType.Simple => SimpleIdentifierFactory.Instance,
        SmpIdentifierType.Bdxr1 => Bdxr1IdentifierFactory.Instance,
        SmpIdentifierType.Bdxr2 => Bdxr2IdentifierFactory.Instance,
        SmpIdentifierType.DbnAlliance => DbnAllianceIdentifierFactory.Instance,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };
}

/// <summary>The identifier rules an SMP can work with (<c>smp.identifiertype</c> of phoss-SMP).</summary>
public enum SmpIdentifierType
{
    /// <summary>Peppol Policy for use of Identifiers, strict (ID <c>peppol</c>, the default).</summary>
    Peppol,

    /// <summary>Peppol without the checks of the value characters and the document type syntax (ID <c>peppol-lax</c>).</summary>
    PeppolLax,

    /// <summary>Any scheme and value (ID <c>simple</c>).</summary>
    Simple,

    /// <summary>OASIS BDXR SMP 1 (ID <c>bdxr1</c>).</summary>
    Bdxr1,

    /// <summary>OASIS BDXR SMP 2 (ID <c>bdxr2</c>).</summary>
    Bdxr2,

    /// <summary>Digital Business Network Alliance (ID <c>dbnalliance</c>).</summary>
    DbnAlliance,
}

/// <summary>IDs of <see cref="SmpIdentifierType"/>, as in the configuration of phoss-SMP.</summary>
public static class SmpIdentifierTypes
{
    /// <summary>The ID of the type.</summary>
    public static string GetId(this SmpIdentifierType type) => type switch
    {
        SmpIdentifierType.Peppol => "peppol",
        SmpIdentifierType.PeppolLax => "peppol-lax",
        SmpIdentifierType.Simple => "simple",
        SmpIdentifierType.Bdxr1 => "bdxr1",
        SmpIdentifierType.Bdxr2 => "bdxr2",
        SmpIdentifierType.DbnAlliance => "dbnalliance",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>The type of the ID (ignoring case), or <c>null</c>.</summary>
    public static SmpIdentifierType? FromId(string? id)
    {
        foreach (var type in Enum.GetValues<SmpIdentifierType>())
        {
            if (string.Equals(type.GetId(), id?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        return null;
    }
}

/// <summary>Accepts any scheme and value; nothing ignores case.</summary>
public sealed class SimpleIdentifierFactory : SmpIdentifierFactory
{
    /// <summary>The instance.</summary>
    public static readonly SimpleIdentifierFactory Instance = new();

    private SimpleIdentifierFactory()
    {
    }

    /// <inheritdoc/>
    public override SmpIdentifierType Type => SmpIdentifierType.Simple;

    /// <inheritdoc/>
    public override bool IsProcessIdentifierSchemeMandatory => false;
}

/// <summary>The rules of the Peppol Policy for use of Identifiers (strict) or the lax variant of phoss-SMP.</summary>
public sealed class PeppolIdentifierFactory : SmpIdentifierFactory
{
    /// <summary>The strict factory.</summary>
    public static readonly PeppolIdentifierFactory Instance = new(true);

    /// <summary>The lax factory: no check of the participant value characters and of the document type syntax.</summary>
    public static readonly PeppolIdentifierFactory LaxInstance = new(false);

    /// <summary>The maximum length of a scheme.</summary>
    public const int MaxIdentifierSchemeLength = 25;

    /// <summary>The scheme <c>busdox-docid-qns</c> of document types.</summary>
    public const string DocumentTypeSchemeBusdoxDocidQns = "busdox-docid-qns";

    /// <summary>The scheme <c>peppol-doctype-wildcard</c> of document types (PINT).</summary>
    public const string DocumentTypeSchemePeppolDoctypeWildcard = "peppol-doctype-wildcard";

    /// <summary>The maximum length of a document type value.</summary>
    public const int MaxDocumentTypeValueLength = 500;

    /// <summary>The participant scheme <c>iso6523-actorid-upis</c>.</summary>
    public const string ParticipantSchemeIso6523ActorIdUpis = "iso6523-actorid-upis";

    /// <summary>The maximum length of a participant value (4 + 1 + 130).</summary>
    public const int MaxParticipantValueLength = 135;

    /// <summary>The process scheme <c>cenbii-procid-ubl</c>.</summary>
    public const string ProcessSchemeCenbiiProcidUbl = "cenbii-procid-ubl";

    /// <summary>The maximum length of a process value.</summary>
    public const int MaxProcessValueLength = 200;

    /// <summary>The marker of a PINT document type value.</summary>
    public const string PeppolPintIndicator = "##urn:peppol:pint:";

    private PeppolIdentifierFactory(bool strict) => IsStrict = strict;

    /// <summary>Whether this is the strict factory.</summary>
    public bool IsStrict { get; }

    /// <inheritdoc/>
    public override SmpIdentifierType Type => IsStrict ? SmpIdentifierType.Peppol : SmpIdentifierType.PeppolLax;

    /// <summary>Whether the scheme is a valid Peppol identifier scheme: 1-25 characters, no whitespace, no <c>::</c>.</summary>
    public static bool IsValidIdentifierScheme(string? scheme)
    {
        if (string.IsNullOrEmpty(scheme) || scheme.Length > MaxIdentifierSchemeLength ||
            scheme.Contains(SmpIdentifierHelper.UrlSchemeValueSeparator, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var c in scheme)
        {
            if (IsForbiddenWhitespace(c))
            {
                return false;
            }
        }

        return true;
    }

    // ---- document types

    /// <inheritdoc/>
    public override bool IsDocumentTypeIdentifierSchemeMandatory => true;

    /// <inheritdoc/>
    public override string? DefaultDocumentTypeIdentifierScheme => DocumentTypeSchemeBusdoxDocidQns;

    /// <inheritdoc/>
    public override string? GetDefaultDocumentTypeIdentifierScheme(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return value.Contains(PeppolPintIndicator, StringComparison.Ordinal) ? DocumentTypeSchemePeppolDoctypeWildcard : DocumentTypeSchemeBusdoxDocidQns;
    }

    /// <inheritdoc/>
    public override bool IsDocumentTypeIdentifierSchemeValid(string? scheme) => IsValidIdentifierScheme(scheme);

    /// <summary>Whether the customization ID is valid for <c>busdox-docid-qns</c> (POLICY 17: no <c>*</c>, no whitespace).</summary>
    public static bool IsValidCustomizationIdBusdoxDocidQns(string? value)
        => !string.IsNullOrEmpty(value) && !value.Any(c => c == '*' || IsForbiddenWhitespace(c));

    /// <summary>Whether the customization ID is valid for <c>peppol-doctype-wildcard</c> (no whitespace).</summary>
    public static bool IsValidCustomizationIdPeppolDoctypeWildcard(string? value)
        => !string.IsNullOrEmpty(value) && !value.Any(IsForbiddenWhitespace);

    /// <inheritdoc/>
    public override bool IsDocumentTypeIdentifierValueValid(string? scheme, string? value)
    {
        // POLICY 1: 1 to 500 characters of ISO-8859-1
        if (value is null || value.Length == 0 || value.Length > MaxDocumentTypeValueLength || !IsIso88591(value))
        {
            return false;
        }

        if (IsStrict)
        {
            if (PeppolDocumentTypeIdentifierParts.TryParse(value) is not { } parts)
            {
                return false;
            }

            switch (scheme)
            {
                case DocumentTypeSchemeBusdoxDocidQns:
                    return IsValidCustomizationIdBusdoxDocidQns(parts.CustomizationId);
                case DocumentTypeSchemePeppolDoctypeWildcard:
                    return IsValidCustomizationIdPeppolDoctypeWildcard(parts.CustomizationId);
            }
        }

        return true;
    }

    // ---- participants

    /// <inheritdoc/>
    public override bool IsParticipantIdentifierSchemeMandatory => true;

    /// <inheritdoc/>
    public override string? DefaultParticipantIdentifierScheme => ParticipantSchemeIso6523ActorIdUpis;

    /// <inheritdoc/>
    public override bool IsParticipantIdentifierCaseInsensitive(string? scheme)
        => string.Equals(scheme, ParticipantSchemeIso6523ActorIdUpis, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public override bool IsParticipantIdentifierSchemeValid(string? scheme)
        => IsValidIdentifierScheme(scheme) && IsParticipantSchemeLayout(scheme!.ToLowerInvariant());

    // [a-z0-9]+-[a-z0-9]+-[a-z0-9]+
    private static bool IsParticipantSchemeLayout(string scheme)
    {
        var parts = scheme.Split('-');
        return parts.Length == 3 && parts.All(p => p.Length > 0 && p.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9'));
    }

    /// <inheritdoc/>
    public override bool IsParticipantIdentifierValueValid(string? scheme, string? value)
    {
        // POLICY 1: 1 to 4 + 1 + 130 characters
        if (value is null || value.Length == 0 || value.Length > MaxParticipantValueLength)
        {
            return false;
        }

        if (string.Equals(scheme, ParticipantSchemeIso6523ActorIdUpis, StringComparison.OrdinalIgnoreCase))
        {
            // at least 0000:X
            if (value.Length < 6)
            {
                return false;
            }

            if (IsStrict && !(char.IsDigit(value[0]) && char.IsDigit(value[1]) && char.IsDigit(value[2]) && char.IsDigit(value[3])))
            {
                return false;
            }

            if (value[4] != ':')
            {
                return false;
            }

            if (IsStrict)
            {
                for (var i = 5; i < value.Length; ++i)
                {
                    var c = value[i];
                    if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '.' or '_' or '~'))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override ParticipantIdentifier? CreateParticipantIdentifier(string? scheme, string? value)
    {
        // a case-insensitive scheme is stored in lower case, as its value
        var caseInsensitive = IsParticipantIdentifierCaseInsensitive(NullNotEmpty(scheme));
        var realScheme = caseInsensitive ? GetUnifiedValue(NullNotEmpty(scheme)) : NullNotEmpty(scheme);
        var realValue = NullNotEmpty(caseInsensitive ? GetUnifiedValue(value) : value);

        // peppol-commons checks the values as given, before the case is unified
        return IsParticipantIdentifierSchemeValid(scheme) && IsParticipantIdentifierValueValid(scheme, value) && realScheme is not null && realValue is not null
            ? new ParticipantIdentifier(realScheme, realValue)
            : null;
    }

    // ---- processes

    /// <inheritdoc/>
    public override string? DefaultProcessIdentifierScheme => ProcessSchemeCenbiiProcidUbl;

    /// <inheritdoc/>
    public override bool IsProcessIdentifierSchemeValid(string? scheme) => IsValidIdentifierScheme(scheme);

    /// <inheritdoc/>
    public override bool IsProcessIdentifierValueValid(string? scheme, string? value)
    {
        // POLICY 1: 1 to 200 characters of ISO-8859-1; POLICY 25: no whitespace
        return value is { Length: > 0 and <= MaxProcessValueLength } && IsIso88591(value) && !value.Any(IsJavaWhitespace);
    }

    /// <inheritdoc/>
    public override ProcessIdentifier? CreateProcessIdentifier(string? scheme, string? value)
    {
        var realScheme = NullNotEmpty(scheme);
        var realValue = NullNotEmpty(IsProcessIdentifierCaseInsensitive(realScheme) ? GetUnifiedValue(value) : value);
        return IsProcessIdentifierSchemeValid(scheme) && IsProcessIdentifierValueValid(scheme, value) && realScheme is not null && realValue is not null
            ? new ProcessIdentifier(realScheme, realValue)
            : null;
    }

    private static bool IsForbiddenWhitespace(char c) => c is '\t' or '\n' or '\v' or '\f' or '\r' or ' ' or (char)133 or (char)160;

    // java.lang.Character.isWhitespace: Unicode space separators except the no-break ones, and \t \n \v \f \r \x1C-\x1F
    private static bool IsJavaWhitespace(char c)
        => c is >= '\t' and <= '\r' or >= '\x1C' and <= '\x1F'
           || (char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.SpaceSeparator or System.Globalization.UnicodeCategory.LineSeparator
               or System.Globalization.UnicodeCategory.ParagraphSeparator && c is not '\u00A0' and not '\u2007' and not '\u202F');
}

/// <summary>The parts of a Peppol document type value: <c>syntax-specific-ID##customization-ID::version</c>.</summary>
public sealed record PeppolDocumentTypeIdentifierParts(string SyntaxSpecificId, string CustomizationId, string Version)
{
    /// <summary>The parts of the value, or <c>null</c> when it has not that layout.</summary>
    public static PeppolDocumentTypeIdentifierParts? TryParse(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        var hashes = value.IndexOf("##", StringComparison.Ordinal);
        if (hashes <= 0)
        {
            return null;
        }

        var rest = value[(hashes + 2)..];
        var version = rest.LastIndexOf("::", StringComparison.Ordinal);
        if (version <= 0 || version + 2 >= rest.Length)
        {
            return null;
        }

        return new PeppolDocumentTypeIdentifierParts(value[..hashes], rest[..version], rest[(version + 2)..]);
    }

    /// <summary>The value.</summary>
    public override string ToString() => SyntaxSpecificId + "##" + CustomizationId + "::" + Version;
}

/// <summary>Shared rules of the OASIS BDXR factories: an empty scheme or one that is a URI.</summary>
public abstract class BdxrIdentifierFactoryBase : SmpIdentifierFactory
{
    /// <summary>The participant scheme <c>iso6523-actorid-upis</c>.</summary>
    public const string ParticipantSchemeIso6523ActorIdUpis = "iso6523-actorid-upis";

    /// <summary>The default document type scheme <c>bdx-docid-qns</c>.</summary>
    public const string DefaultDocumentTypeScheme = "bdx-docid-qns";

    /// <summary>The default process scheme <c>bdx-procid-transport</c>.</summary>
    public const string DefaultProcessScheme = "bdx-procid-transport";

    /// <summary>Whether the scheme is empty or a valid URI (absolute or relative, as <c>java.net.URI</c> reads it).</summary>
    public static bool IsValidIdentifierScheme(string? scheme)
    {
        if (string.IsNullOrEmpty(scheme))
        {
            return true;
        }

        for (var i = 0; i < scheme.Length; ++i)
        {
            var c = scheme[i];
            if (c <= ' ' || c == 0x7F || c is '"' or '<' or '>' or '\\' or '^' or '`' or '{' or '|' or '}')
            {
                return false;
            }

            if (c == '%' && !(i + 2 < scheme.Length && Uri.IsHexDigit(scheme[i + 1]) && Uri.IsHexDigit(scheme[i + 2])))
            {
                return false;
            }
        }

        // a scheme part must start with a letter; a fragment only once
        var colon = scheme.IndexOf(':');
        var firstSeparator = scheme.IndexOfAny(['/', '?', '#']);
        if (colon == 0 || (colon > 0 && (firstSeparator < 0 || colon < firstSeparator) && !IsUriScheme(scheme[..colon])))
        {
            return false;
        }

        var hash = scheme.IndexOf('#');
        return hash < 0 || scheme.IndexOf('#', hash + 1) < 0;
    }

    private static bool IsUriScheme(string s)
        => s.Length > 0 && char.IsAsciiLetter(s[0]) && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.');

    /// <inheritdoc/>
    public override string? DefaultDocumentTypeIdentifierScheme => DefaultDocumentTypeScheme;

    /// <inheritdoc/>
    public override bool IsDocumentTypeIdentifierCaseInsensitive(string? scheme) => scheme == DefaultDocumentTypeScheme;

    /// <inheritdoc/>
    public override bool IsDocumentTypeIdentifierSchemeValid(string? scheme) => IsValidIdentifierScheme(scheme);

    /// <inheritdoc/>
    public override bool IsParticipantIdentifierCaseInsensitive(string? scheme)
        => string.Equals(scheme, ParticipantSchemeIso6523ActorIdUpis, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public override bool IsParticipantIdentifierSchemeValid(string? scheme) => IsValidIdentifierScheme(scheme);

    /// <inheritdoc/>
    public override string? DefaultProcessIdentifierScheme => DefaultProcessScheme;

    /// <inheritdoc/>
    public override bool IsProcessIdentifierCaseInsensitive(string? scheme) => scheme == DefaultProcessScheme;
}

/// <summary>OASIS BDXR SMP 1 identifiers.</summary>
public sealed class Bdxr1IdentifierFactory : BdxrIdentifierFactoryBase
{
    /// <summary>The instance.</summary>
    public static readonly Bdxr1IdentifierFactory Instance = new();

    private Bdxr1IdentifierFactory()
    {
    }

    /// <inheritdoc/>
    public override SmpIdentifierType Type => SmpIdentifierType.Bdxr1;
}

/// <summary>OASIS BDXR SMP 2 identifiers.</summary>
public sealed class Bdxr2IdentifierFactory : BdxrIdentifierFactoryBase
{
    /// <summary>The instance.</summary>
    public static readonly Bdxr2IdentifierFactory Instance = new();

    private Bdxr2IdentifierFactory()
    {
    }

    /// <inheritdoc/>
    public override SmpIdentifierType Type => SmpIdentifierType.Bdxr2;
}

/// <summary>DBNAlliance identifiers: BDXR SMP 2 rules, document types and processes ignore case in every scheme.</summary>
public sealed class DbnAllianceIdentifierFactory : BdxrIdentifierFactoryBase
{
    /// <summary>The instance.</summary>
    public static readonly DbnAllianceIdentifierFactory Instance = new();

    private DbnAllianceIdentifierFactory()
    {
    }

    /// <inheritdoc/>
    public override SmpIdentifierType Type => SmpIdentifierType.DbnAlliance;

    /// <inheritdoc/>
    public override bool IsDocumentTypeIdentifierCaseInsensitive(string? scheme) => true;

    /// <inheritdoc/>
    public override bool IsProcessIdentifierCaseInsensitive(string? scheme) => true;
}

/// <summary>
/// Percent encoding of identifiers in URL paths: RFC 3986 unreserved characters are kept, all others percent encoded.
/// Unlike peppol-commons, a space is <c>%20</c> and not <c>+</c>, which stays a plus in a path.
/// </summary>
public static class SmpUrlCoder
{
    /// <summary>The UTF-8 bytes of the text percent encoded; letters, digits and <c>-_.~</c> stay.</summary>
    public static string Encode(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var ret = new StringBuilder(value.Length * 2);
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            var c = (char)b;
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~')
            {
                ret.Append(c);
            }
            else
            {
                ret.Append('%').Append(b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return ret.ToString();
    }

    /// <summary>The percent encoded URI form of an identifier, e.g. <c>iso6523-actorid-upis%3A%3A9915%3Atest</c>.</summary>
    public static string EncodeIdentifier(ISmpIdentifier id) => Encode(id.UriEncoded);

    /// <summary>Decodes <c>%XX</c> sequences of UTF-8 and <c>+</c> as space. Returns <c>null</c> for a broken sequence.</summary>
    public static string? DecodeQueryComponent(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return DecodePath(value.Replace('+', ' '));
    }

    /// <summary>
    /// Decodes <c>%XX</c> sequences of UTF-8 (a <c>+</c> stays, as in a URL path). Returns <c>null</c> for a broken sequence.
    /// </summary>
    public static string? DecodePath(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!value.Contains('%'))
        {
            return value;
        }

        var bytes = new List<byte>(value.Length);
        for (var i = 0; i < value.Length; ++i)
        {
            var c = value[i];
            if (c == '%')
            {
                if (i + 2 >= value.Length || !Uri.IsHexDigit(value[i + 1]) || !Uri.IsHexDigit(value[i + 2]))
                {
                    return null;
                }

                bytes.Add((byte)((Uri.FromHex(value[i + 1]) << 4) | Uri.FromHex(value[i + 2])));
                i += 2;
            }
            else
            {
                var next = value.IndexOf('%', i);
                var end = next < 0 ? value.Length : next;
                bytes.AddRange(Encoding.UTF8.GetBytes(value[i..end]));
                i = end - 1;
            }
        }

        try
        {
            return new UTF8Encoding(false, true).GetString([.. bytes]);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
