// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Publishing;

/// <summary>
/// Everything the public REST API publishes about one participant, as one value: its service group, all service
/// information with the URL and certificate of referenced Access Points already resolved, its redirects and its business
/// card. This is the value the cache holds and shares between nodes: plain data that serializes to JSON, no secrets.
/// </summary>
/// <param name="ParticipantScheme">The scheme of the participant identifier.</param>
/// <param name="ParticipantValue">The value of the participant identifier.</param>
/// <param name="Extension">The extensions of the service group as stored (JSON or XML), or <c>null</c>.</param>
/// <param name="LastModified">The last change of the metadata (service group, service information, redirects), or <c>null</c>.</param>
/// <param name="ServiceInformation">The service information, by document type.</param>
/// <param name="Redirects">The redirects, by document type.</param>
/// <param name="BusinessCard">The business card, or <c>null</c>.</param>
/// <param name="HrOib">The Croatian OIB number of the custom property <c>hr.oib</c>, or <c>null</c>.</param>
public sealed record SmpPublicParticipant(
    string ParticipantScheme,
    string ParticipantValue,
    string? Extension,
    DateTimeOffset? LastModified,
    IReadOnlyList<SmpPublicServiceInformation> ServiceInformation,
    IReadOnlyList<SmpPublicRedirect> Redirects,
    SmpPublicBusinessCard? BusinessCard,
    string? HrOib = null)
{
    /// <summary>The participant identifier.</summary>
    [JsonIgnore]
    public ParticipantIdentifier ParticipantId => new(ParticipantScheme, ParticipantValue);

    /// <summary>The service information of the document type, or <c>null</c>.</summary>
    public SmpPublicServiceInformation? GetServiceInformation(DocumentTypeIdentifier documentTypeId)
        => ServiceInformation.FirstOrDefault(x => x.DocumentTypeScheme == documentTypeId.Scheme && x.DocumentTypeValue == documentTypeId.Value);

    /// <summary>The redirect of the document type, or <c>null</c>.</summary>
    public SmpPublicRedirect? GetRedirect(DocumentTypeIdentifier documentTypeId)
        => Redirects.FirstOrDefault(x => x.DocumentTypeScheme == documentTypeId.Scheme && x.DocumentTypeValue == documentTypeId.Value);

    /// <summary>The public data of the domain objects.</summary>
    public static SmpPublicParticipant Of(
        SmpServiceGroup serviceGroup,
        IEnumerable<SmpServiceInformation> serviceInformation,
        IEnumerable<SmpRedirect> redirects,
        SmpBusinessCard? businessCard)
    {
        ArgumentNullException.ThrowIfNull(serviceGroup);
        return new SmpPublicParticipant(
            serviceGroup.ParticipantId.Scheme,
            serviceGroup.ParticipantId.Value,
            serviceGroup.Extensions.ToJsonString(),
            serviceGroup.LastModified,
            [.. serviceInformation.Select(SmpPublicServiceInformation.Of)],
            [.. redirects.Select(SmpPublicRedirect.Of)],
            businessCard is null ? null : SmpPublicBusinessCard.Of(businessCard),
            serviceGroup.CustomProperties?.FirstOrDefault(p => p.Name == SgPredefinedCustomProperty.HrOib.Name)?.Value);
    }
}

/// <summary>The service information of one document type.</summary>
public sealed record SmpPublicServiceInformation(string DocumentTypeScheme, string DocumentTypeValue, string? Extension, IReadOnlyList<SmpPublicProcess> Processes)
{
    /// <summary>The document type identifier.</summary>
    [JsonIgnore]
    public DocumentTypeIdentifier DocumentTypeId => new(DocumentTypeScheme, DocumentTypeValue);

    /// <summary>The number of endpoints of all processes.</summary>
    [JsonIgnore]
    public int TotalEndpointCount => Processes.Sum(p => p.Endpoints.Count);

    /// <summary>The public data of the domain object.</summary>
    public static SmpPublicServiceInformation Of(SmpServiceInformation info)
        => new(info.DocumentTypeId.Scheme, info.DocumentTypeId.Value, info.Extensions.ToJsonString(), [.. info.Processes.Select(SmpPublicProcess.Of)]);
}

/// <summary>A process with its endpoints.</summary>
public sealed record SmpPublicProcess(string ProcessScheme, string ProcessValue, string? Extension, IReadOnlyList<SmpPublicEndpoint> Endpoints)
{
    /// <summary>The process identifier.</summary>
    [JsonIgnore]
    public ProcessIdentifier ProcessId => new(ProcessScheme, ProcessValue);

