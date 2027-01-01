// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xena.Smp.Extensions;

namespace Xena.Smp.Domain;

/// <summary>Visibility of a custom property of a service group.</summary>
public enum SgCustomPropertyType
{
    /// <summary>Shown in the public REST responses (ID <c>public</c>).</summary>
    Public,

    /// <summary>Only visible to the owner and administrators (ID <c>private</c>).</summary>
    Private,
}

/// <summary>Helpers of <see cref="SgCustomPropertyType"/>.</summary>
public static class SgCustomPropertyTypes
{
    /// <summary>The ID stored in the database.</summary>
    public static string GetId(this SgCustomPropertyType type) => type == SgCustomPropertyType.Private ? "private" : "public";

    /// <summary>The type of the ID, or <c>null</c>.</summary>
    public static SgCustomPropertyType? FromId(string? id) => id switch
    {
        "public" => SgCustomPropertyType.Public,
        "private" => SgCustomPropertyType.Private,
        _ => null,
    };
}

/// <summary>A custom property of a service group: a typed name/value pair.</summary>
public sealed partial record SgCustomProperty
{
    /// <summary>Maximum length of the name.</summary>
    public const int NameMaxLength = 256;

    /// <summary>Maximum length of the value.</summary>
    public const int ValueMaxLength = 256;

    /// <summary>Creates a property; throws on an invalid name or value.</summary>
    public SgCustomProperty(SgCustomPropertyType type, string name, string value)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"Name '{name}' is invalid", nameof(name));
        }

        if (!IsValidValue(value))
        {
            throw new ArgumentException($"Value '{value}' is invalid", nameof(value));
        }

        Type = type;
        Name = name;
        Value = value;
    }

    /// <summary>The visibility.</summary>
    public SgCustomPropertyType Type { get; }

    /// <summary>The name, unique within a service group.</summary>
    public string Name { get; }

    /// <summary>The value, maybe empty.</summary>
    public string Value { get; }

    /// <summary>Whether the property is private.</summary>
    public bool IsPrivate => Type == SgCustomPropertyType.Private;

    /// <summary>Whether a name is valid: 1-256 letters, digits, dots, dashes or underscores.</summary>
    public static bool IsValidName(string? name) => name is { Length: > 0 and <= NameMaxLength } && NameRegex().IsMatch(name);

    /// <summary>Whether a character may not be in a value (it can not be kept in an XML attribute).</summary>
    public static bool IsCharacterForbiddenInValue(char c) => c is '\r' or '\n' or '\0';

    /// <summary>Whether a value is valid: at most 256 characters, none of them forbidden; empty is fine.</summary>
    public static bool IsValidValue(string? value) => value is not null && value.Length <= ValueMaxLength && !value.Any(IsCharacterForbiddenInValue) && SmpXmlText.IsValid(value);

    /// <summary>A private property.</summary>
    public static SgCustomProperty CreatePrivate(string name, string value) => new(SgCustomPropertyType.Private, name, value);

    /// <summary>A public property.</summary>
    public static SgCustomProperty CreatePublic(string name, string value) => new(SgCustomPropertyType.Public, name, value);

    /// <summary>The JSON object <c>{"type":..,"name":..,"value":..}</c>.</summary>
    public JsonObject ToJson() => new() { ["type"] = Type.GetId(), ["name"] = Name, ["value"] = Value };

    /// <summary>Reads a property of its JSON object.</summary>
    public static SgCustomProperty FromJson(JsonObject json)
    {
        var typeId = SmpJson.GetString(json, "type");
        var type = SgCustomPropertyTypes.FromId(typeId) ?? throw new InvalidOperationException($"Failed to resolve SG custom property type '{typeId}'");
        return new SgCustomProperty(type, SmpJson.GetString(json, "name") ?? string.Empty, SmpXmlText.Clean(SmpJson.GetString(json, "value") ?? string.Empty));
    }

    [GeneratedRegex("^[a-zA-Z0-9\\.\\-_]{1,256}\\z")]
    private static partial Regex NameRegex();
}

