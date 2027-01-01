// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.PeppolDirectory;
using Xena.Smp.Server.Security;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// The writes of service groups, service metadata, endpoints, custom properties and business cards (the write
/// methods of <c>SMPServerAPI</c>, <c>BDXR1ServerAPI</c>, <c>BDXR2ServerAPI</c>, <c>CustomPropertiesServerAPI</c> and
/// <c>BusinessCardServerAPI</c> of phoss-SMP). Every identifier is made by the configured identifier factory.
/// </summary>
public sealed class SmpServiceGroupApi(
    ServiceGroupManager serviceGroups,
    ServiceInformationManager serviceInformation,
    RedirectManager redirects,
    BusinessCardManager businessCards,
    AccessPointManager accessPoints,
    SmpPublicDataCache cache,
    SmpDirectoryClient directory,
    IOptions<SmpServerOptions> options)
{
    private readonly SmpServerOptions _options = options.Value;

    /// <summary>The time zone of dates and times without one.</summary>
    public SmpTimeZone TimeZone { get; } = options.Value.GetTimeZone();
    private readonly SmpIdentifierFactory _identifiers = SmpIdentifierFactory.Of(options.Value.GetIdentifierType());
    private readonly SmpRestType _restType = options.Value.GetRestType();

    /// <summary>The identifier factory of the configuration.</summary>
    public SmpIdentifierFactory Identifiers => _identifiers;

    /// <summary>Throws when the setting "writable REST API disabled" is on (HTTP 412, as phoss-SMP).</summary>
    public async Task CheckWritableAsync(string action, CancellationToken cancellationToken)
    {
        if ((await cache.GetSettingsAsync(cancellationToken)).RestWritableApiDisabled)
        {
            throw new SmpPreconditionFailedException($"The writable REST API is disabled. {action} will not be executed");
        }
    }

    /// <summary>Whether the integration of the Peppol Directory is enabled in the settings.</summary>
    public async Task<bool> IsDirectoryIntegrationEnabledAsync(CancellationToken cancellationToken)
        => (await cache.GetSettingsAsync(cancellationToken)).DirectoryIntegrationEnabled;

    // ---- identifiers and ownership

    /// <summary>The participant of a path segment.</summary>
    public ParticipantIdentifier ParseServiceGroupId(string serviceGroupId)
        => _identifiers.ParseParticipantIdentifier(serviceGroupId?.Trim())
            ?? throw new SmpBadRequestException($"Failed to parse Service Group ID '{serviceGroupId}'");

    /// <summary>The document type of a path segment.</summary>
    public DocumentTypeIdentifier ParseDocumentTypeId(string documentTypeId)
        => _identifiers.ParseDocumentTypeIdentifier(documentTypeId)
            ?? throw new SmpBadRequestException($"Failed to parse Document Type ID '{documentTypeId}'");

    /// <summary>The process of a path segment.</summary>
    public ProcessIdentifier ParseProcessId(string processId)
        => _identifiers.ParseProcessIdentifier(processId)
            ?? throw new SmpBadRequestException($"Failed to parse Process ID '{processId}'");

    /// <summary>
    /// The service group, when the user owns it (<c>SMPUserManagerPhoton.verifyOwnership</c>): 404 when it does not
    /// exist, 403 when another user owns it.
    /// </summary>
    public async Task<SmpServiceGroup> VerifyOwnershipAsync(ParticipantIdentifier participantId, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var serviceGroup = await serviceGroups.GetAsync(participantId, cancellationToken) ?? throw UnknownServiceGroup(participantId.UriEncoded);
        if (serviceGroup.OwnerId != user.Id)
        {
            throw new SmpUnauthorizedException($"User '{user.UserName}' does not own '{serviceGroup.Id}'");
        }

        return serviceGroup;
    }

    /// <summary>Why senders could not follow a redirect, or <c>null</c>.</summary>
    public static string? FindRedirectError(string href, string? certificate)
        => !SmpBulkChangeApi.IsValidUrl(href) ? $"an invalid target URL '{href}'"
            : !string.IsNullOrWhiteSpace(certificate) && SmpBulkChangeApi.GetCertificateError(certificate) is { } error ? "an invalid certificate: " + error
            : null;

    /// <summary>The error of an unknown service group.</summary>
    public static SmpNotFoundException UnknownServiceGroup(string serviceGroupId) => new($"Service Group '{serviceGroupId}' is not registered on this SMP");

    // ---- service group

    /// <summary>The service groups of the user (<c>GET /list/{user}</c>).</summary>
    public async Task<XDocument> GetServiceGroupReferenceListAsync(string pathUserName, SmpApiUser user, SmpPublicUrl url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(url);
        if (!string.Equals(user.UserName, pathUserName, StringComparison.OrdinalIgnoreCase))
        {
            throw new SmpUnauthorizedException($"URL user name '{pathUserName}' does not match the user name '{user.UserName}' derived from the credentials");
        }

        if (_restType == SmpRestType.Bdxr2)
        {
            throw new SmpBadRequestException("OASIS BDXR SMP 2 has no service group reference list");
        }

        var owned = await serviceGroups.GetAllOfOwnerAsync(user.Id, cancellationToken);
        return SmpXmlWriter.ServiceGroupReferenceList(_restType, owned.Select(sg => url.GetServiceGroupHref(sg.ParticipantId)));
    }

    /// <summary>All service group IDs (<c>GET /servicegroupids/all</c>).</summary>
    public async Task<XDocument> GetServiceGroupIdsAsync(CancellationToken cancellationToken)
    {
        var all = await serviceGroups.GetAllAsync(cancellationToken);
        return new XDocument(new XElement(
            "servicegroupids",
            new XAttribute("count", all.Count.ToString(CultureInfo.InvariantCulture)),
            all.Select(sg => new XElement("servicegroupid", sg.Id))));
    }

    /// <summary>Creates or changes a service group (<c>PUT /{sg}</c>).</summary>
    public async Task SaveServiceGroupAsync(string pathServiceGroupId, XDocument body, bool createInSml, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var payload = SmpXmlReader.ReadServiceGroup(_restType, body);
        var payloadId = Create(payload.ParticipantId, _identifiers.CreateParticipantIdentifier);
        if (payloadId != pathId)
        {
            throw new SmpBadRequestException(
                $"Service Group Inconsistency. The URL points to '{pathId.UriEncoded}' whereas the Service Group contains {(payloadId is null ? "<none>" : "'" + payloadId.UriEncoded + "'")}");
        }

        if (await serviceGroups.ContainsAsync(pathId, cancellationToken))
        {
            await VerifyOwnershipAsync(pathId, user, cancellationToken);
            using var ownerGuard = SmpOwnerGuard.Require(user.Id);

            // the custom properties are not part of the payload: they are kept
            await serviceGroups.UpdateAsync(pathId, user.Id, payload.Extension, null, true, cancellationToken);
        }
        else
        {
            await serviceGroups.CreateAsync(user.Id, pathId, payload.Extension, null, createInSml, cancellationToken);
        }
    }

    /// <summary>Deletes a service group with all its data (<c>DELETE /{sg}</c>).</summary>
    public async Task DeleteServiceGroupAsync(string pathServiceGroupId, bool deleteInSml, SmpApiUser user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        await serviceGroups.DeleteAsync(pathId, deleteInSml, cancellationToken);
    }

    // ---- service metadata

    /// <summary>Creates or replaces the service metadata of a document type (<c>PUT /{sg}/services/{dt}</c>).</summary>
    public async Task SaveServiceMetadataAsync(string pathServiceGroupId, string pathDocumentTypeId, XDocument body, SmpApiUser user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var pathDocumentTypeIdentifier = ParseDocumentTypeId(pathDocumentTypeId);
        var payload = SmpXmlReader.ReadServiceMetadata(_restType, body, TimeZone);

        // a redirect of Peppol and OASIS BDXR SMP 1 has no IDs, one of OASIS BDXR SMP 2 has
        if (payload.HasServiceInformation || payload.ParticipantId is not null || payload.DocumentTypeId is not null)
        {
            var payloadId = Create(payload.ParticipantId, _identifiers.CreateParticipantIdentifier);
            if (payloadId != pathId)
            {
                throw new SmpBadRequestException(
                    "Save Service Metadata was called with inconsistent values.\n"
                    + $"Service Information Participant ID: {(payloadId is null ? "<none>" : "'" + payloadId.UriEncoded + "'")}\n"
                    + $"URL parameter value: '{pathId.UriEncoded}'");
            }

            var payloadDocumentTypeId = Create(payload.DocumentTypeId, _identifiers.CreateDocumentTypeIdentifier);
            if (payloadDocumentTypeId != pathDocumentTypeIdentifier)
            {
                throw new SmpBadRequestException(
                    "Save Service Metadata was called with inconsistent values.\n"
                    + $"Service Information Document Type ID: {(payloadDocumentTypeId is null ? "<none>" : "'" + payloadDocumentTypeId.UriEncoded + "'")}\n"
                    + $"URL parameter value: '{pathDocumentTypeIdentifier.UriEncoded}'");
            }
        }

        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        if (payload.Redirect is { } redirect)
        {
            if (string.IsNullOrWhiteSpace(redirect.Href))
            {
                throw new SmpBadRequestException("Save Service Metadata was called with a Redirect without a target URL");
            }

            if (FindRedirectError(redirect.Href.Trim(), redirect.Certificate) is { } redirectError)
            {
                throw new SmpBadRequestException("Save Service Metadata was called with a Redirect with " + redirectError);
            }

            // a document type has either endpoints or a redirect: the one saved replaces the other in one transaction
            // (phoss-SMP keeps both and answers the redirect, so that new endpoints would never be published)
            await redirects.CreateOrUpdateAsync(
                new SmpRedirect(pathId, pathDocumentTypeIdentifier, redirect.Href.Trim(), redirect.CertificateUid, redirect.Certificate, redirect.Extension),
                replaceServiceInformation: true,
                cancellationToken);
            return;
        }

        if (!payload.HasServiceInformation)
        {
            throw new SmpBadRequestException("Save Service Metadata was called with neither a Redirect nor a ServiceInformation");
        }

        var processes = new List<SmpProcess>();
        foreach (var process in payload.Processes)
        {
            var processId = Create(process.ProcessId, _identifiers.CreateProcessIdentifier)
                ?? throw new SmpBadRequestException(
                    $"Save Service Metadata was called with ServiceInformation that contained an invalid process identifier with scheme '{process.ProcessId?.Scheme}' and value '{process.ProcessId?.Value}'");
            var endpoints = new List<SmpEndpoint>();
            foreach (var endpointPayload in process.Endpoints)
            {
                var endpoint = await CreateEndpointAsync(endpointPayload, cancellationToken);
                if (endpoints.Find(e => e.TransportProfile == endpoint.TransportProfile && Overlaps(e, endpoint)) is not null)
                {
                    throw new SmpBadRequestException(
                        $"Save Service Metadata was called with ServiceInformation for the provided service group, document type, process ('{processId.UriEncoded}') and transport profile ('{endpoint.TransportProfile}'): another Endpoint has a validity overlapping this Endpoints validity: {GetValidityText(endpoint)}.");
                }

                endpoints.Add(endpoint);
            }

            if (processes.Exists(p => p.ProcessId == processId))
            {
                throw new SmpBadRequestException($"Save Service Metadata was called with the process '{processId.UriEncoded}' more than once");
            }

            processes.Add(new SmpProcess(processId, endpoints, process.Extension));
        }

        await serviceInformation.MergeAsync(new SmpServiceInformation(pathId, pathDocumentTypeIdentifier, processes, payload.Extension), replaceRedirect: true, cancellationToken);
    }

    /// <summary>
    /// Adds one endpoint to a process, creating the service metadata and the process when they do not exist
    /// (<c>PUT /{sg}/services/{dt}/{process}</c>). The read and the save are one transaction, so concurrent PUTs lose
    /// nothing.
    /// </summary>
    public async Task SaveEndpointAsync(
        string pathServiceGroupId,
        string pathDocumentTypeId,
        string pathProcessId,
        XDocument body,
        SmpApiUser user,
        CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var documentTypeId = ParseDocumentTypeId(pathDocumentTypeId);
        var processId = ParseProcessId(pathProcessId);
        var payload = SmpXmlReader.ReadEndpoint(_restType, body, TimeZone);
        if (string.IsNullOrWhiteSpace(payload.TransportProfile))
        {
            throw new SmpBadRequestException("Save Endpoint was called without a Transport Profile");
        }

        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        var endpoint = await CreateEndpointAsync(payload, cancellationToken);
        await serviceInformation.UpdateAsync(
            pathId,
            documentTypeId,
            current =>
            {
                var info = current ?? new SmpServiceInformation(pathId, documentTypeId);
                var process = info.GetProcessOfId(processId);
                if (process is null)
                {
                    process = new SmpProcess(processId);
                    info.AddProcess(process);
                }

                if (process.GetAllEndpointsOfTransportProfile(endpoint.TransportProfile).Any(e => Overlaps(e, endpoint)))
                {
                    throw new SmpBadRequestException(
                        $"Save Endpoint was called for the provided service group, document type, process ('{processId.UriEncoded}') and transport profile ('{endpoint.TransportProfile}'): another Endpoint has a validity overlapping this Endpoints validity: {GetValidityText(endpoint)}.");
                }

                process.CreateOrUpdateEndpoint(endpoint);
                return info;
            },
            replaceRedirect: true,
            cancellationToken);
    }

    /// <summary>
    /// Deletes the service metadata of a document type: the service information, else the redirect
    /// (<c>DELETE /{sg}/services/{dt}</c>).
    /// </summary>
    public async Task DeleteServiceMetadataAsync(string pathServiceGroupId, string pathDocumentTypeId, SmpApiUser user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var documentTypeId = ParseDocumentTypeId(pathDocumentTypeId);
        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        // both, should older data hold both kinds
        var deletedServiceInformation = await serviceInformation.DeleteAsync(pathId, documentTypeId, cancellationToken);
        var deletedRedirect = await redirects.DeleteAsync(pathId, documentTypeId, cancellationToken);
        if (!deletedServiceInformation && !deletedRedirect)
        {
            throw new SmpNotFoundException($"Service Group '{pathServiceGroupId}' has no Document Type '{pathDocumentTypeId}'");
        }
    }

    /// <summary>Deletes all service metadata and redirects of a service group (<c>DELETE /{sg}/services</c>).</summary>
    public async Task DeleteAllServiceMetadataAsync(string pathServiceGroupId, SmpApiUser user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        await serviceInformation.DeleteAllOfServiceGroupAsync(pathId, cancellationToken);
        await redirects.DeleteAllOfServiceGroupAsync(pathId, cancellationToken);
    }

    /// <summary>Deletes one process of the service metadata (<c>DELETE /{sg}/services/{dt}/{process}</c>).</summary>
    public async Task DeleteProcessAsync(string pathServiceGroupId, string pathDocumentTypeId, string pathProcessId, SmpApiUser user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var documentTypeId = ParseDocumentTypeId(pathDocumentTypeId);
        var processId = ParseProcessId(pathProcessId);
        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        if (!await serviceInformation.DeleteProcessAsync(pathId, documentTypeId, processId, cancellationToken))
        {
            throw new SmpNotFoundException(
                $"Service Group '{pathServiceGroupId}' has no Process '{pathProcessId}' of Document Type '{pathDocumentTypeId}'");
        }
    }

    // ---- custom properties

    /// <summary>
    /// The custom properties: all for the owner, only the public ones for anyone else
    /// (<c>GET /{sg}/customproperties</c>).
    /// </summary>
    public async Task<SgCustomPropertyList> GetCustomPropertiesAsync(string pathServiceGroupId, SmpApiUser? user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var serviceGroup = await serviceGroups.GetAsync(pathId, cancellationToken) ?? throw UnknownServiceGroup(pathServiceGroupId);
        var properties = serviceGroup.CustomProperties ?? new SgCustomPropertyList();
        return user is not null && serviceGroup.OwnerId == user.Id ? properties : properties.Filter(p => !p.IsPrivate);
    }

    /// <summary>One custom property (<c>GET /{sg}/customproperties/{name}</c>).</summary>
    public async Task<SgCustomProperty> GetCustomPropertyAsync(string pathServiceGroupId, string name, SmpApiUser? user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var serviceGroup = await serviceGroups.GetAsync(pathId, cancellationToken) ?? throw UnknownServiceGroup(pathServiceGroupId);
        if (!SgCustomProperty.IsValidName(name))
        {
            throw new SmpBadRequestException($"Invalid custom property name '{name}'");
        }

        var owner = user is not null && serviceGroup.OwnerId == user.Id;
        return serviceGroup.CustomProperties?.FirstOrDefault(p => p.Name == name && (owner || !p.IsPrivate))
            ?? throw new SmpNotFoundException($"Custom property '{name}' not found in Service Group '{pathServiceGroupId}'");
    }

    /// <summary>Replaces all custom properties (<c>PUT /{sg}/customproperties</c>).</summary>
    public async Task SetCustomPropertiesAsync(string pathServiceGroupId, XDocument body, SmpApiUser user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var properties = ReadCustomProperties(body.Root!);
        foreach (var property in properties)
        {
            if (SgPredefinedCustomProperty.Of(property.Name) is { } predefined && !predefined.IsValueValid(property.Value))
            {
                throw new SmpBadRequestException($"Predefined custom property '{property.Name}' has an invalid value: {predefined.ValueRule}");
            }
        }

        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        await serviceGroups.UpdateCustomPropertiesAsync(pathId, _ => properties, cancellationToken);
    }

    /// <summary>Sets one custom property (<c>PUT /{sg}/customproperties/{type}/{name}</c>).</summary>
    public async Task SetCustomPropertyAsync(string pathServiceGroupId, string typeId, string name, string value, SmpApiUser user, CancellationToken cancellationToken)
    {
        var type = SgCustomPropertyTypes.FromId(typeId)
            ?? throw new SmpBadRequestException($"Invalid custom property type '{typeId}'. Must be one of 'public' or 'private'");
        if (!SgCustomProperty.IsValidName(name))
        {
            throw new SmpBadRequestException($"Invalid custom property name '{name}'");
        }

        if (!SgCustomProperty.IsValidValue(value))
        {
            throw new SmpBadRequestException($"Invalid custom property value (max {SgCustomProperty.ValueMaxLength} characters)");
        }

        if (SgPredefinedCustomProperty.Of(name) is { } predefined && !predefined.IsValueValid(value))
        {
            throw new SmpBadRequestException($"Invalid predefined custom property value ({predefined.ValueRule})");
        }

        var pathId = ParseServiceGroupId(pathServiceGroupId);
        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        await serviceGroups.UpdateCustomPropertiesAsync(
            pathId,
            current =>
            {
                current.Remove(name);
                current.Add(new SgCustomProperty(type, name, value));
                return current;
            },
            cancellationToken);
    }

    /// <summary>Deletes all custom properties; returns how many there were (<c>DELETE /{sg}/customproperties</c>).</summary>
    public async Task<int> DeleteCustomPropertiesAsync(string pathServiceGroupId, SmpApiUser user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        var deleted = 0;
        await serviceGroups.UpdateCustomPropertiesAsync(
            pathId,
            current =>
            {
                deleted = current.Count;
                return new SgCustomPropertyList();
            },
            cancellationToken);
        return deleted;
    }

    /// <summary>Deletes one custom property (<c>DELETE /{sg}/customproperties/{name}</c>).</summary>
    public async Task DeleteCustomPropertyAsync(string pathServiceGroupId, string name, SmpApiUser user, CancellationToken cancellationToken)
    {
        var pathId = ParseServiceGroupId(pathServiceGroupId);
        if (!SgCustomProperty.IsValidName(name))
        {
            throw new SmpBadRequestException($"Invalid custom property name '{name}'");
        }

        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        await serviceGroups.UpdateCustomPropertiesAsync(
            pathId,
            current => current.Remove(name) ? current : throw new SmpNotFoundException($"Custom property '{name}' not found in Service Group '{pathServiceGroupId}'"),
            cancellationToken);
    }

    /// <summary>The XML of custom properties: <c>&lt;customproperties&gt;&lt;customproperty type name value/&gt;…</c>.</summary>
    public static XElement WriteCustomProperties(IEnumerable<SgCustomProperty> properties, string elementName = "customproperties")
        => new(elementName, properties.Select(WriteCustomProperty));

    /// <summary>The XML of one custom property.</summary>
    public static XElement WriteCustomProperty(SgCustomProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return new("customproperty", new XAttribute("type", property.Type.GetId()), new XAttribute("name", property.Name), new XAttribute("value", property.Value));
    }

    /// <summary>Reads the XML of custom properties.</summary>
    /// <exception cref="SmpBadRequestException">A property is invalid or a name is there twice.</exception>
    public static SgCustomPropertyList ReadCustomProperties(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Name != "customproperties")
        {
            throw new SmpBadRequestException($"Failed to parse custom properties from XML: the root element must be 'customproperties' but is '{element.Name}'");
        }

        var list = new SgCustomPropertyList();
        foreach (var e in element.Elements("customproperty"))
        {
            var typeId = e.Attribute("type")?.Value;
            var type = SgCustomPropertyTypes.FromId(typeId) ?? throw new SmpBadRequestException($"Failed to resolve SG custom property type '{typeId}'");
            var name = e.Attribute("name")?.Value ?? string.Empty;
            var value = e.Attribute("value")?.Value ?? string.Empty;
            if (!SgCustomProperty.IsValidName(name) || !SgCustomProperty.IsValidValue(value))
            {
                throw new SmpBadRequestException($"Failed to parse custom properties from XML: the property '{name}' is invalid");
            }

            if (!list.Add(new SgCustomProperty(type, name, value)))
            {
                throw new SmpBadRequestException($"Another Custom Property with the name '{name}' is already contained in the list.");
            }
        }

        return list;
    }

    // ---- business card

    /// <summary>Creates or replaces the business card (<c>PUT /businesscard/{sg}</c>).</summary>
    public async Task SaveBusinessCardAsync(string pathServiceGroupId, XDocument body, SmpApiUser user, CancellationToken cancellationToken)
    {
        if (!await IsDirectoryIntegrationEnabledAsync(cancellationToken))
        {
            throw new SmpPreconditionFailedException("The Peppol Directory integration is disabled. createBusinessCard will not be executed");
        }

        var pathId = ParseServiceGroupId(pathServiceGroupId);
        var payload = SmpXmlReader.ReadBusinessCard(body);
        var payloadId = Create(payload.ParticipantId, _identifiers.CreateParticipantIdentifier);
        if (payloadId != pathId)
        {
            throw new SmpBadRequestException(
                $"Participant Inconsistency. The URL points to '{pathId.UriEncoded}' whereas the BusinessCard contains {(payloadId is null ? "<none>" : "'" + payloadId.UriEncoded + "'")}");
        }

        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        await businessCards.CreateOrUpdateAsync(new SmpBusinessCard(pathId, payload.Entities), true, cancellationToken);
    }

    /// <summary>Deletes the business card (<c>DELETE /businesscard/{sg}</c>).</summary>
    public async Task DeleteBusinessCardAsync(string pathServiceGroupId, SmpApiUser user, CancellationToken cancellationToken)
    {
        if (!await IsDirectoryIntegrationEnabledAsync(cancellationToken))
        {
            throw new SmpPreconditionFailedException("The Peppol Directory integration is disabled. deleteBusinessCard will not be executed");
        }

        var pathId = ParseServiceGroupId(pathServiceGroupId);
        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        using var ownerGuard = SmpOwnerGuard.Require(user.Id);
        if (!await businessCards.DeleteAsync(pathId, true, cancellationToken))
        {
            throw new SmpNotFoundException($"No Business Card assigned to Service Group '{pathServiceGroupId}'");
        }
    }

    /// <summary>Asks the Peppol Directory to read the business card again (<c>POST /businesscard/{sg}/push</c>) and waits for its answer.</summary>
    public async Task PushBusinessCardAsync(string pathServiceGroupId, SmpApiUser user, CancellationToken cancellationToken)
    {
        var settings = await cache.GetSettingsAsync(cancellationToken);
        if (!settings.DirectoryIntegrationEnabled)
        {
            throw new SmpPreconditionFailedException("The Peppol Directory integration is disabled. pushBusinessCard will not be executed");
        }

        if (!SmpDirectoryClient.IsConfigured(settings))
        {
            throw new SmpPreconditionFailedException("The URL of the Peppol Directory in the settings is invalid. pushBusinessCard will not be executed");
        }

        var pathId = ParseServiceGroupId(pathServiceGroupId);
        await VerifyOwnershipAsync(pathId, user, cancellationToken);
        if (!await businessCards.ContainsAsync(pathId, cancellationToken))
        {
            throw new SmpBadRequestException($"The provided Service Group ID '{pathServiceGroupId}' has no BusinessCard on this SMP");
        }

        try
        {
            await directory.AddAsync(settings, pathId, cancellationToken);
        }
        catch (SmpDirectoryException ex)
        {
            throw new SmpInternalErrorException($"Failed to inform the Directory to index '{pathId.UriEncoded}' - {ex.Message}", ex);
        }
    }

    // ---- helpers

    /// <summary>
    /// Makes an endpoint of a payload: a new ID, and for an endpoint reference <c>accesspoint:name</c> (without a
    /// certificate) the Access Point of that name, as the fork of phoss-SMP.
    /// </summary>
    public async Task<SmpEndpoint> CreateEndpointAsync(SmpEndpointPayload payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (string.IsNullOrWhiteSpace(payload.TransportProfile))
        {
            throw new SmpBadRequestException("An Endpoint has no Transport Profile");
        }

        var transportProfile = payload.TransportProfile.Trim();
        SmpEndpoint endpoint;
        if (SmpAccessPointHelper.GetAccessPointNameFromRestReference(payload.EndpointReference) is { } accessPointName)
        {
            if (!string.IsNullOrWhiteSpace(payload.Certificate))
            {
                throw new SmpBadRequestException($"The Endpoint references the Access Point '{accessPointName}' and must therefore not contain a certificate");
            }

            var accessPoint = await accessPoints.GetByNameAsync(accessPointName, cancellationToken)
                ?? throw new SmpBadRequestException($"The Endpoint references the Access Point '{accessPointName}' but no such Access Point exists");
            endpoint = new SmpEndpoint(SmpEndpoint.CreateUniqueId(), transportProfile, accessPoint);
        }
        else
        {
            // the schemas let them be missing, empty or anything else; senders could not deliver
            if (!SmpBulkChangeApi.IsValidUrl(payload.EndpointReference?.Trim()))
            {
                throw new SmpBadRequestException($"The endpoint reference URL '{payload.EndpointReference}' is missing or invalid");
            }

            if (string.IsNullOrWhiteSpace(payload.Certificate))
            {
                throw new SmpBadRequestException("An Endpoint has no certificate");
            }

            if (SmpBulkChangeApi.GetCertificateError(payload.Certificate) is { } certificateError)
            {
                throw new SmpBadRequestException("The certificate of an Endpoint is invalid: " + certificateError);
            }

            endpoint = new SmpEndpoint(SmpEndpoint.CreateUniqueId(), transportProfile, payload.EndpointReference?.Trim(), payload.Certificate);
        }

        endpoint.RequireBusinessLevelSignature = payload.RequireBusinessLevelSignature;
        endpoint.MinimumAuthenticationLevel = payload.MinimumAuthenticationLevel;
        endpoint.ServiceActivation = payload.ServiceActivation;
        endpoint.ServiceExpiration = payload.ServiceExpiration;
        endpoint.ServiceDescription = payload.ServiceDescription;
        endpoint.TechnicalContactUrl = payload.TechnicalContactUrl;
        endpoint.TechnicalInformationUrl = payload.TechnicalInformationUrl;
        endpoint.Extensions.SetExtensionAsString(payload.Extension);
        return endpoint;
    }

    /// <summary>
    /// Whether the validity of two endpoints overlaps (<c>SMPEndpointHelper.createSafePeriod</c> and
    /// <c>isOverlappingWithIncl</c> of phoss-SMP): by days of the time zone of the SMP, both ends included, a missing end is open.
    /// </summary>
    public static bool Overlaps(SmpEndpoint a, SmpEndpoint b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var (aStart, aEnd) = Period(a);
        var (bStart, bEnd) = Period(b);
        return aStart <= bEnd && bStart <= aEnd;
    }

    private static (DateOnly Start, DateOnly End) Period(SmpEndpoint endpoint)
        => (endpoint.ServiceActivation is { } start ? DateOnly.FromDateTime(start.DateTime) : DateOnly.MinValue,
            endpoint.ServiceExpiration is { } end ? DateOnly.FromDateTime(end.DateTime) : DateOnly.MaxValue);

    private static string GetValidityText(SmpEndpoint endpoint)
    {
        var start = endpoint.ServiceActivation?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var end = endpoint.ServiceExpiration?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return (start, end) switch
        {
            (null, null) => "always valid",
            (not null, null) => "valid from " + start,
            (null, not null) => "valid until " + end,
            _ => $"valid from {start} until {end}",
        };
    }

    private static T? Create<T>(SmpXmlIdentifier? id, Func<string?, string?, T?> create)
        where T : class
        => id is null ? null : create(id.Scheme, id.Value);
}
