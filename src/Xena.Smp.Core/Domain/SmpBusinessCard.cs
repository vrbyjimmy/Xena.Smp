// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Nodes;
using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Domain;

/// <summary>A name of a business entity, maybe with its language.</summary>
public sealed record SmpBusinessCardName(string Name, string? LanguageCode)
{
    /// <summary>The JSON object <c>{"name":..,"language":..}</c>.</summary>
    public JsonObject ToJson()
    {
        var ret = new JsonObject { ["name"] = Name };
        if (LanguageCode is not null)
        {
            ret["language"] = LanguageCode;
        }

        return ret;
    }

    /// <summary>Reads a name of its JSON object; <c>null</c> without a name.</summary>
    public static SmpBusinessCardName? FromJson(JsonObject json)
        => SmpJson.GetString(json, "name") is { } name ? new SmpBusinessCardName(name, SmpJson.GetString(json, "language")) : null;
}

/// <summary>An identifier of a business entity.</summary>
public sealed record SmpBusinessCardIdentifier(string Id, string Scheme, string Value)
{
    /// <summary>Creates an identifier with a new ID.</summary>
    public SmpBusinessCardIdentifier(string scheme, string value)
        : this(Guid.NewGuid().ToString(), scheme, value)
    {
    }
}

/// <summary>A contact of a business entity.</summary>
public sealed record SmpBusinessCardContact(string Id, string? Type, string? Name, string? PhoneNumber, string? Email)
{
    /// <summary>Creates a contact with a new ID.</summary>
    public SmpBusinessCardContact(string? type, string? name, string? phoneNumber, string? email)
        : this(Guid.NewGuid().ToString(), type, name, phoneNumber, email)
    {
    }
}

/// <summary>A business entity of a business card.</summary>
public sealed class SmpBusinessCardEntity
{
    /// <summary>Creates an entity.</summary>
    public SmpBusinessCardEntity(string? id = null) => Id = string.IsNullOrEmpty(id) ? CreateOrderedId() : id;

    /// <summary>The unique ID.</summary>
    public string Id { get; }

    /// <summary>The names (at least one).</summary>
    public List<SmpBusinessCardName> Names { get; } = [];

    /// <summary>The ISO 3166 country code.</summary>
    public string CountryCode { get; set; } = string.Empty;

    /// <summary>The geographical information.</summary>
    public string? GeographicalInformation { get; set; }

    /// <summary>The identifiers.</summary>
    public List<SmpBusinessCardIdentifier> Identifiers { get; } = [];

    /// <summary>The website URIs.</summary>
    public List<string> WebsiteUris { get; } = [];

    /// <summary>The contacts.</summary>
    public List<SmpBusinessCardContact> Contacts { get; } = [];

    /// <summary>The additional information.</summary>
    public string? AdditionalInformation { get; set; }

    /// <summary>The registration date.</summary>
    public DateOnly? RegistrationDate { get; set; }

    /// <summary>Whether there is exactly one name and it has no language (then it is stored in the plain name column).</summary>
    public bool IsSingleNameWithoutLanguage => Names.Count == 1 && Names[0].LanguageCode is null;

    /// <summary>The JSON array of all names.</summary>
    public JsonArray NamesToJson() => new([.. Names.Select(n => (JsonNode)n.ToJson())]);

    private static long _lastId;

    // entities are read in the order of their IDs, so IDs made one after the other must ascend, within a millisecond too
    private static string CreateOrderedId()
    {
        long last, next;
        do
        {
            last = Interlocked.Read(ref _lastId);
            next = Math.Max(last + 1, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }
        while (Interlocked.CompareExchange(ref _lastId, next, last) != last);

        return Guid.CreateVersion7(DateTimeOffset.FromUnixTimeMilliseconds(next)).ToString();
    }
}

/// <summary>The business card of a service group: the data published to the Peppol Directory.</summary>
public sealed class SmpBusinessCard
{
    /// <summary>Creates a business card.</summary>
    public SmpBusinessCard(ParticipantIdentifier participantId, IEnumerable<SmpBusinessCardEntity> entities)
    {
        ParticipantId = participantId ?? throw new ArgumentNullException(nameof(participantId));
        Entities = [.. entities];
    }

    /// <summary>The ID: the URI form of the participant identifier.</summary>
    public string Id => ParticipantId.UriEncoded;

    /// <summary>The participant identifier.</summary>
    public ParticipantIdentifier ParticipantId { get; }

    /// <summary>The entities.</summary>
    public List<SmpBusinessCardEntity> Entities { get; }
}