/// <summary>The custom properties of a service group, unique by name, in the order added.</summary>
public sealed class SgCustomPropertyList : IEquatable<SgCustomPropertyList>, IEnumerable<SgCustomProperty>
{
    private readonly List<SgCustomProperty> _list = [];

    /// <summary>An empty list.</summary>
    public SgCustomPropertyList()
    {
    }

    /// <summary>A list of the properties; later duplicates of a name are ignored.</summary>
    public SgCustomPropertyList(IEnumerable<SgCustomProperty>? properties)
    {
        if (properties is not null)
        {
            foreach (var property in properties)
            {
                Add(property);
            }
        }
    }

    /// <summary>The number of properties.</summary>
    public int Count => _list.Count;

    /// <summary>Whether the list is empty.</summary>
    public bool IsEmpty => _list.Count == 0;

    /// <summary>Adds a property unless its name is already there. Returns whether it was added.</summary>
    public bool Add(SgCustomProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (Contains(property.Name))
        {
            return false;
        }

        _list.Add(property);
        return true;
    }

    /// <summary>Whether a property of the name exists.</summary>
    public bool Contains(string? name) => name is not null && _list.Exists(p => p.Name == name);

    /// <summary>Removes the property of the name. Returns whether it was there.</summary>
    public bool Remove(string? name) => _list.RemoveAll(p => p.Name == name) > 0;

    /// <summary>The value of the property of the name, or <c>null</c>.</summary>
    public string? GetValue(string? name) => _list.Find(p => p.Name == name)?.Value;

    /// <summary>A copy holding only the properties matching the filter.</summary>
    public SgCustomPropertyList Filter(Func<SgCustomProperty, bool> filter) => new(_list.Where(filter));

    /// <summary>The JSON array of all properties.</summary>
    public JsonArray ToJson() => new([.. _list.Select(p => (JsonNode)p.ToJson())]);

    /// <summary>Reads a list of its JSON array.</summary>
    public static SgCustomPropertyList FromJson(JsonArray json) => new(json.OfType<JsonObject>().Select(SgCustomProperty.FromJson));

    /// <summary>The text stored in the database: <c>null</c> for no property, else the compact JSON array.</summary>
    public static string? ToDatabaseString(SgCustomPropertyList? list) => list is null || list.IsEmpty ? null : SmpJson.Write(list.ToJson());

    /// <summary>Reads the text stored in the database; <c>null</c> for empty or unreadable text.</summary>
    public static SgCustomPropertyList? FromDatabaseString(string? json) => SmpJson.TryParse(json) is JsonArray array ? FromJson(array) : null;

    /// <inheritdoc/>
    public IEnumerator<SgCustomProperty> GetEnumerator() => _list.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    public bool Equals(SgCustomPropertyList? other) => other is not null && _list.SequenceEqual(other._list);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as SgCustomPropertyList);

    /// <inheritdoc/>
    public override int GetHashCode() => _list.Count;
}

/// <summary>A custom property of a known meaning, whose value must follow a rule (<c>ESGPredefinedCustomProperty</c> of phoss-SMP).</summary>
public sealed partial record SgPredefinedCustomProperty(string Name, string DisplayName, string ValueRule, Func<string, bool> IsSpecificValueValid)
{
    /// <summary>The Croatian OIB number (<c>hr.oib</c>): 11 digits.</summary>
    public static readonly SgPredefinedCustomProperty HrOib = new("hr.oib", "Croatian OIB number", "Must be 11 digit numerical", v => OibRegex().IsMatch(v));

    /// <summary>All predefined properties.</summary>
    public static IReadOnlyList<SgPredefinedCustomProperty> All { get; } = [HrOib];

    /// <summary>The predefined property of the name, or <c>null</c>.</summary>
    public static SgPredefinedCustomProperty? Of(string? name) => All.FirstOrDefault(p => p.Name == name);

    /// <summary>Whether the value is valid for a custom property at all and for this one.</summary>
    public bool IsValueValid(string? value) => SgCustomProperty.IsValidValue(value) && IsSpecificValueValid(value!);

    [GeneratedRegex("^[0-9]{11}\\z")]
    private static partial Regex OibRegex();
}
