// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NCode.Buffers;
using NCode.Identity.Json;
using NCode.Identity.OpenId.GlobalDirectory.Server.Entities;
using NCode.Identity.Persistence;

namespace NCode.Identity.OpenId.GlobalDirectory.Server.Stores;

/// <summary>
/// Provides the <see cref="DirectoryDbContext"/> store behind every route of the directory: the tenant, team, cell and
/// platform directories, and the prune of the expired tenant move offers. Every call is its own atomic operation, and
/// so is every batch of a prune: it opens a <see cref="DirectoryDbContext"/> of its own and commits its writes before
/// it returns. A call that decides from what it reads before it writes, such as a reservation, runs in a serializable
/// transaction.
/// </summary>
/// <remarks>
/// A tenant's limit is enforced from the documents alone. The platform document and the team documents carry the
/// <c>max_tenants</c> setting, and each team document carries its parent team's identifier, so the directory knows the
/// lineage and the subtree of every team without any other source. The control-plane cell's root tenant, which
/// <see cref="DirectoryControlPlaneOptions.TenantId"/> names, is held from configuration by the anchor initializer,
/// placed in that cell, and is never offered to, moved into another cell or retired; every other tenant, the root
/// tenant of every other cell included, is reserved and placed by its cell.
/// </remarks>
// See ADR-1160.
// See ADR-1411.
internal sealed class DefaultDirectoryStore(
    IDbContextFactory<DirectoryDbContext> dbContextFactory,
    IOptions<DirectoryServerOptions> options,
    IPersistedPayloadSerializer payloadSerializer,
    ISurrogateKeyGenerator keyGenerator,
    TimeProvider timeProvider
)
    : ITenantDirectory,
        IDirectoryTenantWriter,
        IDirectoryTeamWriter,
        ITenantMoveOfferPruner,
        ITeamDirectory,
        ICellDirectory,
        ICellClientKeyStore,
        IPlatformDirectory,
        IReplicatedDocumentDirectory
{
    private const string WriteForbiddenDetail =
        "Only the cell that holds a tenant, or the control-plane cell, writes it.";

    /// <summary>
    /// Gets how long a tenant move offer lasts before it expires, which is also how often the directory deletes the
    /// expired offers.
    /// </summary>
    /// <remarks>
    /// It equals the lifetime of the one-time transfer key that the target cell issues for the move,
    /// <c>DefaultTenantTransferKeyService.Lifetime</c>, so an offer does not outlive the key that its export is sealed
    /// under.
    /// </remarks>
    internal static TimeSpan MoveOfferLifetime { get; } = TimeSpan.FromHours(1);

    /// <summary>
    /// The number of move offers that one batch of a prune reads.
    /// </summary>
    internal const int MoveOfferPruneBatchSize = 256;

    private static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Gets the configuration key of <see cref="DirectoryControlPlaneOptions.TenantId"/>, which the store names in each
    /// message that refuses the configured tenant.
    /// </summary>
    private static string ControlPlaneTenantIdKey =>
        DirectoryControlPlaneOptions.GetConfigurationKey(
            nameof(DirectoryControlPlaneOptions.TenantId)
        );

    /// <summary>
    /// Refuses a report or registration whose region or kind differs from the cell's registered ones, which never
    /// change.
    /// </summary>
    /// <param name="cell">The stored <see cref="CellRecord"/>.</param>
    /// <param name="region">The region that the report or registration names.</param>
    /// <param name="kind">The kind that the report or registration names.</param>
    /// <exception cref="CellDirectoryConflictException">The region or the kind differs from the cell's.</exception>
    private static void ThrowIfRegionOrKindDiffers(CellRecord cell, string region, string kind)
    {
        var isRegionSame = string.Equals(cell.Region, region, StringComparison.Ordinal);
        var isKindSame = string.Equals(cell.Kind, kind, StringComparison.Ordinal);
        if (!isRegionSame || !isKindSame)
        {
            throw new CellDirectoryConflictException(
                $"The cell '{cell.Name}' is registered in the region '{cell.Region}' as the kind '{cell.Kind}'."
            );
        }
    }

    /// <summary>
    /// Normalizes a management URL for comparison: lower-case scheme and host, the default port dropped and no trailing
    /// slash.
    /// </summary>
    /// <param name="url">The management URL to normalize.</param>
    /// <returns>The normalized form of <paramref name="url"/>.</returns>
    private static string NormalizeManagementUrl(string url)
    {
        // A stored URL that does not parse is its own key, so it never equals a parsed one.
        if (!AbsoluteUri.TryParseAnyHttpServiceUrl(url, out var uri))
            return url;

        var origin = uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
        return origin.ToLowerInvariant() + uri.AbsolutePath.TrimEnd('/');
    }

    /// <summary>
    /// Retires a team's authority document when the directory holds one with content: its content becomes <c>null</c>
    /// at the same revision, and the feed keeps only that change for the document. The caller runs in a serializable
    /// transaction and has saved the counter row that numbers the changes.
    /// </summary>
    /// <param name="dbContext">The <see cref="DirectoryDbContext"/> whose transaction the caller holds.</param>
    /// <param name="normalizedTeamId">The normalized identifier of the team that was retired.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="ValueTask"/> that completes when the retire is tracked by
    /// <paramref name="dbContext"/>.</returns>
    private static async ValueTask RetireTeamAuthorityAsync(
        DirectoryDbContext dbContext,
        string normalizedTeamId,
        CancellationToken cancellationToken
    )
    {
        var kind = ReplicatedDocumentKinds.TeamAuthority;
        var stored = await dbContext.ReplicatedDocuments.SingleOrDefaultAsync(
            entity => entity.Kind == kind && entity.Key == normalizedTeamId,
            cancellationToken
        );
        if (stored?.DocumentJson is null)
        {
            return;
        }

        var change = new DirectoryChangeRecord
        {
            Sequence = await NextSequenceAsync(dbContext, cancellationToken),
            DocumentKind = kind,
            DocumentKey = normalizedTeamId,
            Revision = stored.Revision,
            DocumentJson = null,
        };

        await dbContext
            .Changes.Where(entity =>
                entity.DocumentKind == kind && entity.DocumentKey == normalizedTeamId
            )
            .ExecuteDeleteAsync(cancellationToken);
        dbContext.Changes.Add(change);
        stored.DocumentJson = null;
    }

    /// <summary>
    /// Parses the stored content of a replicated document.
    /// </summary>
    /// <param name="contentJson">The stored content as JSON text, or <c>null</c> for a retired document.</param>
    /// <returns>The parsed content, or <see langword="null"/> for a retired document.</returns>
    /// <exception cref="JsonException">The stored content is not JSON.</exception>
    private static JsonElement? ParseReplicatedContent(string? contentJson)
    {
        if (contentJson is null)
            return null;

        return JsonElement.Parse(contentJson);
    }

    private IDbContextFactory<DirectoryDbContext> DbContextFactory { get; } = dbContextFactory;

    private IOptions<DirectoryServerOptions> ServerOptions { get; } = options;

    /// <summary>
    /// Gets the serializer that writes and reads the schema-versioned envelope of every stored team and platform
    /// document.
    /// </summary>
    private IPersistedPayloadSerializer PayloadSerializer { get; } = payloadSerializer;

    /// <summary>
    /// Gets the generator that mints the surrogate key of every record the store adds.
    /// </summary>
    private ISurrogateKeyGenerator KeyGenerator { get; } = keyGenerator;

    private TimeProvider TimeProvider { get; } = timeProvider;

    /// <summary>
    /// Normalizes an identifier or an issuer into the lower-case form that the directory stores and compares, so a
    /// lookup ignores case.
    /// </summary>
    /// <param name="value">The identifier or issuer to normalize.</param>
    /// <returns>The invariant lower-case form of <paramref name="value"/>.</returns>
    private static string Normalize(string value) => value.ToLowerInvariant();

    /// <summary>
    /// Increments the counter row that numbers the changes and returns the new value. The caller runs in a serializable
    /// transaction, so the writers of changes serialize on the row and the commit order equals the sequence order.
    /// </summary>
    /// <param name="dbContext">The <see cref="DirectoryDbContext"/> whose transaction holds the counter row.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>The new value of the counter, which is the sequence number of the change.</returns>
    private static async ValueTask<long> NextSequenceAsync(
        DirectoryDbContext dbContext,
        CancellationToken cancellationToken
    )
    {
        var counter = await dbContext.Sequences.SingleOrDefaultAsync(
            entity => entity.Id == DirectorySequenceRecord.SingletonId,
            cancellationToken
        );
        if (counter is null)
        {
            // Two first writers both insert the row; the serializable transaction fails one, and its execution
            // strategy runs it again over the row the other committed.
            counter = new DirectorySequenceRecord();
            dbContext.Sequences.Add(counter);
        }

        counter.LastSequence++;
        return counter.LastSequence;
    }

    /// <summary>
    /// Gets the detail that refuses an offer or a move of the control-plane cell's root tenant, which
    /// <see cref="DirectoryControlPlaneOptions.TenantId"/> names: the directory places that tenant in the control-plane
    /// cell from its own configuration, which alone changes it, so it never leaves that cell.
    /// </summary>
    /// <param name="tenantId">The identifier of the tenant to offer or move.</param>
    /// <returns>
    /// The detail of the refusal, or <c>null</c> when the tenant is not the control-plane cell's root tenant.
    /// </returns>
    private string? GetControlPlaneTenantMoveDetailOrDefault(string tenantId)
    {
        var normalizedTenantId = Normalize(tenantId);
        var controlPlaneTenantId = ServerOptions.Value.ControlPlane.TenantId;
        var normalizedControlPlaneTenantId = Normalize(controlPlaneTenantId);
        return string.Equals(
            normalizedTenantId,
            normalizedControlPlaneTenantId,
            StringComparison.Ordinal
        )
            ? $"The tenant '{tenantId}' is the control-plane cell's root tenant, which {ControlPlaneTenantIdKey} names, and it never leaves that cell."
            : null;
    }

    /// <summary>
    /// Gets the detail that refuses the retirement of the control-plane cell's root tenant, which
    /// <see cref="DirectoryControlPlaneOptions.TenantId"/> names: it is the platform's trust anchor, which only the
    /// directory's configuration changes.
    /// </summary>
    /// <param name="tenantId">The identifier of the tenant to retire.</param>
    /// <returns>
    /// The detail of the refusal, or <c>null</c> when the tenant is not the control-plane cell's root tenant.
    /// </returns>
    private string? GetControlPlaneTenantRetireDetailOrDefault(string tenantId)
    {
        var normalizedTenantId = Normalize(tenantId);
        var normalizedControlPlaneTenantId = Normalize(ServerOptions.Value.ControlPlane.TenantId);
        return string.Equals(
            normalizedTenantId,
            normalizedControlPlaneTenantId,
            StringComparison.Ordinal
        )
            ? $"The tenant '{tenantId}' is the control-plane cell's root tenant, the platform's trust anchor, which {ControlPlaneTenantIdKey} names, and it changes only by that configuration."
            : null;
    }

    /// <summary>
    /// Gets the detail that refuses a placement or a move of a tenant into the control-plane cell: that cell is
    /// dedicated to its root tenant, which the directory holds from its own configuration, so no other tenant is placed
    /// in it.
    /// </summary>
    /// <param name="tenantId">The identifier of the tenant to place or move.</param>
    /// <param name="cell">The name of the cell that would hold the tenant.</param>
    /// <returns>
    /// The detail of the refusal, or <c>null</c> when the cell is not the control-plane cell or the tenant is its root
    /// tenant.
    /// </returns>
    private string? GetDedicatedControlPlaneCellDetailOrDefault(string tenantId, string cell)
    {
        var controlPlane = ServerOptions.Value.ControlPlane;
        var isControlPlaneCell = string.Equals(cell, controlPlane.Cell, StringComparison.Ordinal);
        if (!isControlPlaneCell || GetControlPlaneTenantMoveDetailOrDefault(tenantId) is not null)
        {
            return null;
        }

        return $"The cell '{cell}' is the control-plane cell, which holds only the control-plane tenant, so it cannot hold the tenant '{tenantId}'.";
    }

    #region ITenantDirectory

    /// <inheritdoc />
    async ValueTask<ReservationResult> ITenantDirectory.ReserveAsync(
        TenantReservation reservation,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var tenantId = reservation.TenantId;
                var normalizedTenantId = Normalize(tenantId);
                var normalizedIssuer = reservation.Issuer is { } requestedIssuer
                    ? Normalize(requestedIssuer)
                    : null;
                var normalizedTeamId = reservation.TeamId is { } requestedTeamId
                    ? Normalize(requestedTeamId)
                    : null;

                var existing = await dbContext
                    .Tenants.AsNoTracking()
                    .Where(entity => entity.NormalizedTenantId == normalizedTenantId)
                    .Select(entity => new
                    {
                        entity.State,
                        entity.Cell,
                        entity.NormalizedIssuer,
                        entity.NormalizedTeamId,
                    })
                    .SingleOrDefaultAsync(cancellationToken);
                if (existing?.State == TenantRecord.StateRetired)
                {
                    return ReservationResult.Conflict(
                        $"The tenant identifier '{tenantId}' belonged to a deleted tenant and is never reissued."
                    );
                }

                if (existing is not null)
                {
                    // A creation that runs again finds its own record: the calling cell holds it for the same
                    // issuer and team, reserved or placed. A creation runs again after the acknowledgement of its
                    // reservation or its placement is lost, or after its insert failed, and the cell writes the
                    // tenant's row last, so it completes the tenant the directory holds for it (ADR-1411).
                    if (
                        string.Equals(existing.Cell, reservation.Cell, StringComparison.Ordinal)
                        && string.Equals(
                            existing.NormalizedIssuer,
                            normalizedIssuer,
                            StringComparison.Ordinal
                        )
                        && string.Equals(
                            existing.NormalizedTeamId,
                            normalizedTeamId,
                            StringComparison.Ordinal
                        )
                    )
                    {
                        return ReservationResult.Reserved();
                    }

                    return ReservationResult.Conflict(
                        $"Another tenant already has the identifier '{tenantId}'."
                    );
                }

                // A tenant without an issuer is reserved by its identifier alone: no issuer is judged, because a null
                // would match every tenant without one and every retired record.
                if (reservation.Issuer is { } issuer)
                {
                    if (
                        await dbContext.Tenants.AnyAsync(
                            entity => entity.NormalizedIssuer == normalizedIssuer,
                            cancellationToken
                        )
                    )
                    {
                        return ReservationResult.Conflict(
                            $"Another tenant already has the issuer '{issuer}'."
                        );
                    }

                    var retiredIssuerDetail = await FindRetiredIssuerConflictAsync(
                        dbContext,
                        tenantId,
                        issuer,
                        cancellationToken
                    );
                    if (retiredIssuerDetail is not null)
                    {
                        return ReservationResult.Conflict(retiredIssuerDetail);
                    }
                }

                if (reservation.TeamId is { } teamId)
                {
                    var fullTeamDetail = await FindTeamAtLimitAsync(
                        dbContext,
                        teamId,
                        cancellationToken
                    );
                    if (fullTeamDetail is not null)
                    {
                        return ReservationResult.Conflict(fullTeamDetail);
                    }
                }

                var now = TimeProvider.GetUtcNow();
                var reservedTenant = new TenantRecord
                {
                    Id = KeyGenerator.CreateKey(),
                    TenantId = tenantId,
                    NormalizedTenantId = normalizedTenantId,
                    Issuer = reservation.Issuer,
                    NormalizedIssuer = normalizedIssuer,
                    NormalizedTeamId = normalizedTeamId,
                    Cell = reservation.Cell,
                    State = TenantRecord.StateReserved,
                    CreatedWhen = now,
                    ModifiedWhen = now,
                };
                dbContext.Tenants.Add(reservedTenant);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return ReservationResult.Reserved();
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask<ReservationResult> ITenantDirectory.PlaceAsync(
        TenantPlacementRequest placement,
        CancellationToken cancellationToken
    )
    {
        var dedicatedDetail = GetDedicatedControlPlaneCellDetailOrDefault(
            placement.TenantId,
            placement.Cell
        );
        if (dedicatedDetail is not null)
        {
            return ReservationResult.Conflict(dedicatedDetail);
        }

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var tenantId = placement.TenantId;
                var normalizedTenantId = Normalize(tenantId);
                var tenant = await dbContext.Tenants.SingleOrDefaultAsync(
                    entity => entity.NormalizedTenantId == normalizedTenantId,
                    cancellationToken
                );
                if (tenant is null)
                {
                    return ReservationResult.Conflict($"The tenant '{tenantId}' is not reserved.");
                }

                if (tenant.State == TenantRecord.StateRetired)
                {
                    // A retired identifier is never reissued, so a placement cannot bring it back.
                    return ReservationResult.Conflict(
                        $"The tenant identifier '{tenantId}' belonged to a deleted tenant and is never reissued."
                    );
                }

                var isReservedElsewhere = !string.Equals(
                    tenant.Cell,
                    placement.Cell,
                    StringComparison.Ordinal
                );
                if (!isReservedElsewhere)
                {
                    var normalizedPlacementIssuer = placement.Issuer is { } placementIssuer
                        ? Normalize(placementIssuer)
                        : null;
                    isReservedElsewhere = !string.Equals(
                        tenant.NormalizedIssuer,
                        normalizedPlacementIssuer,
                        StringComparison.Ordinal
                    );
                }

                if (isReservedElsewhere)
                {
                    return ReservationResult.Conflict(
                        $"The tenant '{tenantId}' is reserved for another cell or issuer."
                    );
                }

                if (tenant.State == TenantRecord.StatePlaced)
                {
                    return ReservationResult.Reserved();
                }

                tenant.State = TenantRecord.StatePlaced;
                tenant.ModifiedWhen = TimeProvider.GetUtcNow();

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return ReservationResult.Reserved();
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask ITenantDirectory.ReleaseAsync(
        string tenantId,
        CancellationToken cancellationToken
    )
    {
        // A write through ITenantDirectory is the directory's own and carries every cell's authority.
        await ReleaseCoreAsync(tenantId, callerCell: null, cancellationToken);
    }

    /// <summary>
    /// Releases the reservation of a tenant in a serializable transaction. A tenant with no record has nothing to
    /// release, and a tenant that is not in the reserved state keeps its record.
    /// </summary>
    /// <param name="tenantId">The identifier of the tenant whose reservation is released.</param>
    /// <param name="callerCell">The name of the calling cell, or <c>null</c> for the directory's own call.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>
    /// A forbidden result when the caller's cell does not hold the tenant and is not the control-plane cell; otherwise,
    /// a done result.
    /// </returns>
    private async ValueTask<DirectoryTenantWriteResult> ReleaseCoreAsync(
        string tenantId,
        string? callerCell,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var normalizedTenantId = Normalize(tenantId);
                var tenant = await dbContext.Tenants.SingleOrDefaultAsync(
                    entity => entity.NormalizedTenantId == normalizedTenantId,
                    cancellationToken
                );
                if (tenant is null)
                {
                    // A tenant with no record has nothing to release, whoever asks.
                    return DirectoryTenantWriteResult.Done();
                }

                if (!IsAuthorized(callerCell, tenant.Cell))
                {
                    return DirectoryTenantWriteResult.Forbidden(WriteForbiddenDetail);
                }

                if (tenant.State != TenantRecord.StateReserved)
                {
                    return DirectoryTenantWriteResult.Done();
                }

                dbContext.Tenants.Remove(tenant);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return DirectoryTenantWriteResult.Done();
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask<MoveResult> ITenantDirectory.MoveAsync(
        string tenantId,
        string fromCell,
        string toCell,
        CancellationToken cancellationToken
    )
    {
        var controlPlaneDetail = GetControlPlaneTenantMoveDetailOrDefault(tenantId);
        if (controlPlaneDetail is not null)
        {
            return MoveResult.Conflict(controlPlaneDetail);
        }

        var dedicatedDetail = GetDedicatedControlPlaneCellDetailOrDefault(tenantId, toCell);
        if (dedicatedDetail is not null)
        {
            return MoveResult.Conflict(dedicatedDetail);
        }

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var normalizedTenantId = Normalize(tenantId);
                var tenant = await dbContext.Tenants.SingleOrDefaultAsync(
                    entity =>
                        entity.NormalizedTenantId == normalizedTenantId
                        && entity.State == TenantRecord.StatePlaced,
                    cancellationToken
                );
                if (tenant is null)
                {
                    return MoveResult.Conflict($"The tenant '{tenantId}' is not placed in a cell.");
                }

                // A move that runs again after its commit's acknowledgement is lost finds the tenant in the
                // target cell, which the route allows only as the caller, with the offer consumed.
                if (
                    string.Equals(tenant.Cell, toCell, StringComparison.Ordinal)
                    && !string.Equals(fromCell, toCell, StringComparison.Ordinal)
                )
                {
                    return MoveResult.Moved();
                }

                if (!string.Equals(tenant.Cell, fromCell, StringComparison.Ordinal))
                {
                    return MoveResult.Conflict(
                        $"The tenant '{tenantId}' is not placed in the cell '{fromCell}'."
                    );
                }

                if (string.Equals(fromCell, toCell, StringComparison.Ordinal))
                {
                    return MoveResult.Conflict(
                        $"The tenant '{tenantId}' is already placed in the cell '{toCell}'."
                    );
                }

                var from = await dbContext
                    .Cells.AsNoTracking()
                    .SingleOrDefaultAsync(
                        entity => entity.Name == fromCell && !entity.IsRetired,
                        cancellationToken
                    );
                if (from is null)
                {
                    return MoveResult.Conflict($"The cell '{fromCell}' is not registered.");
                }

                var to = await dbContext
                    .Cells.AsNoTracking()
                    .SingleOrDefaultAsync(
                        entity => entity.Name == toCell && !entity.IsRetired,
                        cancellationToken
                    );
                if (to is null)
                {
                    return MoveResult.Conflict($"The cell '{toCell}' is not registered.");
                }

                if (!string.Equals(from.Region, to.Region, StringComparison.Ordinal))
                {
                    return MoveResult.Conflict(
                        $"The cells '{fromCell}' and '{toCell}' are in different regions, and a tenant moves only within its region."
                    );
                }

                var offer = await dbContext.TenantMoveOffers.SingleOrDefaultAsync(
                    entity => entity.NormalizedTenantId == normalizedTenantId,
                    cancellationToken
                );
                if (
                    offer is null
                    || !string.Equals(offer.FromCell, fromCell, StringComparison.Ordinal)
                    || !string.Equals(offer.ToCell, toCell, StringComparison.Ordinal)
                )
                {
                    return MoveResult.Conflict(
                        $"The cell '{fromCell}' has not offered the tenant '{tenantId}' to the cell '{toCell}'."
                    );
                }

                var now = TimeProvider.GetUtcNow();
                if (offer.ExpiresWhen <= now)
                {
                    return MoveResult.Conflict(
                        $"The offer of the tenant '{tenantId}' to the cell '{toCell}' has expired."
                    );
                }

                dbContext.TenantMoveOffers.Remove(offer);
                tenant.Cell = toCell;
                tenant.ModifiedWhen = now;

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return MoveResult.Moved();
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask<MoveOfferResult> ITenantDirectory.OfferMoveAsync(
        string tenantId,
        string fromCell,
        string toCell,
        CancellationToken cancellationToken
    )
    {
        var controlPlaneDetail = GetControlPlaneTenantMoveDetailOrDefault(tenantId);
        if (controlPlaneDetail is not null)
        {
            return MoveOfferResult.Conflict(controlPlaneDetail);
        }

        var dedicatedDetail = GetDedicatedControlPlaneCellDetailOrDefault(tenantId, toCell);
        if (dedicatedDetail is not null)
        {
            return MoveOfferResult.Conflict(dedicatedDetail);
        }

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var normalizedTenantId = Normalize(tenantId);
                var tenant = await dbContext
                    .Tenants.AsNoTracking()
                    .SingleOrDefaultAsync(
                        entity =>
                            entity.NormalizedTenantId == normalizedTenantId
                            && entity.State == TenantRecord.StatePlaced,
                        cancellationToken
                    );
                if (tenant is null)
                {
                    return MoveOfferResult.Conflict(
                        $"The tenant '{tenantId}' is not placed in a cell."
                    );
                }

                if (!string.Equals(tenant.Cell, fromCell, StringComparison.Ordinal))
                {
                    return MoveOfferResult.Conflict(
                        $"The tenant '{tenantId}' is not placed in the cell '{fromCell}'."
                    );
                }

                if (string.Equals(fromCell, toCell, StringComparison.Ordinal))
                {
                    return MoveOfferResult.Conflict(
                        $"The tenant '{tenantId}' is already placed in the cell '{toCell}'."
                    );
                }

                var from = await dbContext
                    .Cells.AsNoTracking()
                    .SingleOrDefaultAsync(
                        entity => entity.Name == fromCell && !entity.IsRetired,
                        cancellationToken
                    );
                if (from is null)
                {
                    return MoveOfferResult.Conflict($"The cell '{fromCell}' is not registered.");
                }

                var to = await dbContext
                    .Cells.AsNoTracking()
                    .SingleOrDefaultAsync(
                        entity => entity.Name == toCell && !entity.IsRetired,
                        cancellationToken
                    );
                if (to is null)
                {
                    return MoveOfferResult.Conflict($"The cell '{toCell}' is not registered.");
                }

                if (!string.Equals(from.Region, to.Region, StringComparison.Ordinal))
                {
                    return MoveOfferResult.Conflict(
                        $"The cells '{fromCell}' and '{toCell}' are in different regions, and a tenant moves only within its region."
                    );
                }

                var now = TimeProvider.GetUtcNow();
                var offer = await dbContext.TenantMoveOffers.SingleOrDefaultAsync(
                    entity => entity.NormalizedTenantId == normalizedTenantId,
                    cancellationToken
                );
                if (offer is null)
                {
                    var newOffer = new TenantMoveOfferRecord
                    {
                        Id = KeyGenerator.CreateKey(),
                        NormalizedTenantId = normalizedTenantId,
                        TenantId = tenant.TenantId,
                        FromCell = fromCell,
                        ToCell = toCell,
                        CreatedWhen = now,
                        ExpiresWhen = now.Add(MoveOfferLifetime),
                    };
                    dbContext.TenantMoveOffers.Add(newOffer);
                }
                else
                {
                    offer.TenantId = tenant.TenantId;
                    offer.FromCell = fromCell;
                    offer.ToCell = toCell;
                    offer.CreatedWhen = now;
                    offer.ExpiresWhen = now.Add(MoveOfferLifetime);
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return MoveOfferResult.Offered();
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask ITenantDirectory.RetireAsync(
        TenantRetirement retirement,
        CancellationToken cancellationToken
    )
    {
        // A write through ITenantDirectory is the directory's own and carries every cell's authority.
        await RetireCoreAsync(retirement, callerCell: null, cancellationToken);
    }

    /// <summary>
    /// Retires a tenant in a serializable transaction. The tenant's record becomes retired and holds no issuer, and the
    /// issuer that the tenant held, or that the retirement names when the tenant has no record, is recorded as retired
    /// so that no other tenant takes it. The tenant's move offer, when it has one, is deleted in the same transaction.
    /// </summary>
    /// <param name="retirement">The <see cref="TenantRetirement"/> that names the tenant to retire.</param>
    /// <param name="callerCell">The name of the calling cell, or <c>null</c> for the directory's own call.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>
    /// A forbidden result when the caller's cell does not hold the tenant and is not the control-plane cell; otherwise,
    /// a done result, including when the tenant is already retired.
    /// </returns>
    private async ValueTask<DirectoryTenantWriteResult> RetireCoreAsync(
        TenantRetirement retirement,
        string? callerCell,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var tenantId = retirement.TenantId;
                var normalizedTenantId = Normalize(tenantId);
                var tenant = await dbContext.Tenants.SingleOrDefaultAsync(
                    entity => entity.NormalizedTenantId == normalizedTenantId,
                    cancellationToken
                );
                if (!IsAuthorized(callerCell, tenant?.Cell))
                {
                    return DirectoryTenantWriteResult.Forbidden(WriteForbiddenDetail);
                }

                if (GetControlPlaneTenantRetireDetailOrDefault(tenantId) is { } anchorDetail)
                {
                    return DirectoryTenantWriteResult.Conflict(anchorDetail);
                }

                var now = TimeProvider.GetUtcNow();
                string? issuer;
                if (tenant is null)
                {
                    // A tenant with no record holds no issuer the directory knows, so the retirement names it.
                    issuer = retirement.Issuer;
                    var retiredTenant = new TenantRecord
                    {
                        Id = KeyGenerator.CreateKey(),
                        TenantId = tenantId,
                        NormalizedTenantId = normalizedTenantId,
                        State = TenantRecord.StateRetired,
                        CreatedWhen = now,
                        ModifiedWhen = now,
                    };
                    dbContext.Tenants.Add(retiredTenant);
                }
                else if (tenant.State == TenantRecord.StateRetired)
                {
                    return DirectoryTenantWriteResult.Done();
                }
                else
                {
                    // The issuer the tenant holds is retired, so no other tenant can take it, whatever the
                    // retirement names. A retired record holds no issuer: the issuer is recorded as retired, below.
                    issuer = tenant.Issuer;
                    tenant.State = TenantRecord.StateRetired;
                    tenant.Issuer = null;
                    tenant.NormalizedIssuer = null;
                    tenant.NormalizedTeamId = null;
                    tenant.ModifiedWhen = now;
                }

                // A retired tenant never moves, so its offer is withdrawn with it.
                await dbContext
                    .TenantMoveOffers.Where(entity =>
                        entity.NormalizedTenantId == normalizedTenantId
                    )
                    .ExecuteDeleteAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(issuer))
                {
                    await AddRetiredIssuerAsync(dbContext, tenantId, issuer, cancellationToken);
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return DirectoryTenantWriteResult.Done();
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask<ReservationResult> ITenantDirectory.ChangeIssuerAsync(
        TenantIssuerChange change,
        CancellationToken cancellationToken
    )
    {
        // A write through ITenantDirectory is the directory's own and carries every cell's authority.
        var result = await ChangeIssuerCoreAsync(change, callerCell: null, cancellationToken);
        return result.Outcome == DirectoryTenantWriteOutcome.Done
            ? ReservationResult.Reserved()
            : ReservationResult.Conflict(result.Detail ?? string.Empty);
    }

    /// <summary>
    /// Changes the issuer of a tenant in a serializable transaction. The tenant must hold the previous issuer, the new
    /// issuer must be held by no other tenant and must not belong to a retired holder, and the issuer that the tenant
    /// gives up is recorded as retired.
    /// </summary>
    /// <param name="change">The <see cref="TenantIssuerChange"/> that names the tenant and its issuers.</param>
    /// <param name="callerCell">The name of the calling cell, or <c>null</c> for the directory's own call.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>
    /// A forbidden result when the caller's cell does not hold the tenant and is not the control-plane cell; a
    /// not-found result when the tenant has no record; a conflict result when the tenant is retired, does not hold the
    /// previous issuer or the new issuer is taken; otherwise, a done result, including when the tenant already holds
    /// the new issuer.
    /// </returns>
    private async ValueTask<DirectoryTenantWriteResult> ChangeIssuerCoreAsync(
        TenantIssuerChange change,
        string? callerCell,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var tenantId = change.TenantId;
                var normalizedTenantId = Normalize(tenantId);
                var tenant = await dbContext.Tenants.SingleOrDefaultAsync(
                    entity => entity.NormalizedTenantId == normalizedTenantId,
                    cancellationToken
                );
                if (!IsAuthorized(callerCell, tenant?.Cell))
                {
                    return DirectoryTenantWriteResult.Forbidden(WriteForbiddenDetail);
                }

                if (tenant is null)
                {
                    return DirectoryTenantWriteResult.NotFound(
                        $"The tenant '{tenantId}' has no record."
                    );
                }

                if (tenant.State == TenantRecord.StateRetired)
                {
                    return DirectoryTenantWriteResult.Conflict(
                        $"The tenant '{tenantId}' is retired."
                    );
                }

                var storedIssuer = tenant.NormalizedIssuer;
                var newIssuer = change.Issuer is { } issuerValue ? Normalize(issuerValue) : null;
                if (string.Equals(storedIssuer, newIssuer, StringComparison.Ordinal))
                {
                    // The tenant already holds the new issuer, so a retried change is done.
                    return DirectoryTenantWriteResult.Done();
                }

                var previousIssuer = change.PreviousIssuer is { } previousValue
                    ? Normalize(previousValue)
                    : null;
                if (!string.Equals(storedIssuer, previousIssuer, StringComparison.Ordinal))
                {
                    return DirectoryTenantWriteResult.Conflict(
                        $"The tenant '{tenantId}' does not hold the issuer '{change.PreviousIssuer}'."
                    );
                }

                if (change.Issuer is { } issuer)
                {
                    if (
                        await dbContext.Tenants.AnyAsync(
                            entity =>
                                entity.NormalizedIssuer == newIssuer
                                && entity.NormalizedTenantId != normalizedTenantId,
                            cancellationToken
                        )
                    )
                    {
                        return DirectoryTenantWriteResult.Conflict(
                            $"Another tenant already has the issuer '{issuer}'."
                        );
                    }

                    var retiredIssuerDetail = await FindRetiredIssuerConflictAsync(
                        dbContext,
                        tenantId,
                        issuer,
                        cancellationToken
                    );
                    if (retiredIssuerDetail is not null)
                    {
                        return DirectoryTenantWriteResult.Conflict(retiredIssuerDetail);
                    }
                }

                if (tenant.Issuer is { } heldIssuer)
                {
                    await AddRetiredIssuerAsync(dbContext, tenantId, heldIssuer, cancellationToken);
                }

                tenant.Issuer = change.Issuer;
                tenant.NormalizedIssuer = newIssuer;
                tenant.ModifiedWhen = TimeProvider.GetUtcNow();

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return DirectoryTenantWriteResult.Done();
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Gets whether a cell is authorized to write a tenant: the call is the directory's own, the cell holds the tenant
    /// or the cell is the control-plane cell. A tenant with no record, or a record that names no cell, is held by no
    /// cell.
    /// </summary>
    /// <param name="callerCell">
    /// The name of the cell that makes the call, or <c>null</c> for the directory's own call.
    /// </param>
    /// <param name="storedCell">The name of the cell that the tenant's record names, or <c>null</c>.</param>
    /// <returns><c>true</c> when the call is authorized; otherwise, <c>false</c>.</returns>
    private bool IsAuthorized(string? callerCell, string? storedCell) =>
        callerCell is null
        || string.Equals(callerCell, storedCell, StringComparison.Ordinal)
        || string.Equals(
            callerCell,
            ServerOptions.Value.ControlPlane.Cell,
            StringComparison.Ordinal
        );

    /// <inheritdoc />
    async ValueTask<TenantPlacement?> ITenantDirectory.GetPlacementOrDefaultAsync(
        string tenantId,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var normalizedTenantId = Normalize(tenantId);
        var tenant = await dbContext
            .Tenants.AsNoTracking()
            .Where(entity =>
                entity.NormalizedTenantId == normalizedTenantId
                && entity.State == TenantRecord.StatePlaced
            )
            .Select(entity => new
            {
                entity.TenantId,
                entity.Issuer,
                entity.Cell,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (tenant?.Cell is not { } cell)
        {
            return null;
        }

        var region = await dbContext
            .Cells.AsNoTracking()
            .Where(entity => entity.Name == cell)
            .Select(entity => entity.Region)
            .SingleOrDefaultAsync(cancellationToken);

        return new TenantPlacement
        {
            TenantId = tenant.TenantId,
            Issuer = tenant.Issuer,
            Cell = cell,
            Region = region ?? string.Empty,
        };
    }

    /// <inheritdoc />
    async ValueTask<DirectoryPage<CellTenant>?> ITenantDirectory.ListCellTenantsOrDefaultAsync(
        string cell,
        string? continuation,
        int limit,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrEmpty(cell);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var cellExists = await dbContext.Cells.AnyAsync(
            entity => entity.Name == cell,
            cancellationToken
        );
        if (!cellExists)
        {
            return null;
        }

        var query = dbContext
            .Tenants.AsNoTracking()
            .Where(entity =>
                entity.Cell == cell
                && (
                    entity.State == TenantRecord.StateReserved
                    || entity.State == TenantRecord.StatePlaced
                )
            );
        if (continuation is not null)
        {
            var normalizedContinuation = Normalize(continuation);
            query = query.Where(entity =>
                entity.NormalizedTenantId.CompareTo(normalizedContinuation) > 0
            );
        }

        var rows = await query
            .OrderBy(entity => entity.NormalizedTenantId)
            .Select(entity => new
            {
                entity.TenantId,
                entity.NormalizedTenantId,
                entity.Issuer,
                entity.NormalizedTeamId,
                entity.State,
            })
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > limit;
        var count = hasMore ? limit : rows.Count;
        var pageRows = rows.Take(count).ToList();
        var normalizedTenantIds = pageRows.Select(row => row.NormalizedTenantId).ToList();

        var retiredIssuers = await dbContext
            .RetiredIssuers.AsNoTracking()
            .Where(entity => normalizedTenantIds.Contains(entity.NormalizedTenantId))
            .OrderBy(entity => entity.NormalizedIssuer)
            .Select(entity => new { entity.NormalizedTenantId, entity.Issuer })
            .ToListAsync(cancellationToken);
        var retiredIssuersByTenant = retiredIssuers.ToLookup(
            entity => entity.NormalizedTenantId,
            entity => entity.Issuer,
            StringComparer.Ordinal
        );

        var items = new List<CellTenant>(count);
        foreach (var row in pageRows)
        {
            var item = new CellTenant
            {
                TenantId = row.TenantId,
                Issuer = row.Issuer,
                TeamId = row.NormalizedTeamId,
                State = row.State,
                RetiredIssuers = [.. retiredIssuersByTenant[row.NormalizedTenantId]],
            };
            items.Add(item);
        }

        var next = hasMore ? pageRows[^1].NormalizedTenantId : null;
        return new DirectoryPage<CellTenant> { Items = items, Continuation = next };
    }

    /// <inheritdoc />
    async ValueTask<bool> ITenantDirectory.IsTenantIdRetiredAsync(
        string tenantId,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var normalizedTenantId = Normalize(tenantId);
        return await dbContext.Tenants.AnyAsync(
            entity =>
                entity.NormalizedTenantId == normalizedTenantId
                && entity.State == TenantRecord.StateRetired,
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask<string?> ITenantDirectory.GetRetiredIssuerHolderOrDefaultAsync(
        string issuer,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var normalizedIssuer = Normalize(issuer);
        return await GetRetiredIssuerHolderCoreAsync(
            dbContext,
            normalizedIssuer,
            cancellationToken
        );
    }

    /// <inheritdoc />
    // See ADR-1537.
    async ValueTask<DirectoryPage<TenantMoveOffer>> ITenantDirectory.ListMoveOffersAsync(
        string? continuation,
        int limit,
        CancellationToken cancellationToken
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var now = TimeProvider.GetUtcNow();
        var after = continuation is null ? null : Normalize(continuation);
        var query = dbContext.TenantMoveOffers.AsNoTracking();
        if (after is not null)
        {
            var cursor = after;
            query = query.Where(entity => entity.NormalizedTenantId.CompareTo(cursor) > 0);
        }

        var batch = await query
            .OrderBy(entity => entity.NormalizedTenantId)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = batch.Count > limit;
        var count = hasMore ? limit : batch.Count;

        // The expiry is compared after the read because the directory's model runs on SQLite in its tests, whose
        // provider cannot compare DateTimeOffset in SQL. The table holds at most one offer per tenant (its unique
        // index on NormalizedTenantId), so the batch never holds two offers for one tenant.
        var items = new List<TenantMoveOffer>(count);
        for (var index = 0; index < count; index++)
        {
            var row = batch[index];
            if (row.ExpiresWhen <= now)
            {
                continue;
            }

            var item = new TenantMoveOffer
            {
                TenantId = row.TenantId,
                FromCell = row.FromCell,
                ToCell = row.ToCell,
                CreatedWhen = row.CreatedWhen,
                ExpiresWhen = row.ExpiresWhen,
            };
            items.Add(item);
        }

        var next = hasMore ? batch[count - 1].NormalizedTenantId : null;
        return new DirectoryPage<TenantMoveOffer> { Items = items, Continuation = next };
    }

    /// <inheritdoc />
    // See ADR-1514.
    async ValueTask<int> ITenantMoveOfferPruner.PruneExpiredAsync(
        CancellationToken cancellationToken
    )
    {
        var total = 0;
        string? after = null;
        while (true)
        {
            var (read, removed, last) = await PruneMoveOfferBatchAsync(after, cancellationToken);
            total += removed;
            if (read < MoveOfferPruneBatchSize)
            {
                return total;
            }

            after = last;
        }
    }

    /// <summary>
    /// Deletes the expired move offers among one batch of <see cref="MoveOfferPruneBatchSize"/> offers that follow the
    /// given tenant in <see cref="TenantMoveOfferRecord.NormalizedTenantId"/> order. The batch is read and deleted in a
    /// serializable transaction of its own that the execution strategy retries, so an offer that its source cell renews
    /// meanwhile is kept. A batch that loses an offer to another delete, such as another replica's prune, a move or a
    /// retirement, deletes nothing and counts as a full batch that read up to its last offer, so the prune continues
    /// with the next batch.
    /// </summary>
    /// <param name="after">The normalized tenant identifier that the batch follows, or <c>null</c> to start at the
    /// first offer.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>
    /// The number of offers that the batch read, the number it deleted, and the normalized tenant identifier of its
    /// last offer, or <c>null</c> when it read none.
    /// </returns>
    private async ValueTask<(int Read, int Removed, string? Last)> PruneMoveOfferBatchAsync(
        string? after,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        string? last = null;
        try
        {
            return await executionStrategy.ExecuteAsync(
                async _ =>
                {
                    // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                    dbContext.ChangeTracker.Clear();
                    await using var transaction = await dbContext.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken
                    );

                    var query = dbContext.TenantMoveOffers.AsQueryable();
                    if (after is not null)
                    {
                        var cursor = after;
                        query = query.Where(entity =>
                            entity.NormalizedTenantId.CompareTo(cursor) > 0
                        );
                    }

                    var batch = await query
                        .OrderBy(entity => entity.NormalizedTenantId)
                        .Take(MoveOfferPruneBatchSize)
                        .ToListAsync(cancellationToken);

                    // The cursor advances past the batch even when its delete loses a race, so it is kept before the
                    // save.
                    last = batch.Count == 0 ? null : batch[^1].NormalizedTenantId;

                    // The expiry is compared after the read because the directory's model runs on SQLite in its
                    // tests, whose provider cannot compare DateTimeOffset in SQL. The comparison matches the expiry
                    // check of a move, which refuses an offer at or after its expiry.
                    var now = TimeProvider.GetUtcNow();
                    var expired = batch.Where(entity => entity.ExpiresWhen <= now).ToList();
                    dbContext.TenantMoveOffers.RemoveRange(expired);

                    await dbContext.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);

                    return (batch.Count, expired.Count, last);
                },
                cancellationToken
            );
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another delete removed an offer of this batch first, which is progress, so read the next batch.
            return (MoveOfferPruneBatchSize, 0, last);
        }
    }

    /// <inheritdoc />
    // See ADR-1537.
    async ValueTask<DirectoryPage<RetiredTenantId>> ITenantDirectory.ListRetiredTenantIdsAsync(
        string? continuation,
        int limit,
        CancellationToken cancellationToken
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext
            .Tenants.AsNoTracking()
            .Where(entity => entity.State == TenantRecord.StateRetired);
        if (continuation is not null)
        {
            var normalizedContinuation = Normalize(continuation);
            query = query.Where(entity =>
                entity.NormalizedTenantId.CompareTo(normalizedContinuation) > 0
            );
        }

        var rows = await query
            .OrderBy(entity => entity.NormalizedTenantId)
            .Select(entity => new
            {
                entity.TenantId,
                entity.NormalizedTenantId,
                entity.ModifiedWhen,
            })
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > limit;
        var count = hasMore ? limit : rows.Count;
        var normalizedTenantIds = new List<string>(count);
        for (var index = 0; index < count; index++)
        {
            normalizedTenantIds.Add(rows[index].NormalizedTenantId);
        }

        var retiredIssuers = await dbContext
            .RetiredIssuers.AsNoTracking()
            .Where(entity => normalizedTenantIds.Contains(entity.NormalizedTenantId))
            .OrderBy(entity => entity.NormalizedIssuer)
            .Select(entity => new { entity.NormalizedTenantId, entity.Issuer })
            .ToListAsync(cancellationToken);

        var retiredIssuersByTenant = new Dictionary<string, List<string>>(
            count,
            StringComparer.Ordinal
        );
        foreach (var retiredIssuer in retiredIssuers)
        {
            if (
                !retiredIssuersByTenant.TryGetValue(
                    retiredIssuer.NormalizedTenantId,
                    out var issuers
                )
            )
            {
                issuers = [];
                retiredIssuersByTenant.Add(retiredIssuer.NormalizedTenantId, issuers);
            }

            issuers.Add(retiredIssuer.Issuer);
        }

        var items = new List<RetiredTenantId>(count);
        for (var index = 0; index < count; index++)
        {
            var row = rows[index];
            if (!retiredIssuersByTenant.TryGetValue(row.NormalizedTenantId, out var issuers))
            {
                issuers = [];
            }

            var item = new RetiredTenantId
            {
                TenantId = row.TenantId,
                RetiredWhen = row.ModifiedWhen,
                RetiredIssuers = issuers,
            };
            items.Add(item);
        }

        var next = hasMore ? rows[count - 1].NormalizedTenantId : null;
        return new DirectoryPage<RetiredTenantId> { Items = items, Continuation = next };
    }

    /// <summary>
    /// Finds whether an issuer is retired by a tenant other than the specified one. Relying parties that trusted a
    /// retired issuer would accept another tenant's tokens under it, so only the tenant that gave it up can take it
    /// back.
    /// </summary>
    /// <param name="dbContext">The <see cref="DirectoryDbContext"/> to read from.</param>
    /// <param name="tenantId">The identifier of the tenant that would hold the issuer.</param>
    /// <param name="issuer">The issuer that the tenant would hold.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>The conflict detail when another tenant retired the issuer; otherwise, <c>null</c>.</returns>
    private static async ValueTask<string?> FindRetiredIssuerConflictAsync(
        DirectoryDbContext dbContext,
        string tenantId,
        string issuer,
        CancellationToken cancellationToken
    )
    {
        var normalizedIssuer = Normalize(issuer);
        var formerHolder = await GetRetiredIssuerHolderCoreAsync(
            dbContext,
            normalizedIssuer,
            cancellationToken
        );
        return
            formerHolder is not null
            && !string.Equals(formerHolder, tenantId, StringComparison.OrdinalIgnoreCase)
            ? $"The issuer '{issuer}' belonged to another tenant and is never reissued."
            : null;
    }

    /// <summary>
    /// Gets the tenant that retired an issuer.
    /// </summary>
    /// <param name="dbContext">The <see cref="DirectoryDbContext"/> to read from.</param>
    /// <param name="normalizedIssuer">The normalized issuer to look up.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>
    /// The identifier of the tenant that retired the issuer, or <c>null</c> when no tenant retired it.
    /// </returns>
    private static async ValueTask<string?> GetRetiredIssuerHolderCoreAsync(
        DirectoryDbContext dbContext,
        string normalizedIssuer,
        CancellationToken cancellationToken
    )
    {
        return await dbContext
            .RetiredIssuers.AsNoTracking()
            .Where(entity => entity.NormalizedIssuer == normalizedIssuer)
            .Select(entity => entity.TenantId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Records that a tenant gave up an issuer, unless it is already retired, so the first tenant to retire an issuer
    /// stays its holder.
    /// </summary>
    /// <param name="dbContext">The <see cref="DirectoryDbContext"/> to write to.</param>
    /// <param name="tenantId">The identifier of the tenant that gave up the issuer.</param>
    /// <param name="issuer">The issuer that the tenant gave up.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    private async ValueTask AddRetiredIssuerAsync(
        DirectoryDbContext dbContext,
        string tenantId,
        string issuer,
        CancellationToken cancellationToken
    )
    {
        var normalizedIssuer = Normalize(issuer);
        if (
            await dbContext.RetiredIssuers.AnyAsync(
                entity => entity.NormalizedIssuer == normalizedIssuer,
                cancellationToken
            )
        )
        {
            return;
        }

        var retiredIssuer = new RetiredIssuerRecord
        {
            Id = KeyGenerator.CreateKey(),
            Issuer = issuer,
            NormalizedIssuer = normalizedIssuer,
            TenantId = tenantId,
            NormalizedTenantId = Normalize(tenantId),
        };
        dbContext.RetiredIssuers.Add(retiredIssuer);
    }

    /// <summary>
    /// Finds a team of the lineage of the specified team that already holds the most tenants its limit allows. A team's
    /// limit is the lesser of the platform document's <c>max_tenants</c> setting and the team document's own, and it
    /// bounds the reserved and placed tenants of the team and of every team beneath it. The lineage is walked through
    /// the parent identifiers of the team documents, deepest team first.
    /// </summary>
    /// <param name="dbContext">The <see cref="DirectoryDbContext"/> to read from.</param>
    /// <param name="teamId">The identifier of the team that would hold the new tenant.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>
    /// The conflict detail when the team has no record, a team of the lineage is full or a <c>max_tenants</c> setting
    /// cannot be read; otherwise, <c>null</c>. A team above the first whose record is missing ends the walk.
    /// </returns>
    // See ADR-1411.
    // See ADR-1426.
    private async ValueTask<string?> FindTeamAtLimitAsync(
        DirectoryDbContext dbContext,
        string teamId,
        CancellationToken cancellationToken
    )
    {
        var platformJson = await dbContext
            .Platforms.AsNoTracking()
            .Select(entity => entity.DocumentJson)
            .SingleOrDefaultAsync(cancellationToken);
        if (
            !TryReadMaxTenants<PlatformDocument>(
                platformJson,
                document => document.Settings,
                out var platformLimit
            )
        )
        {
            return "The platform has a max_tenants setting the directory cannot read.";
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        string? nextTeamId = Normalize(teamId);
        var isNamedTeam = true;
        while (nextTeamId is not null && visited.Add(nextTeamId))
        {
            var currentTeamId = nextTeamId;
            var team = await dbContext
                .Teams.AsNoTracking()
                .Where(entity => entity.NormalizedTeamId == currentTeamId)
                .Select(entity => new
                {
                    entity.TeamId,
                    entity.NormalizedParentTeamId,
                    entity.NormalizedPath,
                    entity.DocumentJson,
                })
                .SingleOrDefaultAsync(cancellationToken);
            if (team is null)
            {
                // A team's row exists from its own reservation until it is released, so a named team without a row
                // is not known to the directory and its limits cannot be read.
                return isNamedTeam ? $"The team '{teamId}' has no record." : null;
            }

            isNamedTeam = false;
            nextTeamId = team.NormalizedParentTeamId;

            if (
                !TryReadMaxTenants<TeamDocument>(
                    team.DocumentJson,
                    document => document.Settings,
                    out var ownLimit
                )
            )
            {
                return $"The team '{team.TeamId}' has a max_tenants setting the directory cannot read.";
            }

            var effectiveLimit = TenantLimitRules.GetEffectiveLimit(platformLimit, ownLimit);
            if (effectiveLimit is not { } maxTenants)
            {
                continue;
            }

            var teamPath = team.NormalizedPath;
            var count = await dbContext
                .Tenants.Where(tenant =>
                    tenant.State != TenantRecord.StateRetired
                    && dbContext.Teams.Any(subtreeTeam =>
                        subtreeTeam.NormalizedTeamId == tenant.NormalizedTeamId
                        && subtreeTeam.NormalizedPath.StartsWith(teamPath)
                    )
                )
                .LongCountAsync(cancellationToken);
            if (count >= maxTenants)
            {
                return $"The team '{team.TeamId}' holds its maximum of {maxTenants} tenants.";
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the normalized team path of a team: the path of its parent followed by the team's own normalized identifier
    /// and <c>/</c>. A team with no parent is a top-level team. A team whose parent the directory does not hold is
    /// placed top-level until its parent is published, which re-paths it and its subtree beneath the parent.
    /// </summary>
    // See ADR-1426.
    private static async ValueTask<string> GetTeamPathAsync(
        DirectoryDbContext dbContext,
        string normalizedTeamId,
        string? normalizedParentTeamId,
        CancellationToken cancellationToken
    )
    {
        var parentPath = normalizedParentTeamId is null
            ? null
            : await dbContext
                .Teams.AsNoTracking()
                .Where(entity => entity.NormalizedTeamId == normalizedParentTeamId)
                .Select(entity => entity.NormalizedPath)
                .SingleOrDefaultAsync(cancellationToken);

        return $"{parentPath ?? "/"}{normalizedTeamId}/";
    }

    /// <summary>
    /// Re-paths the published children of a team that were placed top-level because the directory did not hold the team
    /// when they were published, and the subtrees beneath those children, so each path lies beneath the team's path.
    /// Every new path is computed first, and none is assigned when one would be deeper than the directory stores.
    /// </summary>
    /// <param name="dbContext">The <see cref="DirectoryDbContext"/> that tracks the changes.</param>
    /// <param name="normalizedTeamId">The normalized identifier of the team that is published.</param>
    /// <param name="teamPath">The normalized path of the team that is published.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>
    /// The identifier of a team that the re-pathing would nest deeper than the directory stores, or <c>null</c> when
    /// every orphaned child and its subtree is re-pathed.
    /// </returns>
    // See ADR-1426.
    private static async ValueTask<string?> RepathOrphanedChildrenAsync(
        DirectoryDbContext dbContext,
        string normalizedTeamId,
        string teamPath,
        CancellationToken cancellationToken
    )
    {
        // A child published before its parent is re-pathed when the parent is published.
        var children = await dbContext
            .Teams.Where(entity =>
                entity.NormalizedParentTeamId == normalizedTeamId
                && entity.NormalizedPath != teamPath + entity.NormalizedTeamId + "/"
            )
            .ToListAsync(cancellationToken);

        var repaths = new List<(TeamRecord Team, string NormalizedPath)>();
        foreach (var child in children)
        {
            var oldPrefix = child.NormalizedPath;
            var newPrefix = $"{teamPath}{child.NormalizedTeamId}/";

            // The parent lies in the child's subtree, so the lineage is a cycle that has no path beneath the parent.
            if (teamPath.StartsWith(oldPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var subtree = await dbContext
                .Teams.Where(entity => entity.NormalizedPath.StartsWith(oldPrefix))
                .ToListAsync(cancellationToken);
            foreach (var subtreeTeam in subtree)
            {
                var newPath = newPrefix + subtreeTeam.NormalizedPath[oldPrefix.Length..];
                if (GetTeamDepth(newPath) > DirectoryLimits.MaxTeamDepth)
                {
                    return subtreeTeam.TeamId;
                }

                repaths.Add((subtreeTeam, newPath));
            }
        }

        foreach (var (repathedTeam, newPath) in repaths)
        {
            repathedTeam.NormalizedPath = newPath;
        }

        return null;
    }

    /// <summary>
    /// Lists every published team beneath a team again after the team's own change, in path order with each parent
    /// before its children, so a team's change always follows the latest change of each of its ancestors: each gets a
    /// change with the next sequence that carries its document unchanged, its previous change is deleted, and its row
    /// takes the new sequence.
    /// </summary>
    /// <param name="dbContext">The <see cref="DirectoryDbContext"/> that tracks the changes.</param>
    /// <param name="teamPath">The normalized path of the team that is published.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    // See ADR-1411.
    private static async ValueTask ResequenceDescendantsAsync(
        DirectoryDbContext dbContext,
        string teamPath,
        CancellationToken cancellationToken
    )
    {
        var descendants = await dbContext
            .Teams.Where(entity =>
                entity.State == TeamRecord.StatePublished
                && entity.NormalizedPath != teamPath
                && entity.NormalizedPath.StartsWith(teamPath)
            )
            .ToListAsync(cancellationToken);
        if (descendants.Count == 0)
        {
            return;
        }

        var previousSequences = descendants.ConvertAll(team => team.Sequence);
        await dbContext
            .Changes.Where(entity => previousSequences.Contains(entity.Sequence))
            .ExecuteDeleteAsync(cancellationToken);

        // A path is a prefix of its descendants' paths, so each parent sorts before its children.
        foreach (
            var descendant in descendants.OrderBy(
                team => team.NormalizedPath,
                StringComparer.Ordinal
            )
        )
        {
            var change = new DirectoryChangeRecord
            {
                Sequence = await NextSequenceAsync(dbContext, cancellationToken),
                TeamId = descendant.TeamId,
                DocumentJson = descendant.DocumentJson,
            };
            dbContext.Changes.Add(change);
            descendant.Sequence = change.Sequence;
        }
    }

    /// <summary>
    /// Counts the teams of a normalized team path, so <c>/a/b/</c> holds two.
    /// </summary>
    /// <param name="normalizedPath">The normalized path of a team.</param>
    /// <returns>The number of teams on the path.</returns>
    private static int GetTeamDepth(string normalizedPath) =>
        normalizedPath.AsSpan().Count('/') - 1;

    /// <summary>
    /// Describes why the directory refuses a team that would be nested too deep.
    /// </summary>
    /// <param name="teamId">The identifier of the team that would be nested too deep.</param>
    /// <returns>The reason for the caller.</returns>
    private static string GetTeamTooDeepDetail(string teamId) =>
        $"The team '{teamId}' cannot be nested deeper than {DirectoryLimits.MaxTeamDepth} levels.";

    /// <summary>
    /// Reads the <c>max_tenants</c> setting of a platform or team document.
    /// </summary>
    /// <param name="documentJson">The stored envelope of the document, or <c>null</c> when none is stored.</param>
    /// <param name="getSettings">Gets the settings object of the deserialized document.</param>
    /// <param name="maxTenants">The limit, or <c>null</c> when the document has no <c>max_tenants</c> setting.</param>
    /// <returns>
    /// <c>true</c> when no document is stored, or its settings are a JSON object whose setting is absent or a
    /// non-negative integer; otherwise, <c>false</c> because the document, its settings or the setting cannot be read.
    /// </returns>
    private bool TryReadMaxTenants<TDocument>(
        string? documentJson,
        Func<TDocument, JsonElement> getSettings,
        out int? maxTenants
    )
    {
        maxTenants = null;
        if (documentJson is null)
        {
            return true;
        }

        try
        {
            var envelope = JsonElement.Parse(documentJson);
            var document = PayloadSerializer.Deserialize<TDocument>(envelope, JsonOptions);
            var settings = getSettings(document);

            return TenantLimitRules.TryReadMaxTenants(settings, out maxTenants);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    #endregion

    #region IDirectoryTenantWriter

    /// <inheritdoc />
    async ValueTask<DirectoryTenantWriteResult> IDirectoryTenantWriter.ReleaseAsync(
        string tenantId,
        string callerCell,
        CancellationToken cancellationToken
    ) => await ReleaseCoreAsync(tenantId, callerCell, cancellationToken);

    /// <inheritdoc />
    async ValueTask<DirectoryTenantWriteResult> IDirectoryTenantWriter.RetireAsync(
        TenantRetirement retirement,
        string callerCell,
        CancellationToken cancellationToken
    ) => await RetireCoreAsync(retirement, callerCell, cancellationToken);

    /// <inheritdoc />
    async ValueTask<DirectoryTenantWriteResult> IDirectoryTenantWriter.ChangeIssuerAsync(
        TenantIssuerChange change,
        string callerCell,
        CancellationToken cancellationToken
    ) => await ChangeIssuerCoreAsync(change, callerCell, cancellationToken);

    #endregion

    #region IDirectoryTeamWriter

    /// <inheritdoc />
    async ValueTask<DirectoryTeamWriteResult> IDirectoryTeamWriter.PublishAsync(
        TeamDocument document,
        CancellationToken cancellationToken
    ) => await PublishTeamCoreAsync(document, cancellationToken);

    #endregion

    #region ITeamDirectory

    /// <inheritdoc />
    async ValueTask<ReservationResult> ITeamDirectory.ReserveAsync(
        string teamId,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var normalizedTeamId = Normalize(teamId);
                var existingState = await dbContext
                    .Teams.AsNoTracking()
                    .Where(entity => entity.NormalizedTeamId == normalizedTeamId)
                    .Select(entity => entity.State)
                    .SingleOrDefaultAsync(cancellationToken);
                if (existingState == TeamRecord.StateRetired)
                {
                    return ReservationResult.Conflict(
                        $"The team identifier '{teamId}' belonged to a deleted team and is never reissued."
                    );
                }

                if (existingState == TeamRecord.StateReserved)
                {
                    // Only the control-plane cell reserves a team, so a reservation that no publish has consumed
                    // is the caller's own, which a reservation that runs again after its commit's acknowledgement
                    // is lost finds.
                    return ReservationResult.Reserved();
                }

                if (existingState is not null)
                {
                    return ReservationResult.Conflict(
                        $"Another team already has the identifier '{teamId}'."
                    );
                }

                var reservedTeam = new TeamRecord
                {
                    Id = KeyGenerator.CreateKey(),
                    TeamId = teamId,
                    NormalizedTeamId = normalizedTeamId,
                    NormalizedPath = await GetTeamPathAsync(
                        dbContext,
                        normalizedTeamId,
                        null,
                        cancellationToken
                    ),
                    State = TeamRecord.StateReserved,
                };
                dbContext.Teams.Add(reservedTeam);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return ReservationResult.Reserved();
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">
    /// The document is refused because a team would be nested deeper than the directory stores.
    /// </exception>
    async ValueTask ITeamDirectory.PublishAsync(
        TeamDocument document,
        CancellationToken cancellationToken
    )
    {
        var result = await PublishTeamCoreAsync(document, cancellationToken);
        if (!result.IsDone)
        {
            throw new InvalidOperationException(result.Detail);
        }
    }

    /// <summary>
    /// Publishes a team document in a serializable transaction. A retired identifier has nothing to publish, and a
    /// document whose team, or a team beneath it, would be nested deeper than the directory stores is refused before
    /// the transaction commits, so nothing is stored.
    /// </summary>
    /// <param name="document">The <see cref="TeamDocument"/> to publish.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>A refused result naming the team that would be too deep; otherwise, a done result.</returns>
    // See ADR-1426.
    private async ValueTask<DirectoryTeamWriteResult> PublishTeamCoreAsync(
        TeamDocument document,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async token =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    token
                );

                var normalizedTeamId = Normalize(document.TeamId);
                var team = await dbContext.Teams.SingleOrDefaultAsync(
                    entity => entity.NormalizedTeamId == normalizedTeamId,
                    token
                );
                if (team is { State: TeamRecord.StateRetired })
                {
                    // A retired identifier is never reissued, so a document cannot bring it back.
                    return DirectoryTeamWriteResult.Done();
                }

                var normalizedParentTeamId = document.ParentTeamId is { } parentTeamId
                    ? Normalize(parentTeamId)
                    : null;

                // A published team keeps its path; publishing its parent re-paths it when it was placed before
                // its parent.
                var teamPath = team is { State: TeamRecord.StatePublished }
                    ? team.NormalizedPath
                    : await GetTeamPathAsync(
                        dbContext,
                        normalizedTeamId,
                        normalizedParentTeamId,
                        token
                    );

                // A path deeper than the directory stores is refused before anything is written.
                if (GetTeamDepth(teamPath) > DirectoryLimits.MaxTeamDepth)
                {
                    var tooDeepDetail = GetTeamTooDeepDetail(document.TeamId);
                    return DirectoryTeamWriteResult.Refused(tooDeepDetail);
                }

                // The directory assigns the sequence, so the stored document carries none: it is read back from the
                // record.
                var documentJson = PayloadSerializer
                    .Serialize(document with { Sequence = 0 }, JsonOptions)
                    .GetRawText();
                var change = new DirectoryChangeRecord
                {
                    Sequence = await NextSequenceAsync(dbContext, token),
                    TeamId = document.TeamId,
                    DocumentJson = documentJson,
                };

                // A change carries the team's whole document, so the feed keeps only the team's latest change,
                // whose sequence the team row holds.
                if (team is { Sequence: > 0 })
                {
                    var previousSequence = team.Sequence;
                    await dbContext
                        .Changes.Where(entity => entity.Sequence == previousSequence)
                        .ExecuteDeleteAsync(token);
                }
                dbContext.Changes.Add(change);
                await dbContext.SaveChangesAsync(token);

                if (team is null)
                {
                    team = new TeamRecord
                    {
                        Id = KeyGenerator.CreateKey(),
                        TeamId = document.TeamId,
                        NormalizedTeamId = normalizedTeamId,
                        NormalizedPath = teamPath,
                        State = TeamRecord.StatePublished,
                    };
                    dbContext.Teams.Add(team);
                }

                team.State = TeamRecord.StatePublished;
                team.NormalizedParentTeamId = normalizedParentTeamId;
                team.NormalizedPath = teamPath;
                team.DocumentJson = documentJson;
                team.Sequence = change.Sequence;

                var tooDeepTeamId = await RepathOrphanedChildrenAsync(
                    dbContext,
                    normalizedTeamId,
                    teamPath,
                    token
                );
                if (tooDeepTeamId is not null)
                {
                    // Returning before the commit rolls the transaction back, so the change record, the sequence
                    // and the team row are discarded, and no child is re-pathed.
                    var tooDeepChildDetail = GetTeamTooDeepDetail(tooDeepTeamId);
                    return DirectoryTeamWriteResult.Refused(tooDeepChildDetail);
                }

                // The re-pathed rows are saved before the subtree query reads their new paths.
                await dbContext.SaveChangesAsync(token);
                await ResequenceDescendantsAsync(dbContext, teamPath, token);

                await dbContext.SaveChangesAsync(token);
                await transaction.CommitAsync(token);

                return DirectoryTeamWriteResult.Done();
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask ITeamDirectory.ReleaseAsync(string teamId, CancellationToken cancellationToken)
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var normalizedTeamId = Normalize(teamId);
        var team = await dbContext.Teams.SingleOrDefaultAsync(
            entity =>
                entity.NormalizedTeamId == normalizedTeamId
                && entity.State == TeamRecord.StateReserved,
            cancellationToken
        );
        if (team is null)
        {
            return;
        }

        dbContext.Teams.Remove(team);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    async ValueTask ITeamDirectory.RetireAsync(string teamId, CancellationToken cancellationToken)
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(
            async token =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    token
                );

                var normalizedTeamId = Normalize(teamId);
                var team = await dbContext.Teams.SingleOrDefaultAsync(
                    entity => entity.NormalizedTeamId == normalizedTeamId,
                    token
                );
                if (team is { State: TeamRecord.StateRetired })
                {
                    return;
                }

                var change = new DirectoryChangeRecord
                {
                    Sequence = await NextSequenceAsync(dbContext, token),
                    TeamId = teamId,
                    DocumentJson = null,
                };

                // The retire is the team's last state, so the feed keeps only it in place of the team's latest
                // change, whose sequence the team row holds.
                if (team is { Sequence: > 0 })
                {
                    var previousSequence = team.Sequence;
                    await dbContext
                        .Changes.Where(entity => entity.Sequence == previousSequence)
                        .ExecuteDeleteAsync(token);
                }
                dbContext.Changes.Add(change);
                await dbContext.SaveChangesAsync(token);

                // The team's authority document ends with the team.
                await RetireTeamAuthorityAsync(dbContext, normalizedTeamId, token);

                if (team is null)
                {
                    team = new TeamRecord
                    {
                        Id = KeyGenerator.CreateKey(),
                        TeamId = teamId,
                        NormalizedTeamId = normalizedTeamId,
                        NormalizedPath = await GetTeamPathAsync(
                            dbContext,
                            normalizedTeamId,
                            null,
                            token
                        ),
                        State = TeamRecord.StateRetired,
                    };
                    dbContext.Teams.Add(team);
                }

                team.State = TeamRecord.StateRetired;
                team.RetiredWhen = TimeProvider.GetUtcNow();
                team.DocumentJson = null;
                team.Sequence = change.Sequence;

                await dbContext.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask<bool> ITeamDirectory.IsTeamIdRetiredAsync(
        string teamId,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var normalizedTeamId = Normalize(teamId);
        return await dbContext.Teams.AnyAsync(
            entity =>
                entity.NormalizedTeamId == normalizedTeamId
                && entity.State == TeamRecord.StateRetired,
            cancellationToken
        );
    }

    /// <inheritdoc />
    // See ADR-1537.
    async ValueTask<DirectoryPage<RetiredTeamId>> ITeamDirectory.ListRetiredTeamIdsAsync(
        string? continuation,
        int limit,
        CancellationToken cancellationToken
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext
            .Teams.AsNoTracking()
            .Where(entity => entity.State == TeamRecord.StateRetired);
        if (continuation is not null)
        {
            var normalizedContinuation = Normalize(continuation);
            query = query.Where(entity =>
                entity.NormalizedTeamId.CompareTo(normalizedContinuation) > 0
            );
        }

        var rows = await query
            .OrderBy(entity => entity.NormalizedTeamId)
            .Select(entity => new
            {
                entity.TeamId,
                entity.NormalizedTeamId,
                entity.RetiredWhen,
            })
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > limit;
        var count = hasMore ? limit : rows.Count;
        var items = new List<RetiredTeamId>(count);
        for (var index = 0; index < count; index++)
        {
            var row = rows[index];
            var item = new RetiredTeamId
            {
                TeamId = row.TeamId,
                RetiredWhen = row.RetiredWhen.GetValueOrDefault(),
            };
            items.Add(item);
        }

        var next = hasMore ? rows[count - 1].NormalizedTeamId : null;
        return new DirectoryPage<RetiredTeamId> { Items = items, Continuation = next };
    }

    /// <inheritdoc />
    /// <exception cref="JsonException">
    /// The stored team document is not the schema-versioned envelope of a team document.
    /// </exception>
    async ValueTask<TeamDocument?> ITeamDirectory.GetOrDefaultAsync(
        string teamId,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var normalizedTeamId = Normalize(teamId);
        var team = await dbContext
            .Teams.AsNoTracking()
            .Where(entity =>
                entity.NormalizedTeamId == normalizedTeamId
                && entity.State == TeamRecord.StatePublished
            )
            .Select(entity => new { entity.DocumentJson, entity.Sequence })
            .SingleOrDefaultAsync(cancellationToken);
        if (team?.DocumentJson is not { } documentJson)
        {
            return null;
        }

        var documentElement = JsonElement.Parse(documentJson);
        var document = PayloadSerializer.Deserialize<TeamDocument>(documentElement, JsonOptions);
        return document with { Sequence = team.Sequence };
    }

    /// <inheritdoc />
    /// <exception cref="JsonException">
    /// A stored change is not the schema-versioned envelope of its document.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A stored change carries a replicated document without its key or revision.
    /// </exception>
    async ValueTask<IReadOnlyList<DirectoryChange>> ITeamDirectory.ListChangesAsync(
        long after,
        int limit,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var take = Math.Max(limit, 0);
        var records = await dbContext
            .Changes.AsNoTracking()
            .Where(entity => entity.Sequence > after)
            .OrderBy(entity => entity.Sequence)
            .Take(take)
            .ToListAsync(cancellationToken);

        var changes = new List<DirectoryChange>(records.Count);
        long pageBytes = 0;
        foreach (var record in records)
        {
            var documentBytes = record.DocumentJson is null
                ? 0
                : SecureEncoding.UTF8.GetByteCount(record.DocumentJson);
            if (changes.Count > 0 && pageBytes + documentBytes > DirectoryLimits.MaxChangePageBytes)
            {
                break;
            }

            pageBytes += documentBytes;

            if (record.DocumentKind is not null)
            {
                if (
                    record
                    is not {
                        DocumentKind: { } documentKind,
                        DocumentKey: { } documentKey,
                        Revision: { } revision,
                    }
                )
                {
                    throw new InvalidOperationException(
                        $"The change {record.Sequence} carries a replicated document without its key or revision."
                    );
                }

                var replicatedDocument = new ReplicatedDocument
                {
                    Kind = documentKind,
                    Key = documentKey,
                    Revision = revision,
                    Content = ParseReplicatedContent(record.DocumentJson),
                };
                var replicatedChange = new DirectoryChange
                {
                    Sequence = record.Sequence,
                    Replicated = replicatedDocument,
                };
                changes.Add(replicatedChange);
                continue;
            }

            if (record.TeamId is null)
            {
                var platformChange = new DirectoryChange
                {
                    Sequence = record.Sequence,
                    Platform = ReadPlatformDocument(record.DocumentJson, record.Sequence),
                };
                changes.Add(platformChange);
                continue;
            }

            TeamDocument? document = null;
            if (record.DocumentJson is not null)
            {
                var documentElement = JsonElement.Parse(record.DocumentJson);
                document = PayloadSerializer.Deserialize<TeamDocument>(
                    documentElement,
                    JsonOptions
                );
            }

            var teamChange = new DirectoryChange
            {
                Sequence = record.Sequence,
                TeamId = record.TeamId,
                Document = document is null ? null : document with { Sequence = record.Sequence },
            };
            changes.Add(teamChange);
        }

        return changes;
    }

    #endregion

    #region ICellDirectory

    /// <inheritdoc />
    async ValueTask ICellDirectory.ReportAsync(
        CellDescriptor descriptor,
        CancellationToken cancellationToken
    )
    {
        var reportedUrl =
            descriptor.ManagementUrl
            ?? throw new ArgumentException(
                "A cell's report carries its management URL.",
                nameof(descriptor)
            );
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var cell = await dbContext.Cells.SingleOrDefaultAsync(
                    entity => entity.Name == descriptor.Name,
                    cancellationToken
                );

                // A cell reports only what the control-plane cell registered, under the region and kind it
                // registered, and a retired cell reports nothing.
                if (cell is null || cell.ClientJwksJson is null)
                {
                    throw new CellDirectoryConflictException(
                        $"The cell '{descriptor.Name}' is not registered."
                    );
                }

                if (cell.IsRetired)
                {
                    throw new CellDirectoryConflictException(
                        $"The cell '{descriptor.Name}' is retired."
                    );
                }

                ThrowIfRegionOrKindDiffers(cell, descriptor.Region, descriptor.Kind);

                // No two cells report one management URL: a caller's DPoP proof is bound to the URL it names.
                var normalizedUrl = NormalizeManagementUrl(reportedUrl);
                var conflicting = await dbContext
                    .Cells.AsNoTracking()
                    .Where(entity =>
                        entity.NormalizedManagementUrl == normalizedUrl
                        && entity.Name != descriptor.Name
                    )
                    .Select(entity => new { entity.Name })
                    .FirstOrDefaultAsync(cancellationToken);
                if (conflicting is not null)
                {
                    throw new CellDirectoryConflictException(
                        $"The management URL is already reported by the cell '{conflicting.Name}'."
                    );
                }

                // Whether a cell is the control-plane cell is the directory's own fact, never the cell's report.
                cell.ManagementUrl = reportedUrl;
                cell.NormalizedManagementUrl = normalizedUrl;

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask ICellDirectory.RegisterAsync(
        CellRegistration registration,
        CancellationToken cancellationToken
    )
    {
        var name = registration.Name;
        ThrowIfControlPlaneCell(name, "registered");
        var jwksJson = registration.Jwks.GetRawText();

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var cell = await dbContext.Cells.SingleOrDefaultAsync(
                    entity => entity.Name == name,
                    cancellationToken
                );
                if (cell is null)
                {
                    var newCell = new CellRecord
                    {
                        Name = name,
                        Region = registration.Region,
                        Kind = registration.Kind,
                        ClientJwksJson = jwksJson,
                    };
                    dbContext.Cells.Add(newCell);
                }
                else
                {
                    if (cell.IsRetired)
                    {
                        throw new CellDirectoryConflictException(
                            $"The cell '{name}' is retired, and a retired name is never reissued."
                        );
                    }

                    ThrowIfRegionOrKindDiffers(cell, registration.Region, registration.Kind);

                    cell.ClientJwksJson = jwksJson;
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask ICellDirectory.RetireAsync(string name, CancellationToken cancellationToken)
    {
        ThrowIfControlPlaneCell(name, "retired");

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(
            async _ =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken
                );

                var cell = await dbContext.Cells.SingleOrDefaultAsync(
                    entity => entity.Name == name,
                    cancellationToken
                );
                if (cell is null)
                {
                    throw new CellDirectoryConflictException(
                        $"The cell '{name}' is not registered."
                    );
                }

                if (cell.IsRetired)
                {
                    return;
                }

                var isHoldingTenants = await dbContext.Tenants.AnyAsync(
                    entity => entity.Cell == name && entity.State != TenantRecord.StateRetired,
                    cancellationToken
                );
                if (isHoldingTenants)
                {
                    throw new CellDirectoryConflictException(
                        $"The cell '{name}' holds tenants, so it cannot be retired."
                    );
                }

                cell.IsRetired = true;
                cell.ClientJwksJson = null;
                cell.ManagementUrl = null;
                cell.NormalizedManagementUrl = null;

                // A retired cell takes no tenant, so every offer to it is withdrawn.
                await dbContext
                    .TenantMoveOffers.Where(entity => entity.ToCell == name)
                    .ExecuteDeleteAsync(cancellationToken);

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    async ValueTask<JsonElement?> ICellClientKeyStore.GetCellClientKeysAsync(
        string name,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var jwksJson = await dbContext
            .Cells.AsNoTracking()
            .Where(entity => entity.Name == name && !entity.IsRetired)
            .Select(entity => entity.ClientJwksJson)
            .SingleOrDefaultAsync(cancellationToken);
        return jwksJson is null ? null : JsonElement.Parse(jwksJson);
    }

    /// <summary>
    /// Refuses a registration or retirement of the control-plane cell, which the directory holds from its own
    /// configuration.
    /// </summary>
    /// <param name="name">The name of the cell.</param>
    /// <param name="action">The word that completes "the control-plane cell is never ...".</param>
    /// <exception cref="CellDirectoryConflictException">The name is the control-plane cell's.</exception>
    private void ThrowIfControlPlaneCell(string name, string action)
    {
        var controlPlaneCell = ServerOptions.Value.ControlPlane.Cell;
        if (string.Equals(name, controlPlaneCell, StringComparison.Ordinal))
        {
            throw new CellDirectoryConflictException(
                $"The cell '{name}' is the control-plane cell, which is never {action}."
            );
        }
    }

    /// <inheritdoc />
    async ValueTask<IReadOnlyList<CellDescriptor>> ICellDirectory.ListAsync(
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var records = await dbContext
            .Cells.AsNoTracking()
            .OrderBy(entity => entity.Name)
            .ToListAsync(cancellationToken);
        return [.. records.Select(ToDescriptor)];
    }

    /// <inheritdoc />
    async ValueTask<CellDescriptor?> ICellDirectory.GetOrDefaultAsync(
        string name,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var record = await dbContext
            .Cells.AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.Name == name, cancellationToken);
        return record is null ? null : ToDescriptor(record);
    }

    /// <inheritdoc />
    async ValueTask<CellFeedPosition?> ICellDirectory.GetFeedPositionOrDefaultAsync(
        string name,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var cell = await dbContext
            .Cells.AsNoTracking()
            .Where(entity => entity.Name == name)
            .Select(entity => new { entity.FeedSequence, entity.FeedReadWhen })
            .SingleOrDefaultAsync(cancellationToken);
        if (cell is null)
            return null;

        var latestSequence = await dbContext
            .Sequences.AsNoTracking()
            .Where(entity => entity.Id == DirectorySequenceRecord.SingletonId)
            .Select(entity => entity.LastSequence)
            .SingleOrDefaultAsync(cancellationToken);
        return new CellFeedPosition
        {
            Sequence = cell.FeedSequence,
            ReadWhen = cell.FeedReadWhen,
            LatestSequence = latestSequence,
        };
    }

    /// <summary>
    /// Projects a stored cell record into the descriptor that the directory publishes.
    /// </summary>
    /// <param name="record">The <see cref="CellRecord"/> to project.</param>
    /// <returns>The <see cref="CellDescriptor"/> of the cell that <paramref name="record"/> stores.</returns>
    private static CellDescriptor ToDescriptor(CellRecord record) =>
        new()
        {
            Name = record.Name,
            Region = record.Region,
            Kind = record.Kind,
            ManagementUrl = record.ManagementUrl,
            IsControlPlane = record.IsControlPlane,
            IsRegistered = record.ClientJwksJson is not null,
            IsRetired = record.IsRetired,
        };

    #endregion

    #region IPlatformDirectory

    /// <inheritdoc />
    async ValueTask IPlatformDirectory.PublishAsync(
        PlatformDocument document,
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(
            async token =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    token
                );

                // The directory assigns the sequence, so the stored document carries none: it is read back from the
                // record.
                var documentJson = PayloadSerializer
                    .Serialize(document with { Sequence = 0 }, JsonOptions)
                    .GetRawText();
                var change = new DirectoryChangeRecord
                {
                    Sequence = await NextSequenceAsync(dbContext, token),
                    TeamId = null,
                    DocumentJson = documentJson,
                };

                // A change carries the platform's whole document, so the feed keeps only the platform's latest
                // change.
                await dbContext
                    .Changes.Where(entity => entity.TeamId == null && entity.DocumentKind == null)
                    .ExecuteDeleteAsync(token);
                dbContext.Changes.Add(change);
                await dbContext.SaveChangesAsync(token);

                var platform = await dbContext.Platforms.SingleOrDefaultAsync(
                    entity => entity.Id == PlatformRecord.SingletonId,
                    token
                );
                if (platform is null)
                {
                    var newPlatform = new PlatformRecord
                    {
                        DocumentJson = documentJson,
                        Sequence = change.Sequence,
                    };
                    dbContext.Platforms.Add(newPlatform);
                }
                else
                {
                    platform.DocumentJson = documentJson;
                    platform.Sequence = change.Sequence;
                }

                await dbContext.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    /// <exception cref="JsonException">
    /// The stored platform document is not the schema-versioned envelope of a platform document.
    /// </exception>
    async ValueTask<PlatformDocument?> IPlatformDirectory.GetOrDefaultAsync(
        CancellationToken cancellationToken
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var platform = await dbContext
            .Platforms.AsNoTracking()
            .Select(entity => new { entity.DocumentJson, entity.Sequence })
            .SingleOrDefaultAsync(cancellationToken);
        return platform is null
            ? null
            : ReadPlatformDocument(platform.DocumentJson, platform.Sequence);
    }

    /// <summary>
    /// Reads the platform document from its stored envelope and stamps it with the sequence number of its change.
    /// </summary>
    /// <param name="documentJson">
    /// The stored envelope of the platform document, or <c>null</c> when none is stored.
    /// </param>
    /// <param name="sequence">The sequence number of the change that stored the document.</param>
    /// <returns>
    /// The <see cref="PlatformDocument"/> with its <see cref="PlatformDocument.Sequence"/> set, or <c>null</c> when no
    /// document is stored.
    /// </returns>
    /// <exception cref="JsonException">
    /// The stored text is not the schema-versioned envelope of a platform document.
    /// </exception>
    private PlatformDocument? ReadPlatformDocument(string? documentJson, long sequence)
    {
        if (documentJson is null)
        {
            return null;
        }

        var documentElement = JsonElement.Parse(documentJson);
        var document = PayloadSerializer.Deserialize<PlatformDocument>(
            documentElement,
            JsonOptions
        );
        return document with { Sequence = sequence };
    }

    #endregion

    #region IReplicatedDocumentDirectory

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">
    /// The content is longer than <see cref="DirectoryLimits.MaxDocumentBytes"/> bytes.
    /// </exception>
    async ValueTask<long> IReplicatedDocumentDirectory.PublishAsync(
        ReplicatedDocument document,
        CancellationToken cancellationToken
    )
    {
        var contentJson = document.Content?.GetRawText();
        var contentBytes = contentJson is null ? 0 : SecureEncoding.UTF8.GetByteCount(contentJson);
        if (contentBytes > DirectoryLimits.MaxDocumentBytes)
        {
            throw new InvalidOperationException(
                $"The document is {contentBytes} bytes, and a published document is at most {DirectoryLimits.MaxDocumentBytes} bytes."
            );
        }

        var key = Normalize(document.Key);

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            async token =>
            {
                // A retried attempt starts from the database, not from the failed attempt's tracked entities.
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    token
                );

                var stored = await dbContext.ReplicatedDocuments.SingleOrDefaultAsync(
                    entity => entity.Kind == document.Kind && entity.Key == key,
                    token
                );
                if (stored is not null && stored.Revision >= document.Revision)
                {
                    return stored.Revision;
                }

                var change = new DirectoryChangeRecord
                {
                    Sequence = await NextSequenceAsync(dbContext, token),
                    DocumentKind = document.Kind,
                    DocumentKey = key,
                    Revision = document.Revision,
                    DocumentJson = contentJson,
                };

                // A change carries the document whole, so the feed keeps only its latest change.
                await dbContext
                    .Changes.Where(entity =>
                        entity.DocumentKind == document.Kind && entity.DocumentKey == key
                    )
                    .ExecuteDeleteAsync(token);
                dbContext.Changes.Add(change);

                if (stored is null)
                {
                    stored = new ReplicatedDocumentRecord { Kind = document.Kind, Key = key };
                    dbContext.ReplicatedDocuments.Add(stored);
                }

                stored.Revision = document.Revision;
                stored.DocumentJson = contentJson;

                await dbContext.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                return document.Revision;
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    /// <exception cref="JsonException">The stored content is not JSON.</exception>
    async ValueTask<ReplicatedDocument?> IReplicatedDocumentDirectory.GetOrDefaultAsync(
        string kind,
        string key,
        CancellationToken cancellationToken
    )
    {
        var normalizedKey = Normalize(key);

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var stored = await dbContext
            .ReplicatedDocuments.AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.Kind == kind && entity.Key == normalizedKey,
                cancellationToken
            );
        if (stored is null)
            return null;

        return new ReplicatedDocument
        {
            Kind = stored.Kind,
            Key = stored.Key,
            Revision = stored.Revision,
            Content = ParseReplicatedContent(stored.DocumentJson),
        };
    }

    /// <inheritdoc />
    async ValueTask<
        DirectoryPage<ReplicatedDocument>
    > IReplicatedDocumentDirectory.ListRevisionsAsync(
        string? continuation,
        int limit,
        CancellationToken cancellationToken
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.ReplicatedDocuments.AsNoTracking();
        if (continuation is not null)
        {
            if (
                !ReplicatedRevisionContinuation.TryParse(
                    continuation,
                    out var afterKind,
                    out var afterKey
                )
            )
            {
                throw new ArgumentException("The continuation is not valid.", nameof(continuation));
            }

            query = query.Where(entity =>
                entity.Kind.CompareTo(afterKind) > 0
                || (entity.Kind == afterKind && entity.Key.CompareTo(afterKey) > 0)
            );
        }

        var records = await query
            .OrderBy(entity => entity.Kind)
            .ThenBy(entity => entity.Key)
            .Select(entity => new
            {
                entity.Kind,
                entity.Key,
                entity.Revision,
            })
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = records.Count > limit;
        var count = hasMore ? limit : records.Count;
        var revisions = new List<ReplicatedDocument>(count);
        foreach (var record in records.Take(count))
        {
            var revision = new ReplicatedDocument
            {
                Kind = record.Kind,
                Key = record.Key,
                Revision = record.Revision,
            };
            revisions.Add(revision);
        }

        var last = hasMore ? revisions[^1] : null;
        var next = last is null ? null : ReplicatedRevisionContinuation.Create(last.Kind, last.Key);
        return new DirectoryPage<ReplicatedDocument> { Items = revisions, Continuation = next };
    }

    #endregion
}
