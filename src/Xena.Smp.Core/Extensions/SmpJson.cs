// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Xena.Smp.Extensions;

/// <summary>
/// JSON settings shared by everything Xena.Smp stores as JSON text: compact output, no escaping of
/// <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c> and non-ASCII letters, so that the stored text matches what phoss-SMP writes.
/// </summary>
public static class SmpJson
{
    /// <summary>The writer options.</summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    /// <summary>Writes a node compactly.</summary>
    public static string Write(JsonNode node) => node.ToJsonString(Options);

    private static readonly JsonDocumentOptions ParseOptions = new() { AllowDuplicateProperties = false };

    /// <summary>Parses JSON text, returning <c>null</c> on empty or invalid input; an object naming a member twice is invalid.</summary>
    public static JsonNode? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json, documentOptions: ParseOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads a string member of an object; numbers and booleans are returned as text, other kinds as <c>null</c>.</summary>
    public static string? GetString(JsonObject obj, string name)
    {
        if (!obj.TryGetPropertyValue(name, out var node) || node is not JsonValue value)
        {
            return null;
        }

        return value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.ToJsonString(),
            _ => null,
        };
    }
}
