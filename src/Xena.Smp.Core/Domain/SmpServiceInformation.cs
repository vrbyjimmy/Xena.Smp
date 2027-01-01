// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Domain;

/// <summary>
/// An endpoint of a process. Its URL and certificate are either kept directly or taken from a referenced
/// <see cref="SmpAccessPoint"/>.
/// </summary>
public sealed class SmpEndpoint
{
    private SmpAccessPoint? _accessPoint;
    private string? _endpointReference;
    private string? _certificate;

    /// <summary>Creates an endpoint keeping its URL and certificate directly.</summary>
    public SmpEndpoint(string id, string transportProfile, string? endpointReference, string? certificate)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(transportProfile);
        Id = id;
        TransportProfile = transportProfile;
        SetDirectData(endpointReference, certificate);
    }

    /// <summary>Creates an endpoint taking URL and certificate from an Access Point.</summary>
    public SmpEndpoint(string id, string transportProfile, SmpAccessPoint accessPoint)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(transportProfile);
        Id = id;
        TransportProfile = transportProfile;
        SetAccessPoint(accessPoint);
    }

    /// <summary>The unique ID.</summary>
    public string Id { get; }

    /// <summary>The transport profile ID, e.g. <c>peppol-transport-as4-v2_0</c>.</summary>
    public string TransportProfile { get; set; }

    /// <summary>The referenced Access Point, or <c>null</c> when URL and certificate are kept directly.</summary>
    public SmpAccessPoint? AccessPoint => _accessPoint;

    /// <summary>The ID of the referenced Access Point, or <c>null</c>.</summary>
    public string? AccessPointId => _accessPoint?.Id;

    /// <summary>
    /// The endpoint URL: of the Access Point when one is referenced. Setting it on an endpoint with an Access Point keeps
    /// the certificate of the Access Point and drops the reference, so that only the URL changes.
    /// </summary>
    public string? EndpointReference
    {
        get => _accessPoint is not null ? _accessPoint.EndpointReference : _endpointReference;
        set
        {
            if (_accessPoint is not null)
            {
                _certificate = _accessPoint.Certificate;
                _accessPoint = null;
            }

            _endpointReference = value;
        }
    }

    /// <summary>
    /// The certificate: of the Access Point when one is referenced. Setting it on an endpoint with an Access Point keeps
    /// the URL of the Access Point and drops the reference, so that only the certificate changes.
    /// </summary>
    public string? Certificate
    {
        get => _accessPoint is not null ? _accessPoint.Certificate : _certificate;
        set
        {
            if (_accessPoint is not null)
            {
                _endpointReference = _accessPoint.EndpointReference;
                _accessPoint = null;
            }

            _certificate = value;
        }
    }

    /// <summary>The URL kept directly in the endpoint (<c>null</c> when an Access Point is referenced).</summary>
    public string? DirectEndpointReference => _accessPoint is null ? _endpointReference : null;

    /// <summary>The certificate kept directly in the endpoint (<c>null</c> when an Access Point is referenced).</summary>
    public string? DirectCertificate => _accessPoint is null ? _certificate : null;

    /// <summary>Whether a business level signature is required.</summary>
    public bool RequireBusinessLevelSignature { get; set; }

    /// <summary>The minimum authentication level.</summary>
    public string? MinimumAuthenticationLevel { get; set; }

    /// <summary>Start of the validity (UTC), if any.</summary>
    public DateTimeOffset? ServiceActivation { get; set; }

    /// <summary>End of the validity (UTC), if any.</summary>
    public DateTimeOffset? ServiceExpiration { get; set; }

    /// <summary>The service description.</summary>
    public string? ServiceDescription { get; set; }

    /// <summary>The technical contact URL.</summary>
    public string? TechnicalContactUrl { get; set; }

    /// <summary>The technical information URL.</summary>
    public string? TechnicalInformationUrl { get; set; }

    /// <summary>The extensions.</summary>
    public SmpExtensionList Extensions { get; } = new();

    /// <summary>References an Access Point; the direct URL and certificate are dropped.</summary>
    public void SetAccessPoint(SmpAccessPoint accessPoint)
    {
        ArgumentNullException.ThrowIfNull(accessPoint);
        _accessPoint = accessPoint;
        _endpointReference = null;
        _certificate = null;
    }

    /// <summary>Keeps URL and certificate directly; a reference to an Access Point is dropped.</summary>
    public void SetDirectData(string? endpointReference, string? certificate)
    {
        _accessPoint = null;
        _endpointReference = endpointReference;
        _certificate = certificate;
    }

    /// <summary>A new unique endpoint ID.</summary>
    public static string CreateUniqueId() => Guid.NewGuid().ToString();
}

/// <summary>A process of a service information, with its endpoints.</summary>
public sealed class SmpProcess
{
    private readonly List<SmpEndpoint> _endpoints = [];

