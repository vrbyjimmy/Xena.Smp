// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Domain;

/// <summary>A redirect of one document type of a service group to another SMP.</summary>
public sealed class SmpRedirect
{
    /// <summary>Creates a redirect.</summary>
    public SmpRedirect(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId, string targetHref, string? subjectUniqueIdentifier, string? certificate, string? extension)
    {
        ParticipantId = participantId ?? throw new ArgumentNullException(nameof(participantId));
        DocumentTypeId = documentTypeId ?? throw new ArgumentNullException(nameof(documentTypeId));
        ArgumentException.ThrowIfNullOrEmpty(targetHref);
        TargetHref = targetHref;
        SubjectUniqueIdentifier = subjectUniqueIdentifier;
        Certificate = certificate;
        Extensions = SmpExtensionList.Of(extension);
    }

    /// <summary>The ID: <c>service-group-ID-document-type-ID</c>.</summary>
    public string Id => ServiceGroupId + "-" + DocumentTypeId.UriEncoded;

    /// <summary>The participant identifier of the service group.</summary>
    public ParticipantIdentifier ParticipantId { get; }

    /// <summary>The ID of the service group.</summary>
    public string ServiceGroupId => ParticipantId.UriEncoded;

    /// <summary>The document type identifier.</summary>
    public DocumentTypeIdentifier DocumentTypeId { get; }

    /// <summary>The URL of the other SMP.</summary>
    public string TargetHref { get; }

    /// <summary>The subject unique identifier of the certificate of the other SMP (Peppol SMP 1).</summary>
    public string? SubjectUniqueIdentifier { get; }

    /// <summary>The PEM certificate of the other SMP (OASIS BDXR SMP 1 and 2).</summary>
    public string? Certificate { get; }

    /// <summary>The extensions.</summary>
    public SmpExtensionList Extensions { get; }
}
