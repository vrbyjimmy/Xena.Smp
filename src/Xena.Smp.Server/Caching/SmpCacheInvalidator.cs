// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Domain;
using Xena.Smp.Hooks;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Server.Caching;

/// <summary>Drops cached data on all nodes after each committed change.</summary>
/// <remarks>The cache is resolved on first use: it reads with the managers, which take all listeners.</remarks>
public sealed class SmpCacheInvalidator(IServiceProvider services) : ISmpChangeListener
{
    private SmpPublicDataCache? _cache;

    private SmpPublicDataCache Cache => _cache ??= services.GetRequiredService<SmpPublicDataCache>();

    /// <inheritdoc/>
    public Task ServiceGroupCreatedAsync(SmpServiceGroup serviceGroup, bool createdInSml)
        => Cache.InvalidateParticipantAsync(serviceGroup.ParticipantId);

    /// <inheritdoc/>
    public Task ServiceGroupUpdatedAsync(ParticipantIdentifier participantId) => Cache.InvalidateParticipantAsync(participantId);

    /// <inheritdoc/>
    public Task ServiceGroupDeletedAsync(ParticipantIdentifier participantId, bool deletedInSml) => Cache.InvalidateParticipantAsync(participantId);

    /// <inheritdoc/>
    public Task ServiceInformationSavedAsync(SmpServiceInformation serviceInformation, bool created)
        => Cache.InvalidateParticipantAsync(serviceInformation.ParticipantId);

    /// <inheritdoc/>
    public Task ServiceInformationDeletedAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId)
        => Cache.InvalidateParticipantAsync(participantId);

    /// <inheritdoc/>
    public Task RedirectSavedAsync(SmpRedirect redirect, bool created) => Cache.InvalidateParticipantAsync(redirect.ParticipantId);

    /// <inheritdoc/>
    public Task RedirectDeletedAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId)
        => Cache.InvalidateParticipantAsync(participantId);

    /// <inheritdoc/>
    public Task BusinessCardSavedAsync(SmpBusinessCard businessCard, bool syncToDirectory)
        => Cache.InvalidateParticipantAsync(businessCard.ParticipantId);

    /// <inheritdoc/>
    public Task BusinessCardDeletedAsync(ParticipantIdentifier participantId, bool syncToDirectory) => Cache.InvalidateParticipantAsync(participantId);

    /// <inheritdoc/>
    public Task EndpointsChangedAsync() => Cache.InvalidateAllAsync();

    /// <inheritdoc/>
    public Task SettingsChangedAsync() => Cache.InvalidateSettingsAsync();
}
