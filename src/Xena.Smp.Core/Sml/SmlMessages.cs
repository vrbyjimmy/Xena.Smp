// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports the messages of peppol-sml-client (https://github.com/phax/peppol-commons), Copyright Philip Helger.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Xml.Linq;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Sml;

/// <summary>What went wrong in a call to the SML.</summary>
public enum SmlErrorKind
{
    /// <summary>The SML could not be reached, or did not answer as an SML.</summary>
    Communication,

    /// <summary>The SML refused the request (<c>BadRequestFault</c>).</summary>
    BadRequest,

    /// <summary>The SML failed (<c>InternalErrorFault</c>).</summary>
    InternalError,

    /// <summary>The SML does not know the participant or the SMP (<c>NotFoundFault</c>).</summary>
    NotFound,

    /// <summary>The certificate of this SMP is not allowed to do that (<c>UnauthorizedFault</c>).</summary>
    Unauthorized,
}

/// <summary>A failed call to the SML.</summary>
public sealed class SmlException(SmlErrorKind kind, string message, Exception? innerException = null) : Exception(message, innerException)
{
    /// <summary>What went wrong.</summary>
    public SmlErrorKind Kind => kind;

    /// <summary>Whether the SML says that a participant is registered already; it has no fault of its own for that.</summary>
    public bool IsAlreadyRegistered => Kind == SmlErrorKind.BadRequest
        && (Message.Contains("already in use", StringComparison.OrdinalIgnoreCase) || Message.Contains("already exist", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the SML can not cancel a prepared migration (DomiSML before 5.1 wants a migration key).</summary>
    public bool IsCancelMigrationUnsupported => Kind == SmlErrorKind.BadRequest
        && Message.Contains("The migration code can not be null or empty", StringComparison.OrdinalIgnoreCase);
}

/// <summary>An SMP as the SML knows it.</summary>
/// <param name="SmpId">The ID of the SMP.</param>
/// <param name="LogicalAddress">The public URL.</param>
/// <param name="PhysicalAddress">The IP address; no SML uses it any more.</param>
public sealed record SmlPublisher(string SmpId, string? LogicalAddress, string? PhysicalAddress);

/// <summary>A page of the participants of an SMP.</summary>
/// <param name="Participants">The participants.</param>
/// <param name="NextPageId">The ID of the next page, or <c>null</c> after the last one.</param>
public sealed record SmlParticipantPage(IReadOnlyList<ParticipantIdentifier> Participants, string? NextPageId);

/// <summary>The SOAP 1.1 messages of the SML: the two services of the Peppol SML specification and the change of the certificate of the BDMSL.</summary>
public static class SmlMessages
{
    /// <summary>The namespace of SOAP 1.1.</summary>
    public static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";

    /// <summary>The namespace of the SML types.</summary>
    public static readonly XNamespace Locator = "http://busdox.org/serviceMetadata/locator/1.0/";

    /// <summary>The namespace of the identifiers.</summary>
    public static readonly XNamespace Ids = "http://busdox.org/transport/identifiers/1.0/";

    /// <summary>The namespace of the types of the BDMSL.</summary>
    public static readonly XNamespace Bdmsl = "ec:services:wsdl:BDMSL:data:1.0";

    /// <summary>The path of the BDMSL service below the management URL.</summary>
    public const string BdmslPath = "/bdmslservice";

    /// <summary>The physical address of every SMP: the element is mandatory, but no longer used.</summary>
    public const string PhysicalAddress = "1.1.1.1";

    /// <summary>The SOAP action of the service of the SMPs.</summary>
    public static string PublisherAction(string operation) => "http://busdox.org/serviceMetadata/ManageServiceMetadataService/1.0/:" + operation;

    /// <summary>The SOAP action of the service of the participants; the blanks are those of the official WSDL.</summary>
    public static string ParticipantAction(string operation) => "http://busdox.org/serviceMetadata/ManageBusinessIdentifierService/1.0/         :" + operation;

    /// <summary>The SOAP action of the BDMSL service.</summary>
    public static string BdmslAction(string operation) => "ec:services:wsdl:BDMSL:1.0:" + operation;

    /// <summary>Puts a body into an envelope.</summary>
    public static XDocument Envelope(XElement body)
        => new(new XElement(Soap + "Envelope", new XAttribute(XNamespace.Xmlns + "soapenv", Soap.NamespaceName), new XElement(Soap + "Body", body)));

    /// <summary>The body that creates, updates or reads an SMP.</summary>
    public static XElement Publisher(string elementName, SmlPublisher publisher)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        return new XElement(
            Locator + elementName,
            new XElement(
                Locator + "PublisherEndpoint",
                new XElement(Locator + "LogicalAddress", publisher.LogicalAddress),
                new XElement(Locator + "PhysicalAddress", publisher.PhysicalAddress)),
            PublisherId(publisher.SmpId));
    }

    /// <summary>The body that deletes an SMP.</summary>
    public static XElement PublisherId(string smpId) => new(Locator + "ServiceMetadataPublisherID", smpId);

    /// <summary>The body that creates or deletes one participant.</summary>
    public static XElement Participant(string elementName, string smpId, ParticipantIdentifier participantId)
        => new(Locator + elementName, PublisherId(smpId), Participant(participantId));

    /// <summary>The body that creates or deletes several participants.</summary>
    public static XElement Participants(string elementName, string smpId, IEnumerable<ParticipantIdentifier> participantIds)
        => new(Locator + elementName, participantIds.Select(Participant), PublisherId(smpId));

    /// <summary>The body that asks for a page of the participants; without an ID for the first one.</summary>
    public static XElement PageRequest(string smpId, string? pageId)
        => new(Locator + "PageRequest", PublisherId(smpId), string.IsNullOrEmpty(pageId) ? null : new XElement(Locator + "NextPageIdentifier", pageId));

    /// <summary>The body that prepares or completes a migration; an empty key cancels a prepared one.</summary>
    public static XElement Migration(string elementName, string smpId, ParticipantIdentifier participantId, string migrationKey)
        => new(Locator + elementName, PublisherId(smpId), Participant(participantId), new XElement(Locator + "MigrationKey", migrationKey));

    /// <summary>The body that announces a new certificate of the SMP to the BDMSL.</summary>
    public static XElement PrepareChangeCertificate(string pem, DateOnly? migrationDate) => new(
        Bdmsl + "PrepareChangeCertificate",
        new XElement(Bdmsl + "newCertificatePublicKey", pem),
        migrationDate is { } date ? new XElement(Bdmsl + "migrationDate", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null);

    /// <summary>The content of the body of a response, or <c>null</c> for an empty one.</summary>
    /// <exception cref="SmlException">It is a fault, or no SOAP.</exception>
    public static XElement? ReadBody(XDocument response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var body = response.Root?.Name == Soap + "Envelope" ? response.Root.Element(Soap + "Body") : null;
        if (body is null)
        {
            throw new SmlException(SmlErrorKind.Communication, "The answer of the SML is no SOAP 1.1 message");
        }

        var content = body.Elements().FirstOrDefault();
        return content?.Name == Soap + "Fault" ? throw ReadFault(content) : content;
    }

    /// <summary>The SMP of a response.</summary>
    public static SmlPublisher ReadPublisher(XElement? body, string smpId)
    {
        var endpoint = body?.Element(Locator + "PublisherEndpoint");
        return new SmlPublisher(
            Text(body, "ServiceMetadataPublisherID") ?? smpId,
            Text(endpoint, "LogicalAddress"),
            Text(endpoint, "PhysicalAddress"));
    }

    /// <summary>The page of participants of a response. For an SMP without participants DomiSML answers with an empty SOAP body.</summary>
    public static SmlParticipantPage ReadPage(XElement? body)
    {
        if (body is null)
        {
            return new SmlParticipantPage([], null);
        }

        if (body.Name != Locator + "ParticipantIdentifierPage")
        {
            // an empty list by mistake would make every participant look missing
            throw new SmlException(SmlErrorKind.Communication, "The answer of the SML has no page of participants");
        }

        return new SmlParticipantPage(
            [.. body.Elements(Ids + "ParticipantIdentifier").Select(e => new ParticipantIdentifier(e.Attribute("scheme")?.Value ?? string.Empty, e.Value.Trim()))],
            Text(body, "NextPageIdentifier"));
    }

    private static XElement Participant(ParticipantIdentifier id)
        => new(Ids + "ParticipantIdentifier", string.IsNullOrEmpty(id.Scheme) ? null : new XAttribute("scheme", id.Scheme), id.Value);

    private static SmlException ReadFault(XElement fault)
    {
        var detail = fault.Element("detail")?.Elements().FirstOrDefault();
        var kind = detail?.Name.LocalName switch
        {
            "BadRequestFault" => SmlErrorKind.BadRequest,
            "NotFoundFault" => SmlErrorKind.NotFound,
            "UnauthorizedFault" => SmlErrorKind.Unauthorized,
            _ => SmlErrorKind.InternalError,
        };
        var message = Text(detail, "FaultMessage") ?? fault.Element("faultstring")?.Value.Trim();
        return new SmlException(kind, string.IsNullOrEmpty(message) ? "The SML answered with a fault" : message);
    }

    private static string? Text(XElement? parent, string name)
        => parent?.Element(Locator + name)?.Value.Trim() is { Length: > 0 } text ? text : null;
}
