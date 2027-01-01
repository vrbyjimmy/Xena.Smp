// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenTelemetry;

namespace Xena.Smp.Server.Telemetry;

/// <summary>
/// Takes the migration key out of the spans: the path of <c>PUT /migration/inbound/{participant}/{key}</c> has it, and as
/// long as the call has not succeeded, whoever knows the key can take the participant over. Any path that looks like it is
/// cut, also one that is answered 403 or 404.
/// </summary>
internal sealed partial class SmpMigrationKeyRedactor : BaseProcessor<Activity>
{
    private static readonly string[] Tags = ["url.path", "url.full", "http.target", "http.url"];

    /// <inheritdoc/>
    public override void OnEnd(Activity data)
    {
        foreach (var tag in Tags)
        {
            if (data.GetTagItem(tag) is string path && Redact(path) is var redacted && redacted != path)
            {
                data.SetTag(tag, redacted);
            }
        }
    }

    /// <summary>The path without what follows <c>migration/inbound/</c>.</summary>
    internal static string Redact(string path) => KeyPath().Replace(path, "$1***");

    [GeneratedRegex("(migration/+inbound/+).+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex KeyPath();
}
