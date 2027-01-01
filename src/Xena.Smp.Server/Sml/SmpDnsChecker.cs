// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using DnsClient;
using DnsClient.Protocol;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Identifiers;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Sml;

/// <summary>Reads NAPTR records of the DNS.</summary>
public interface INaptrResolver
{
    /// <summary>The NAPTR records of a name; empty when it has none or does not exist.</summary>
    /// <exception cref="IOException">The DNS did not answer.</exception>
    Task<IReadOnlyList<NaptrRecord>> ResolveAsync(string name, CancellationToken cancellationToken);
}

/// <summary>Asks the DNS servers of the options, else those of the system. Nothing is cached: the answer of now matters.</summary>
public sealed class NaptrResolver : INaptrResolver
{
    private readonly Lazy<LookupClient> _client;

    /// <summary>Uses the DNS servers of the options.</summary>
    public NaptrResolver(IOptions<SmpServerOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var servers = options.Value.DnsCheck.GetServers();
        _client = new Lazy<LookupClient>(() => new LookupClient(CreateOptions(servers)));
    }

    /// <summary>The options for these servers, or for those of the system when there are none.</summary>
    public static LookupClientOptions CreateOptions(IReadOnlyList<System.Net.IPAddress> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);

        // the constructor with servers refuses an empty list
        var options = servers.Count == 0 ? new LookupClientOptions { AutoResolveNameServers = true } : new LookupClientOptions([.. servers]) { AutoResolveNameServers = false };
        options.UseCache = false;
        options.Retries = 2;
        options.Timeout = TimeSpan.FromSeconds(5);
        return options;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<NaptrRecord>> ResolveAsync(string name, CancellationToken cancellationToken)
    {
        IDnsQueryResponse response;
        try
        {
            response = await _client.Value.QueryAsync(DnsString.Parse(name + "."), QueryType.NAPTR, QueryClass.IN, cancellationToken);
        }
        catch (Exception ex) when (ex is DnsResponseException or System.Net.Sockets.SocketException or InvalidOperationException or ArgumentException)
        {
            throw new IOException(ex.Message, ex);
        }

        if (response.HasError && response.Header.ResponseCode != DnsHeaderResponseCode.NotExistentDomain)
        {
            throw new IOException(response.ErrorMessage);
        }

        return [.. response.Answers.OfType<NAPtrRecord>().Select(r => new NaptrRecord(r.Order, r.Preference, r.Flags, r.Services, r.RegularExpression))];
    }
}

/// <summary>What the DNS says about a participant.</summary>
public enum DnsCheckState
{
    /// <summary>It names an SMP.</summary>
    Resolved,

    /// <summary>The participant is not registered.</summary>
    NotRegistered,

    /// <summary>The DNS did not answer.</summary>
    LookupFailed,
}

/// <summary>The result of the check of a participant.</summary>
public sealed record DnsCheckEntry(ParticipantIdentifier ParticipantId, DnsCheckState State, string DnsName, string? SmpUrl = null, string? Error = null);

/// <summary>Checks whether senders find the participants in the DNS zone of the SML (<c>DNSChecker</c> of phoss-SMP).</summary>
public sealed class SmpDnsChecker(INaptrResolver resolver, SettingsManager settings, SmlInfoManager smlInfos, IOptions<SmpServerOptions> options)
{
    /// <summary>Checks the participants, several at a time; the results are in their order.</summary>
    /// <exception cref="SmpPreconditionFailedException">No SML is selected.</exception>
    public async Task<IReadOnlyList<DnsCheckEntry>> CheckAsync(IReadOnlyList<ParticipantIdentifier> participantIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participantIds);
        var sml = await smlInfos.GetAsync((await settings.GetAsync(cancellationToken)).SmlInfoId, cancellationToken)
            ?? throw new SmpPreconditionFailedException("Currently no SML is available. Please select it in the settings");
        var results = new DnsCheckEntry[participantIds.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, participantIds.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Value.DnsCheck.Parallelism), CancellationToken = cancellationToken },
            async (i, ct) => results[i] = await CheckAsync(participantIds[i], sml.DnsZone, ct));
        return results;
    }

    private async Task<DnsCheckEntry> CheckAsync(ParticipantIdentifier participantId, string dnsZone, CancellationToken cancellationToken)
    {
        var name = BdxlLookup.GetDnsName(participantId, dnsZone);
        try
        {
            return BdxlLookup.GetSmpUrl(name, await resolver.ResolveAsync(name, cancellationToken)) is { } url
                ? new DnsCheckEntry(participantId, DnsCheckState.Resolved, name, url)
                : new DnsCheckEntry(participantId, DnsCheckState.NotRegistered, name);
        }
        catch (IOException ex)
        {
            return new DnsCheckEntry(participantId, DnsCheckState.LookupFailed, name, Error: ex.Message);
        }
    }
}
