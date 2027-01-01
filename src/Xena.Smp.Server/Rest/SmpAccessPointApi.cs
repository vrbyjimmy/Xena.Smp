// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Xml.Linq;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Server.Security;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// The Access Point REST API of the fork of phoss-SMP (<c>AccessPointServerAPI</c>): list, read, create or change,
/// delete, and let matching endpoints use an Access Point. Only administrators may use it. Access Points are named
/// by their name; their internal ID is never shown.
/// </summary>
public sealed class SmpAccessPointApi(AccessPointManager accessPoints, ServiceInformationManager serviceInformation)
{
    /// <summary>The element of one Access Point.</summary>
    public const string ElementAccessPoint = "accesspoint";

    /// <summary>The element of the list.</summary>
    public const string ElementAccessPointList = "accesspoints";

    /// <summary>The query parameter of <see cref="UseForMatchingEndpointsAsync"/>.</summary>
    public const string ParamRequireSameUrl = "require-same-url";

    /// <summary>All Access Points, sorted by name (<c>GET /accesspoint/list</c>).</summary>
    public async Task<XDocument> GetAllAsync(SmpApiUser user, CancellationToken cancellationToken)
    {
        ValidateAdministrator(user);
        var all = (await accessPoints.GetAllAsync(cancellationToken)).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Name, StringComparer.Ordinal).ToList();
        return new XDocument(new XElement(
            ElementAccessPointList,
            new XAttribute("count", all.Count.ToString(CultureInfo.InvariantCulture)),
            all.Select(ToXml)));
    }

    /// <summary>One Access Point (<c>GET /accesspoint/name/{name}</c>).</summary>
    public async Task<XDocument> GetAsync(string name, SmpApiUser user, CancellationToken cancellationToken)
    {
        ValidateAdministrator(user);
        return new XDocument(ToXml(await GetExistingAsync(name, cancellationToken)));
    }

    /// <summary>
    /// Creates or changes an Access Point (<c>PUT /accesspoint/name/{name}</c>); the body is
    /// <c>&lt;accesspoint&gt;&lt;endpointreference/&gt;&lt;certificate/&gt;&lt;/accesspoint&gt;</c>. Both are required.
    /// </summary>
    public async Task<XDocument> CreateOrUpdateAsync(string name, XDocument body, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ValidateAdministrator(user);
        var realName = name?.Trim() ?? string.Empty;
        if (!SmpAccessPointHelper.IsValidName(realName))
        {
            throw new SmpBadRequestException($"The Access Point name '{name}' is invalid");
        }

        var root = body.Root ?? throw new SmpBadRequestException("Failed to parse the request body as XML");
        var endpointReference = ChildText(root, "endpointreference");
        if (string.IsNullOrEmpty(endpointReference))
        {
            throw new SmpBadRequestException("The Access Point endpoint reference URL may not be empty");
        }

        if (endpointReference.Length > ServiceInformationManager.EndpointReferenceMaxLength)
        {
            throw new SmpBadRequestException(
                $"The Access Point endpoint reference URL is too long. The maximum length is {ServiceInformationManager.EndpointReferenceMaxLength} characters");
        }

        if (!SmpBulkChangeApi.IsValidUrl(endpointReference))
        {
            throw new SmpBadRequestException("The Access Point endpoint reference URL is invalid");
        }

        var certificate = ChildText(root, "certificate");
        if (string.IsNullOrEmpty(certificate))
        {
            throw new SmpBadRequestException("The Access Point certificate may not be empty");
        }

        if (SmpBulkChangeApi.GetCertificateError(certificate) is { } certificateError)
        {
            throw new SmpBadRequestException("The Access Point certificate is invalid: " + certificateError);
        }

        var existing = await accessPoints.GetByNameAsync(realName, cancellationToken);
        if (existing is null)
        {
            return new XDocument(ToXml(await accessPoints.CreateAsync(realName, endpointReference, certificate, cancellationToken)));
        }

        await accessPoints.UpdateAsync(existing.Id, realName, endpointReference, certificate, cancellationToken);
        var updated = await accessPoints.GetAsync(existing.Id, cancellationToken)
            ?? throw new SmpNotFoundException($"The Access Point with name '{realName}' does not exist");
        return new XDocument(ToXml(updated));
    }

    /// <summary>Deletes an Access Point no endpoint uses (<c>DELETE /accesspoint/name/{name}</c>).</summary>
    public async Task DeleteAsync(string name, SmpApiUser user, CancellationToken cancellationToken)
    {
        ValidateAdministrator(user);
        var accessPoint = await GetExistingAsync(name, cancellationToken);
        var using_ = await serviceInformation.GetEndpointCountUsingAccessPointAsync(accessPoint.Id, cancellationToken);
        if (using_ > 0)
        {
            throw UsedByEndpoints(accessPoint.Name, using_);
        }

        bool deleted;
        try
        {
            deleted = await accessPoints.DeleteAsync(accessPoint.Id, cancellationToken);
        }
        catch (SmpConflictException)
        {
            // an endpoint started to use it meanwhile
            throw UsedByEndpoints(accessPoint.Name, await serviceInformation.GetEndpointCountUsingAccessPointAsync(accessPoint.Id, cancellationToken));
        }

        if (!deleted)
        {
            throw new SmpNotFoundException($"The Access Point with name '{accessPoint.Name}' does not exist");
        }
    }

    /// <summary>
    /// Lets the endpoints with the certificate (and, by default, the URL) of the Access Point use it
    /// (<c>POST /accesspoint/name/{name}/use-for-matching-endpoints</c>). Returns
    /// <c>&lt;accesspointadoption changedendpoints="n"/&gt;</c>.
    /// </summary>
    public async Task<XDocument> UseForMatchingEndpointsAsync(string name, bool requireSameUrl, SmpApiUser user, CancellationToken cancellationToken)
    {
        ValidateAdministrator(user);
        var accessPoint = await GetExistingAsync(name, cancellationToken);
        if (string.IsNullOrEmpty(accessPoint.Certificate))
        {
            throw new SmpPreconditionFailedException(
                $"The Access Point with name '{accessPoint.Name}' contains no certificate and can therefore not be matched against existing endpoints");
        }

        var changed = await serviceInformation.UseAccessPointForMatchingEndpointsAsync(accessPoint.Id, requireSameUrl, cancellationToken);
        return new XDocument(new XElement("accesspointadoption", new XAttribute("changedendpoints", changed.ToString(CultureInfo.InvariantCulture))));
    }

    /// <summary>The XML of an Access Point (without its ID).</summary>
    public static XElement ToXml(SmpAccessPoint accessPoint)
    {
        ArgumentNullException.ThrowIfNull(accessPoint);
        var element = new XElement(ElementAccessPoint, new XElement("name", accessPoint.Name));
        if (!string.IsNullOrEmpty(accessPoint.EndpointReference))
        {
            element.Add(new XElement("endpointreference", accessPoint.EndpointReference));
        }

        if (!string.IsNullOrEmpty(accessPoint.Certificate))
        {
            element.Add(new XElement("certificate", accessPoint.Certificate));
        }

        return element;
    }

    private static void ValidateAdministrator(SmpApiUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.IsAdministrator)
        {
            throw new SmpUnauthorizedException($"User '{user.UserName}' is not an administrator and therefore not allowed to manage Access Points");
        }
    }

    private static SmpPreconditionFailedException UsedByEndpoints(string name, int count)
        => new($"The Access Point with name '{name}' is still used by {count} endpoint(s) and can therefore not be deleted");

    private static string? ChildText(XElement element, string name)
    {
        var text = element.Element(name)?.Value.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private async Task<SmpAccessPoint> GetExistingAsync(string name, CancellationToken cancellationToken)
    {
        var realName = name?.Trim() ?? string.Empty;
        if (!SmpAccessPointHelper.IsValidName(realName))
        {
            throw new SmpBadRequestException($"The Access Point name '{name}' is invalid");
        }

        return await accessPoints.GetByNameAsync(realName, cancellationToken)
            ?? throw new SmpNotFoundException($"The Access Point with name '{realName}' does not exist");
    }
}