    /// <summary>The public data of the domain object.</summary>
    public static SmpPublicProcess Of(SmpProcess process)
        => new(process.ProcessId.Scheme, process.ProcessId.Value, process.Extensions.ToJsonString(), [.. process.Endpoints.Select(SmpPublicEndpoint.Of)]);
}

/// <summary>An endpoint; URL and certificate are those of its Access Point when it references one.</summary>
public sealed record SmpPublicEndpoint(
    string TransportProfile,
    string? EndpointReference,
    bool RequireBusinessLevelSignature,
    string? MinimumAuthenticationLevel,
    DateTimeOffset? ServiceActivation,
    DateTimeOffset? ServiceExpiration,
    string? Certificate,
    string? ServiceDescription,
    string? TechnicalContactUrl,
    string? TechnicalInformationUrl,
    string? Extension)
{
    /// <summary>The public data of the domain object.</summary>
    public static SmpPublicEndpoint Of(SmpEndpoint endpoint) => new(
        endpoint.TransportProfile,
        endpoint.EndpointReference,
        endpoint.RequireBusinessLevelSignature,
        endpoint.MinimumAuthenticationLevel,
        endpoint.ServiceActivation,
        endpoint.ServiceExpiration,
        endpoint.Certificate,
        endpoint.ServiceDescription,
        endpoint.TechnicalContactUrl,
        endpoint.TechnicalInformationUrl,
        endpoint.Extensions.ToJsonString());
}

/// <summary>A redirect of a document type to another SMP.</summary>
public sealed record SmpPublicRedirect(
    string DocumentTypeScheme,
    string DocumentTypeValue,
    string TargetHref,
    string? SubjectUniqueIdentifier,
    string? Certificate,
    string? Extension)
{
    /// <summary>The document type identifier.</summary>
    [JsonIgnore]
    public DocumentTypeIdentifier DocumentTypeId => new(DocumentTypeScheme, DocumentTypeValue);

    /// <summary>The public data of the domain object.</summary>
    public static SmpPublicRedirect Of(SmpRedirect redirect) => new(
        redirect.DocumentTypeId.Scheme,
        redirect.DocumentTypeId.Value,
        redirect.TargetHref,
        redirect.SubjectUniqueIdentifier,
        redirect.Certificate,
        redirect.Extensions.ToJsonString());
}

/// <summary>A business card.</summary>
public sealed record SmpPublicBusinessCard(IReadOnlyList<SmpPublicBusinessEntity> Entities)
{
    /// <summary>The public data of the domain object.</summary>
    public static SmpPublicBusinessCard Of(SmpBusinessCard card) => new([.. card.Entities.Select(SmpPublicBusinessEntity.Of)]);
}

/// <summary>An entity of a business card.</summary>
public sealed record SmpPublicBusinessEntity(
    IReadOnlyList<SmpPublicBusinessName> Names,
    string CountryCode,
    string? GeographicalInformation,
    IReadOnlyList<SmpPublicBusinessIdentifier> Identifiers,
    IReadOnlyList<string> WebsiteUris,
    IReadOnlyList<SmpPublicBusinessContact> Contacts,
    string? AdditionalInformation,
    DateOnly? RegistrationDate)
{
    /// <summary>The public data of the domain object.</summary>
    public static SmpPublicBusinessEntity Of(SmpBusinessCardEntity entity) => new(
        [.. entity.Names.Select(n => new SmpPublicBusinessName(n.Name, n.LanguageCode))],
        entity.CountryCode,
        entity.GeographicalInformation,
        [.. entity.Identifiers.Select(i => new SmpPublicBusinessIdentifier(i.Scheme, i.Value))],
        [.. entity.WebsiteUris],
        [.. entity.Contacts.Select(c => new SmpPublicBusinessContact(c.Type, c.Name, c.PhoneNumber, c.Email))],
        entity.AdditionalInformation,
        entity.RegistrationDate);
}

/// <summary>A name of a business entity, with its language or none.</summary>
public sealed record SmpPublicBusinessName(string Name, string? LanguageCode);

/// <summary>An identifier of a business entity.</summary>
public sealed record SmpPublicBusinessIdentifier(string Scheme, string Value);

/// <summary>A contact of a business entity.</summary>
public sealed record SmpPublicBusinessContact(string? Type, string? Name, string? PhoneNumber, string? Email);
