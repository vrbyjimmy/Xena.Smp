// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports the client of the Peppol Directory (https://github.com/phax/peppol-directory), Copyright Philip Helger.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.PeppolDirectory;

/// <summary>A failed call to the Peppol Directory.</summary>
public sealed class SmpDirectoryException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// The calls to the indexer of the Peppol Directory (<c>PDClient</c>). The Directory only learns that a participant
/// changed; it then reads the business card from this SMP itself.
/// </summary>
public sealed class SmpDirectoryClient(SmpOutboundHttp http, IOptions<SmpServerOptions> options)
{
    private const string IndexerPath = "indexer/1.0/";

    /// <summary>Whether the address of the Directory in the settings can be used.</summary>
    public static bool IsConfigured(SmpSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return TryGetIndexerUrl(settings, out _);
    }

    /// <summary>Asks the Directory to read the business card of the participant.</summary>
    /// <exception cref="SmpDirectoryException">It did not take the request.</exception>
    public Task AddAsync(SmpSettings settings, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(participantId.UriEncoded));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain") { CharSet = "utf-8" };
        return SendAsync(settings, HttpMethod.Put, "add", string.Empty, content, cancellationToken);
    }

    /// <summary>Asks the Directory to forget the participant.</summary>
    /// <exception cref="SmpDirectoryException">It did not take the request.</exception>
    public Task DeleteAsync(SmpSettings settings, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        return SendAsync(settings, HttpMethod.Delete, "delete", SmpIdentifierHelper.GetUriPercentEncoded(participantId.Scheme, participantId.Value), null, cancellationToken);
    }

    private static bool TryGetIndexerUrl(SmpSettings settings, out Uri url)
    {
        var host = settings.DirectoryHostName.Trim();
        return Uri.TryCreate((host.EndsWith('/') ? host : host + "/") + IndexerPath, UriKind.Absolute, out url!) && url.Scheme is "http" or "https";
    }

    private async Task SendAsync(SmpSettings settings, HttpMethod method, string operation, string path, HttpContent? content, CancellationToken cancellationToken)
    {
        if (!TryGetIndexerUrl(settings, out var url))
        {
            throw new SmpDirectoryException($"The Peppol Directory URL '{settings.DirectoryHostName}' is invalid");
        }

        await SmpTelemetry.TraceAsync(
            "smp.directory " + operation,
            async () =>
            {
                using var request = new HttpRequestMessage(method, url.AbsoluteUri + path) { Content = content };
                try
                {
                    var (status, _) = await http.SendAsync(request, options.Value.Directory.RequestTimeout, cancellationToken, isDirectory: true);
                    return status is >= 200 and < 300 ? status : throw new SmpDirectoryException($"The Peppol Directory '{url.Host}' answered with HTTP status {status}");
                }
                catch (Exception ex) when (ex is HttpRequestException or TimeoutException or IOException)
                {
                    throw new SmpDirectoryException($"The Peppol Directory '{url.Host}' can not be reached: {ex.Message}", ex);
                }
            },
            ActivityKind.Client,
            url.Host);
    }
}
