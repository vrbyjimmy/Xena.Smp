// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Xena.Smp.Server.Administration;

/// <summary>
/// Limits how many passwords and two-factor codes a client address tries on this node. Checking a password takes much
/// time on purpose, and one address could else try few passwords of very many users, which no lockout stops.
/// </summary>
public sealed class SmpLoginRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string>? _limiter;
    private readonly IReadOnlyList<System.Net.IPNetwork> _trustedProxies;

    /// <summary>The limiter of the configuration.</summary>
    public SmpLoginRateLimiter(IOptions<SmpServerOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _trustedProxies = options.Value.GetTrustedProxies();
        var limit = options.Value.Administration.LoginAttemptsPerMinute;
        if (limit > 0)
        {
            _limiter = PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetSlidingWindowLimiter(
                key, _ => new SlidingWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6, QueueLimit = 0 }));
        }
    }

    /// <summary>Counts an attempt of the client.</summary>
    /// <exception cref="SmpAdminException">There were too many (429).</exception>
    public void Count(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_limiter is null)
        {
            return;
        }

        using var lease = _limiter.AttemptAcquire(SmpClientAddress.GetPartition(SmpClientAddress.Get(context, _trustedProxies)));
        if (!lease.IsAcquired)
        {
            context.Response.Headers.RetryAfter = "60";
            throw new SmpAdminException(StatusCodes.Status429TooManyRequests, "TooManyAttempts", "Too many attempts. Wait a minute and try again.");
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _limiter?.Dispose();
}
