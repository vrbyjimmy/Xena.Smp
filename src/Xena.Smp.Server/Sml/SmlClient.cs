// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics;
using System.Net.Http.Headers;
using System.Xml.Linq;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Telemetry;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Sml;

/// <summary>
/// The calls to an SML (<c>ManageParticipantIdentifierServiceCaller</c>, <c>ManageServiceMetadataServiceCaller</c> and
/// <c>BDMSLClient</c> of peppol-sml-client). Each throws an <see cref="SmlException"/> when it fails.
/// </summary>
public sealed class SmlClient(SmpOutboundHttp http, SmlInfo sml, TimeSpan timeout)
{
    /// <summary>The SML.</summary>
    public SmlInfo Sml => sml;

    // ---- participants

    /// <summary>Registers a participant.</summary>
    public Task CreateParticipantAsync(string smpId, ParticipantIdentifier participantId, CancellationToken cancellationToken)
        => CallParticipantsAsync("createIn", SmlMessages.Participant("CreateParticipantIdentifier", smpId, participantId), cancellationToken);

    /// <summary>Registers several participants: all or none.</summary>
    public Task CreateParticipantsAsync(string smpId, IEnumerable<ParticipantIdentifier> participantIds, CancellationToken cancellationToken)
        => CallParticipantsAsync("createListIn", SmlMessages.Participants("CreateList", smpId, participantIds), cancellationToken);

    /// <summary>Removes a participant.</summary>
    public Task DeleteParticipantAsync(string smpId, ParticipantIdentifier participantId, CancellationToken cancellationToken)
        => CallParticipantsAsync("deleteIn", SmlMessages.Participant("DeleteParticipantIdentifier", smpId, participantId), cancellationToken);

    /// <summary>Removes several participants: all or none.</summary>
    public Task DeleteParticipantsAsync(string smpId, IEnumerable<ParticipantIdentifier> participantIds, CancellationToken cancellationToken)
        => CallParticipantsAsync("deleteListIn", SmlMessages.Participants("DeleteList", smpId, participantIds), cancellationToken);

    /// <summary>A page of the participants of the SMP; without an ID the first.</summary>
    public async Task<SmlParticipantPage> ListParticipantsAsync(string smpId, string? pageId, CancellationToken cancellationToken)
        => SmlMessages.ReadPage(await CallParticipantsAsync("listIn", SmlMessages.PageRequest(smpId, pageId), cancellationToken, needsSoap: true));

    /// <summary>Tells the SML the key with which another SMP may take the participant over.</summary>
    public Task PrepareMigrationAsync(string smpId, ParticipantIdentifier participantId, string migrationKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(migrationKey);
        return CallParticipantsAsync("prepareMigrateIn", SmlMessages.Migration("PrepareMigrationRecord", smpId, participantId, migrationKey), cancellationToken, migrationKey);
    }

    /// <summary>Takes a prepared migration back: a preparation with an empty key (DomiSML from 5.1).</summary>
    public Task CancelMigrationAsync(string smpId, ParticipantIdentifier participantId, CancellationToken cancellationToken)
        => CallParticipantsAsync("prepareMigrateIn", SmlMessages.Migration("PrepareMigrationRecord", smpId, participantId, string.Empty), cancellationToken);

    /// <summary>Takes a participant over from another SMP.</summary>
    public Task CompleteMigrationAsync(string smpId, ParticipantIdentifier participantId, string migrationKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(migrationKey);
        return CallParticipantsAsync("migrateIn", SmlMessages.Migration("CompleteMigrationRecord", smpId, participantId, migrationKey), cancellationToken, migrationKey);
    }

    // ---- the SMP

    /// <summary>Registers the SMP.</summary>
    public Task CreatePublisherAsync(SmlPublisher publisher, CancellationToken cancellationToken)
        => CallPublishersAsync("createIn", SmlMessages.Publisher("CreateServiceMetadataPublisherService", publisher), cancellationToken);

    /// <summary>What the SML knows of the SMP.</summary>
    public async Task<SmlPublisher> ReadPublisherAsync(string smpId, CancellationToken cancellationToken)
    {
        // the addresses are not used, but without them the SML answers with a fault
        var request = new SmlPublisher(smpId, "http://dummy.example.org", SmlMessages.PhysicalAddress);
        return SmlMessages.ReadPublisher(await CallPublishersAsync("readIn", SmlMessages.Publisher("ReadServiceMetadataPublisherService", request), cancellationToken), smpId);
    }

