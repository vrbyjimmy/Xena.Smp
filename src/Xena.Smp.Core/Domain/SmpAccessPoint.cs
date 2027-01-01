// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;

namespace Xena.Smp.Domain;

/// <summary>
/// An Access Point: a named endpoint URL with its certificate, shared by any number of endpoints. Changing the URL or
/// the certificate of an Access Point changes all endpoints that reference it (Access Point extension of the phoss-SMP fork).
/// </summary>
public sealed class SmpAccessPoint
{
    /// <summary>Creates an Access Point.</summary>
    public SmpAccessPoint(string id, string name, string? endpointReference, string? certificate)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(name);
        Id = id;
        Name = name;
        EndpointReference = endpointReference;
        Certificate = certificate;
    }

    /// <summary>The unique ID (a UUID).</summary>
    public string Id { get; }

    /// <summary>The unique name (case-insensitive), see <see cref="SmpAccessPointHelper.IsValidName"/>.</summary>
    public string Name { get; set; }

    /// <summary>The endpoint URL.</summary>
    public string? EndpointReference { get; set; }

    /// <summary>The certificate (PEM or base64).</summary>
    public string? Certificate { get; set; }

    /// <summary>Whether the name equals the other name, ignoring case and outer spaces.</summary>
    public bool HasSameName(string? name) => SmpAccessPointHelper.CreateNameLookupKey(Name) == SmpAccessPointHelper.CreateNameLookupKey(name);
}

/// <summary>Rules of Access Points.</summary>
public static partial class SmpAccessPointHelper
{
    /// <summary>Maximum length of a name.</summary>
    public const int NameMaxLength = 64;

    /// <summary>
    /// The prefix that makes an endpoint reference of the REST API a reference to an Access Point by name, e.g.
    /// <c>accesspoint:my-ap</c>.
    /// </summary>
    public const string RestAccessPointPrefix = "accesspoint:";

    /// <summary>A new unique ID.</summary>
    public static string CreateUniqueId() => Guid.NewGuid().ToString();

    /// <summary>The key names are compared by: trimmed and lower case.</summary>
    public static string CreateNameLookupKey(string? name) => (name ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>Whether a name is valid: 1-64 characters, a letter or digit first, then letters, digits, dots, dashes, underscores.</summary>
    public static bool IsValidName(string? name) => name is { Length: > 0 and <= NameMaxLength } && NameRegex().IsMatch(name);

    /// <summary>The REST reference of an Access Point name.</summary>
    public static string CreateRestReference(string name) => RestAccessPointPrefix + name;

    /// <summary>The Access Point name of a REST endpoint reference, or <c>null</c> if it is no Access Point reference.</summary>
    public static string? GetAccessPointNameFromRestReference(string? endpointReference)
    {
        if (endpointReference is null)
        {
            return null;
        }

        var trimmed = endpointReference.Trim();
        if (!trimmed.StartsWith(RestAccessPointPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = trimmed[RestAccessPointPrefix.Length..].Trim();
        return name.Length == 0 ? null : name;
    }

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9._\\-]*\\z")]
    private static partial Regex NameRegex();
}
