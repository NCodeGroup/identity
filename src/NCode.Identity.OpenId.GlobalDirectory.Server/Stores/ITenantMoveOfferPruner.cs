// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

namespace NCode.Identity.OpenId.GlobalDirectory.Server.Stores;

/// <summary>
/// Deletes the tenant move offers whose expiry has passed.
/// </summary>
internal interface ITenantMoveOfferPruner
{
    /// <summary>
    /// Deletes every tenant move offer whose expiry is at or before the current time, in batches that each commit on
    /// their own, and keeps an offer that its source cell renews meanwhile.
    /// </summary>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>The number of offers deleted.</returns>
    ValueTask<int> PruneExpiredAsync(CancellationToken cancellationToken);
}