    /// <summary>Changes the address of the SMP.</summary>
    public Task UpdatePublisherAsync(SmlPublisher publisher, CancellationToken cancellationToken)
        => CallPublishersAsync("updateIn", SmlMessages.Publisher("UpdateServiceMetadataPublisherService", publisher), cancellationToken);

    /// <summary>Removes the SMP with all its participants.</summary>
    public Task DeletePublisherAsync(string smpId, CancellationToken cancellationToken)
        => CallPublishersAsync("deleteIn", SmlMessages.PublisherId(smpId), cancellationToken);

    /// <summary>Announces the next certificate of the SMP; without a date it is valid from the start of its validity.</summary>
    public Task PrepareChangeCertificateAsync(string pem, DateOnly? migrationDate, CancellationToken cancellationToken)
        => CallAsync(
            sml.ManagementServiceUrl + SmlMessages.BdmslPath,
            "prepareChangeCertificateIn",
            SmlMessages.BdmslAction("prepareChangeCertificateIn"),
            SmlMessages.PrepareChangeCertificate(pem, migrationDate),
            cancellationToken);

    private Task<XElement?> CallParticipantsAsync(string operation, XElement body, CancellationToken cancellationToken, string? secret = null, bool needsSoap = false)
        => CallAsync(sml.ManageParticipantIdentifierEndpointAddress, "participant." + operation, SmlMessages.ParticipantAction(operation), body, cancellationToken, secret, needsSoap);

    private Task<XElement?> CallPublishersAsync(string operation, XElement body, CancellationToken cancellationToken)
        => CallAsync(sml.ManageServiceMetaDataEndpointAddress, "smp." + operation, SmlMessages.PublisherAction(operation), body, cancellationToken);

    private async Task<XElement?> CallAsync(string url, string operation, string soapAction, XElement body, CancellationToken cancellationToken, string? secret = null, bool needsSoap = false)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new SmlException(SmlErrorKind.Communication, $"The URL '{url}' of the SML is invalid");
        }

        return await SmpTelemetry.TraceAsync(
            "smp.sml " + operation,
            async () =>
            {
                using var content = new ByteArrayContent(SmpXmlWriter.ToBytes(SmlMessages.Envelope(body)));
                content.Headers.ContentType = new MediaTypeHeaderValue("text/xml") { CharSet = "utf-8" };
                using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content };
                request.Headers.TryAddWithoutValidation("SOAPAction", "\"" + soapAction + "\"");
                try
                {
                    var (status, bytes) = await http.SendAsync(request, timeout, cancellationToken);
                    return Read(status, bytes, needsSoap);
                }
                catch (SmlException ex) when (secret is not null && ex.Message.Contains(secret, StringComparison.Ordinal))
                {
                    // the message goes to the log and to the caller
                    throw new SmlException(ex.Kind, ex.Message.Replace(secret, "***", StringComparison.Ordinal), null);
                }
                catch (Exception ex) when (ex is HttpRequestException or TimeoutException or IOException)
                {
                    throw new SmlException(SmlErrorKind.Communication, $"The SML '{uri.Host}' can not be reached: {(ex.InnerException is { } inner and not OperationCanceledException ? ex.Message + " " + inner.Message : ex.Message)}", ex);
                }
            },
            ActivityKind.Client,
            uri.Host);
    }

    private static XElement? Read(int status, byte[] bytes, bool needsSoap)
    {
        // a fault has status 500; an empty answer is one of a call that returns nothing
        if (bytes.Length == 0 && status is >= 200 and < 300 && !needsSoap)
        {
            return null;
        }

        XDocument document;
        try
        {
            document = SmpXmlReader.Parse(bytes);
        }
        catch (SmpBadRequestException ex)
        {
            throw NoSoap(status, ex);
        }

        if (status is not (>= 200 and < 300) && document.Root?.Name != SmlMessages.Soap + "Envelope")
        {
            throw NoSoap(status, null);
        }

        var body = SmlMessages.ReadBody(document);
        return status is >= 200 and < 300 ? body : throw NoSoap(status, null);
    }

    private static SmlException NoSoap(int status, Exception? ex)
        => new(status is 401 or 403 ? SmlErrorKind.Unauthorized : SmlErrorKind.Communication, $"The SML answered with HTTP status {status} and no SOAP message", ex);
}
