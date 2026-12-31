// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Xml;

namespace Xena.Smp;

/// <summary>Texts that come from outside of XML but are written into XML.</summary>
public static class SmpXmlText
{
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
