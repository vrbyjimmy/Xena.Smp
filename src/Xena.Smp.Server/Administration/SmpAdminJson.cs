// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Xena.Smp.Server.Administration;

/// <summary>The JSON of the API of the administration.</summary>
public static class SmpAdminJson
{
    /// <summary>
    /// Sets the options: names in camel case, enums as text, and nothing left out by mistake: a missing property or a
    /// <c>null</c> that is not allowed is refused, it does not become <c>false</c>.
    /// </summary>
    public static void Configure(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.RespectNullableAnnotations = true;
        options.RespectRequiredConstructorParameters = true;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.Converters.Add(new TextConverter());
    }

    /// <summary>Refuses texts that PostgreSQL or the published XML can not hold: control characters, such as the soft line break of Word, and half surrogate pairs.</summary>
    private sealed class TextConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException();
            }

            try
            {
                return reader.GetString() is { } text && SmpXmlText.IsValid(text) ? text : throw new JsonException("The text has an invalid character");
            }
            catch (InvalidOperationException ex)
            {
                throw new JsonException("The text has an invalid character", ex);
            }
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }
}
