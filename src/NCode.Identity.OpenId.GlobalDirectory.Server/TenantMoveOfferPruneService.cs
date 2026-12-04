// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NCode.Identity.OpenId.GlobalDirectory.Server.Logging;
using NCode.Identity.OpenId.GlobalDirectory.Server.Stores;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

/// <summary>
/// Deletes the expired tenant move offers every <see cref="PruneInterval"/>, the lifetime of an offer. A prune that
/// fails is logged and runs again at the next interval.
/// </summary>
// See ADR-1514.
internal sealed class TenantMoveOfferPruneService(
    ITenantMoveOfferPruner pruner,
    TimeProvider timeProvider,
    ILogger<TenantMoveOfferPruneService> logger
) : BackgroundService
{
    /// <summary>
    /// Gets the time between two prunes of the expired tenant move offers.
    /// </summary>
    internal static TimeSpan PruneInterval { get; } = DefaultDirectoryStore.MoveOfferLifetime;

    private ITenantMoveOfferPruner Pruner { get; } = pruner;

    private TimeProvider TimeProvider { get; } = timeProvider;

    private ILogger<TenantMoveOfferPruneService> Logger { get; } = logger;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PruneInterval, TimeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await PruneAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected on shutdown.
        }
    }

    /// <summary>
    /// Deletes the expired tenant move offers and logs a failure instead of throwing it.
    /// </summary>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>The <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
    internal async ValueTask PruneAsync(CancellationToken cancellationToken)
    {
        try
        {
            var count = await Pruner.PruneExpiredAsync(cancellationToken);
            if (count > 0)
            {
                Logger.MoveOffersPruned(count);
            }
        }
        // A timeout throws OperationCanceledException with the token untouched; only a cancelled token is shutdown.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            Logger.MoveOfferPruneFailed(exception);
        }
    }
}
