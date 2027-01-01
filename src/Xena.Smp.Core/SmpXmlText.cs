// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;

namespace Xena.Smp;

/// <summary>Texts that come from outside of XML but are written into XML.</summary>
public static partial class SmpXmlText
{
    /// <summary>
    /// Reads an <c>xs:dateTime</c> (or an <c>xs:date</c>, its start), in the given zone (UTC) without one of its own. Not the formats of any
    /// culture: <c>05/02/2027</c> would be read as another day than meant.
    /// </summary>
    public static bool TryParseDateTime(string text, out DateTimeOffset value, SmpTimeZone? timeZone = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        value = default;
        text = text.Trim();
        if (!DateTimeRegex().IsMatch(text))
        {
            return false;
        }

        if (text.Length > 10 && text[10] != 'T')
        {
            text = text.Insert(10, "T00:00:00");
        }

        if (ZoneRegex().IsMatch(text))
        {
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
        }

        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return false;
        }

        value = (timeZone ?? SmpTimeZone.Utc).FromLocal(local);
        return true;
    }

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}(T[0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]+)?)?)?(Z|[+-][0-9]{2}:[0-9]{2})?\z")]
    private static partial Regex DateTimeRegex();

    [GeneratedRegex(@"(Z|[+-][0-9]{2}:[0-9]{2})\z")]
    private static partial Regex ZoneRegex();

    /// <summary>The text with U+FFFD in place of what XML 1.0 can not hold: for old data that was stored unchecked.</summary>
    public static string Clean(string text)
    {
        if (IsValid(text))
        {
            return text;
        }

        // replaces unpaired surrogates, then the rest
        return string.Concat(text.EnumerateRunes().Select(r => r.Value > char.MaxValue || XmlConvert.IsXmlChar((char)r.Value) ? r.ToString() : "\uFFFD"));
    }

    /// <summary>Whether XML 1.0 can hold every character of the text.</summary>
    public static bool IsValid(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i]))
            {
                continue;
            }

            if (i + 1 >= text.Length || !XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
            {
                return false;
            }

            i++;
        }

        return true;
    }
}
