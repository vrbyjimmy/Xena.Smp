// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server.Caching;

/// <summary>Reads the public data from the database; the cache calls it on a miss.</summary>
public interface ISmpPublicDataSource
{
    /// <summary>Everything public of the participant, or <c>null</c> if it has no service group.</summary>
    Task<SmpPublicParticipant?> LoadParticipantAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken);

    /// <summary>The runtime settings.</summary>
    Task<SmpSettings> LoadSettingsAsync(CancellationToken cancellationToken);
}

/// <summary>Reads the public data with the managers.</summary>
public sealed class SmpPublicDataSource(
    ServiceGroupManager serviceGroups,
    ServiceInformationManager serviceInformation,
    RedirectManager redirects,
    BusinessCardManager businessCards,
    SettingsManager settings) : ISmpPublicDataSource
{
    /// <inheritdoc/>
    public async Task<SmpPublicParticipant?> LoadParticipantAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        var serviceGroup = await serviceGroups.GetAsync(participantId, cancellationToken);
        if (serviceGroup is null)
        {
            return null;
        }

        var infos = await serviceInformation.GetAllOfServiceGroupAsync(serviceGroup.ParticipantId, cancellationToken);
        var redirectList = await redirects.GetAllOfServiceGroupAsync(serviceGroup.ParticipantId, cancellationToken);
        var businessCard = await businessCards.GetAsync(serviceGroup.ParticipantId, cancellationToken);
        return SmpPublicParticipant.Of(serviceGroup, infos, redirectList, businessCard);
    }

    /// <inheritdoc/>
    public Task<SmpSettings> LoadSettingsAsync(CancellationToken cancellationToken) => settings.GetAsync(cancellationToken);
}
