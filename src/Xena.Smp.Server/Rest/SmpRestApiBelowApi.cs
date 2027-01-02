// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Administration;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// Answers the REST API below <c>/api</c> too, for clients that had phoss-SMP at such an address. The API of the
/// administration is at the same place: only what is never a call of it goes to the REST API.
/// </summary>
public static class SmpRestApiBelowApi
{
    /// <summary>The first segments of the REST API that the administration does not have; <c>endpoints</c> is in both.</summary>
    private static readonly IReadOnlySet<string> RestSegments = new HashSet<string>(StringComparer.Ordinal)
    {
        "accesspoint", "businesscard", "businesscardquery", "complete", "exchange", "list", "migration", "servicegroupids", "smpquery",
        SmpRestType.Bdxr2.GetQueryPathPrefix().TrimEnd('/'),
    };

    /// <summary>Makes <c>/api</c> a part of the path base for the calls of the REST API; place it before the administration.</summary>
    public static IApplicationBuilder UseSmpRestApiBelowApi(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Use((context, next) =>
        {
            var request = context.Request;
            if (request.Path.StartsWithSegments(SmpAdministration.PathPrefix, StringComparison.Ordinal, out var rest) && IsRestApi(rest))
            {
                request.PathBase = request.PathBase.Add(SmpAdministration.PathPrefix);
                request.Path = rest;
            }

            return next(context);
        });
    }

    /// <summary>Whether the path below <c>/api</c> is one of the REST API: that of a participant (<c>scheme::value</c>) or of <see cref="RestSegments"/>.</summary>
    internal static bool IsRestApi(PathString path)
    {
        if (path.Value is not { Length: > 1 } value)
        {
            return false;
        }

        var segments = value[1..].Split('/');
        return segments[0].Contains("::", StringComparison.Ordinal)
            || RestSegments.Contains(segments[0])
            || segments is ["endpoints", _, "bulk-change"];
    }
}