    /// <summary>Creates a process.</summary>
    public SmpProcess(ProcessIdentifier processId, IEnumerable<SmpEndpoint>? endpoints = null, string? extension = null)
    {
        ProcessId = processId ?? throw new ArgumentNullException(nameof(processId));
        if (endpoints is not null)
        {
            _endpoints.AddRange(endpoints);
        }

        Extensions = SmpExtensionList.Of(extension);
    }

    /// <summary>The process identifier.</summary>
    public ProcessIdentifier ProcessId { get; set; }

    /// <summary>The extensions.</summary>
    public SmpExtensionList Extensions { get; }

    /// <summary>All endpoints.</summary>
    public IReadOnlyList<SmpEndpoint> Endpoints => _endpoints;

    /// <summary>The first endpoint of the transport profile, or <c>null</c>.</summary>
    public SmpEndpoint? GetEndpointOfTransportProfile(string? transportProfile)
        => string.IsNullOrEmpty(transportProfile) ? null : _endpoints.Find(e => e.TransportProfile == transportProfile);

    /// <summary>All endpoints of the transport profile.</summary>
    public IReadOnlyList<SmpEndpoint> GetAllEndpointsOfTransportProfile(string? transportProfile)
        => string.IsNullOrEmpty(transportProfile) ? [] : _endpoints.FindAll(e => e.TransportProfile == transportProfile);

    /// <summary>The endpoint of the ID, or <c>null</c>.</summary>
    public SmpEndpoint? GetEndpointOfId(string? id) => id is null ? null : _endpoints.Find(e => e.Id == id);

    /// <summary>Whether any endpoint has the transport profile.</summary>
    public bool ContainsAnyEndpointWithTransportProfile(string? transportProfile)
        => !string.IsNullOrEmpty(transportProfile) && _endpoints.Exists(e => e.TransportProfile == transportProfile);

    /// <summary>Adds an endpoint.</summary>
    public void AddEndpoint(SmpEndpoint endpoint) => _endpoints.Add(endpoint ?? throw new ArgumentNullException(nameof(endpoint)));

    /// <summary>Replaces the endpoint of the same ID, or adds it.</summary>
    public void CreateOrUpdateEndpoint(SmpEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var index = _endpoints.FindIndex(e => e.Id == endpoint.Id);
        if (index >= 0)
        {
            _endpoints[index] = endpoint;
        }
        else
        {
            _endpoints.Add(endpoint);
        }
    }

    /// <summary>Deletes the endpoint of the ID. Returns whether it was there.</summary>
    public bool DeleteEndpoint(string? id) => _endpoints.RemoveAll(e => e.Id == id) > 0;
}

/// <summary>The service information of one document type of a service group: its processes and endpoints.</summary>
public sealed class SmpServiceInformation
{
    private readonly List<SmpProcess> _processes = [];

    /// <summary>Creates a service information.</summary>
    public SmpServiceInformation(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId, IEnumerable<SmpProcess>? processes = null, string? extension = null)
    {
        ParticipantId = participantId ?? throw new ArgumentNullException(nameof(participantId));
        DocumentTypeId = documentTypeId ?? throw new ArgumentNullException(nameof(documentTypeId));
        if (processes is not null)
        {
            foreach (var process in processes)
            {
                AddProcess(process);
            }
        }

        Extensions = SmpExtensionList.Of(extension);
    }

    /// <summary>The ID: <c>service-group-ID-document-type-ID</c>.</summary>
    public string Id => ServiceGroupId + "-" + DocumentTypeId.UriEncoded;

    /// <summary>The participant identifier of the service group.</summary>
    public ParticipantIdentifier ParticipantId { get; }

    /// <summary>The ID of the service group.</summary>
    public string ServiceGroupId => ParticipantId.UriEncoded;

    /// <summary>The document type identifier.</summary>
    public DocumentTypeIdentifier DocumentTypeId { get; set; }

    /// <summary>The extensions.</summary>
    public SmpExtensionList Extensions { get; }

    /// <summary>All processes.</summary>
    public IReadOnlyList<SmpProcess> Processes => _processes;

    /// <summary>The number of endpoints of all processes.</summary>
    public int TotalEndpointCount => _processes.Sum(p => p.Endpoints.Count);

    /// <summary>The process of the ID, or <c>null</c>.</summary>
    public SmpProcess? GetProcessOfId(ProcessIdentifier? processId) => processId is null ? null : _processes.Find(p => p.ProcessId == processId);

    /// <summary>Adds a process; throws if one of the same ID is there.</summary>
    public void AddProcess(SmpProcess process)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (GetProcessOfId(process.ProcessId) is not null)
        {
            throw new InvalidOperationException($"A process with ID '{process.ProcessId.UriEncoded}' is already contained!");
        }

        _processes.Add(process);
    }

    /// <summary>Deletes the process of the ID. Returns whether it was there.</summary>
    public bool DeleteProcess(ProcessIdentifier? processId) => _processes.RemoveAll(p => p.ProcessId == processId) > 0;

    /// <summary>All endpoints of all processes.</summary>
    public IEnumerable<SmpEndpoint> AllEndpoints => _processes.SelectMany(p => p.Endpoints);
}
