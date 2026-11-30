// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Moq;
using Moq.Protected;
using NCode.Disposables;
using NCode.Identity.OpenId.Core.Tests;
using NCode.Identity.OpenId.Teams;
using NCode.PropertyBag;
using Xunit;

namespace NCode.Identity.OpenId.Core.Teams;

public sealed class DefaultOpenIdTeamCacheTests : BaseTests
{
    private const string TeamId = "acme";

    private MemoryCache MemoryCache { get; } = new(new MemoryCacheOptions());
    private DefaultOpenIdTeamCache Cache { get; }

    public DefaultOpenIdTeamCacheTests()
    {
        Cache = new DefaultOpenIdTeamCache(Options.Create(new OpenIdOptions()), MemoryCache);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Cache.Dispose();
            MemoryCache.Dispose();
        }

        base.Dispose(disposing);
    }

    private Mock<OpenIdTeam> CreateMockTeam(
        string teamId = TeamId,
        string concurrencyToken = "team-ct",
        Mock<OpenIdTeam>? parent = null
    )
    {
        var mockTeam = CreateStrictMock<OpenIdTeam>();
        mockTeam.SetupGet(x => x.TeamId).Returns(teamId).Verifiable();
        mockTeam.SetupGet(x => x.ConcurrencyToken).Returns(concurrencyToken).Verifiable();
        mockTeam.SetupGet(x => x.Parent).Returns(parent?.Object).Verifiable();
        return mockTeam;
    }

    private Mock<OpenIdTeam> CreateMockParentTeam(
        string teamId,
        string concurrencyToken = "parent-ct"
    )
    {
        var mockParent = CreateStrictMock<OpenIdTeam>();
        mockParent.SetupGet(x => x.TeamId).Returns(teamId).Verifiable();
        mockParent.SetupGet(x => x.ConcurrencyToken).Returns(concurrencyToken).Verifiable();
        mockParent.SetupGet(x => x.Parent).Returns((OpenIdTeam?)null).Verifiable();
        return mockParent;
    }

    private static void SetupDisposal(Mock<OpenIdTeam> mockTeam, TaskCompletionSource disposed) =>
        mockTeam
            .Protected()
            .Setup<ValueTask>("DisposeAsyncCore")
            .Callback(() => disposed.TrySetResult())
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

    private static TaskCompletionSource CreateCompletionSource() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    #region TryGetAsync Tests

    [Fact]
    public async Task TryGetAsync_AfterSetAsync_ReturnsTheCachedTeam()
    {
        var mockTeam = CreateMockTeam();
        var propertyBag = new PropertyBagDictionary();

        await using var owner = AsyncSharedReference.Create(mockTeam.Object);
        await Cache.SetAsync(TeamId, owner, propertyBag, CancellationToken.None);

        await using var lease = await Cache.TryGetAsync(
            TeamId,
            propertyBag,
            CancellationToken.None
        );

        Assert.True(lease.IsActive);
        Assert.Same(mockTeam.Object, lease.Value);
    }

    [Fact]
    public async Task TryGetAsync_WhenTheTeamIsNotCached_ReturnsAnInactiveLease()
    {
        var propertyBag = new PropertyBagDictionary();

        await using var lease = await Cache.TryGetAsync(
            TeamId,
            propertyBag,
            CancellationToken.None
        );

        Assert.False(lease.IsActive);
    }

    #endregion

    #region RemoveAsync Tests

    [Fact]
    public async Task RemoveAsync_WhenTheTeamIsCached_ReleasesTheCacheReferenceOnly()
    {
        var disposed = CreateCompletionSource();
        var mockTeam = CreateMockTeam();
        SetupDisposal(mockTeam, disposed);
        var propertyBag = new PropertyBagDictionary();

        // Only the cache and the handed-out lease hold the team once the creator releases its own reference.
        AsyncSharedReferenceLease<OpenIdTeam> handedOut;
        await using (var owner = AsyncSharedReference.Create(mockTeam.Object))
        {
            await Cache.SetAsync(TeamId, owner, propertyBag, CancellationToken.None);
            handedOut = await Cache.TryGetAsync(TeamId, propertyBag, CancellationToken.None);
        }

        await Cache.RemoveAsync(TeamId, propertyBag, CancellationToken.None);

        await using (
            var afterRemoval = await Cache.TryGetAsync(TeamId, propertyBag, CancellationToken.None)
        )
        {
            Assert.False(afterRemoval.IsActive);
        }

        // The handed-out lease keeps the team.
        Assert.Same(mockTeam.Object, handedOut.Value);

        // Releasing the last lease disposes the team, so the eviction released exactly the cache's reference.
        await handedOut.DisposeAsync();
        await disposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    [Fact]
    public async Task RemoveAsync_WithAnotherCasing_EvictsTheTeam()
    {
        var disposed = CreateCompletionSource();
        var mockTeam = CreateMockTeam();
        SetupDisposal(mockTeam, disposed);
        var propertyBag = new PropertyBagDictionary();

        await using (var owner = AsyncSharedReference.Create(mockTeam.Object))
        {
            await Cache.SetAsync(TeamId, owner, propertyBag, CancellationToken.None);
        }

        await Cache.RemoveAsync("ACME", propertyBag, CancellationToken.None);

        await using (
            var afterRemoval = await Cache.TryGetAsync(TeamId, propertyBag, CancellationToken.None)
        )
        {
            Assert.False(afterRemoval.IsActive);
        }

        await disposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    [Fact]
    public async Task RemoveAsync_WhenTheTeamIsNotCached_DoesNothing()
    {
        var propertyBag = new PropertyBagDictionary();

        await Cache.RemoveAsync(TeamId, propertyBag, CancellationToken.None);

        await using var lease = await Cache.TryGetAsync(
            TeamId,
            propertyBag,
            CancellationToken.None
        );
        Assert.False(lease.IsActive);
    }

    [Fact]
    public async Task RemoveAsync_WithACachedChildTeam_RemovesTheChildToo()
    {
        const string childTeamId = "acme-web";
        var childDisposed = CreateCompletionSource();
        var parentDisposed = CreateCompletionSource();
        var parentTeam = CreateMockTeam();
        SetupDisposal(parentTeam, parentDisposed);
        var childTeam = CreateMockTeam(
            childTeamId,
            parent: CreateMockParentTeam(TeamId, "parent-ct")
        );
        SetupDisposal(childTeam, childDisposed);
        var propertyBag = new PropertyBagDictionary();

        await using (var parentOwner = AsyncSharedReference.Create(parentTeam.Object))
        await using (var childOwner = AsyncSharedReference.Create(childTeam.Object))
        {
            await Cache.SetAsync(TeamId, parentOwner, propertyBag, CancellationToken.None);
            await Cache.SetAsync(childTeamId, childOwner, propertyBag, CancellationToken.None);
        }

        await Cache.RemoveAsync(TeamId, propertyBag, CancellationToken.None);

        foreach (var removedId in new[] { TeamId, childTeamId })
        {
            await using var removed = await Cache.TryGetAsync(
                removedId,
                propertyBag,
                CancellationToken.None
            );
            Assert.False(removed.IsActive);
        }

        await parentDisposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await childDisposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    [Fact]
    public async Task RemoveAsync_WithAChildTeam_LeavesTheParentCached()
    {
        const string childTeamId = "acme-web";
        var childDisposed = CreateCompletionSource();
        var parentTeam = CreateMockTeam();
        var childTeam = CreateMockTeam(
            childTeamId,
            parent: CreateMockParentTeam(TeamId, "parent-ct")
        );
        SetupDisposal(childTeam, childDisposed);
        var propertyBag = new PropertyBagDictionary();

        // Only the cache holds the teams once the creators release their own references.
        await using (var parentOwner = AsyncSharedReference.Create(parentTeam.Object))
        await using (var childOwner = AsyncSharedReference.Create(childTeam.Object))
        {
            await Cache.SetAsync(TeamId, parentOwner, propertyBag, CancellationToken.None);
            await Cache.SetAsync(childTeamId, childOwner, propertyBag, CancellationToken.None);
        }

        await Cache.RemoveAsync(childTeamId, propertyBag, CancellationToken.None);

        await using (
            var parentLease = await Cache.TryGetAsync(TeamId, propertyBag, CancellationToken.None)
        )
        {
            Assert.True(parentLease.IsActive);
            Assert.Same(parentTeam.Object, parentLease.Value);
        }

        await using (
            var childLease = await Cache.TryGetAsync(
                childTeamId,
                propertyBag,
                CancellationToken.None
            )
        )
        {
            Assert.False(childLease.IsActive);
        }

        // The eviction releases the cache's reference to the child, so the child is disposed; the parent stays cached.
        await childDisposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    #endregion

    #region ClearAsync Tests

    [Fact]
    public async Task ClearAsync_EvictsEveryCachedTeam()
    {
        const string otherTeamId = "globex";
        var firstDisposed = CreateCompletionSource();
        var secondDisposed = CreateCompletionSource();
        var firstTeam = CreateMockTeam();
        SetupDisposal(firstTeam, firstDisposed);
        var secondTeam = CreateMockTeam(otherTeamId);
        SetupDisposal(secondTeam, secondDisposed);
        var propertyBag = new PropertyBagDictionary();

        // Only the cache holds the teams once the creators release their own references.
        await using (var first = AsyncSharedReference.Create(firstTeam.Object))
        await using (var second = AsyncSharedReference.Create(secondTeam.Object))
        {
            await Cache.SetAsync(TeamId, first, propertyBag, CancellationToken.None);
            await Cache.SetAsync(otherTeamId, second, propertyBag, CancellationToken.None);
        }

        await Cache.ClearAsync(propertyBag, CancellationToken.None);

        foreach (var evictedId in new[] { TeamId, otherTeamId })
        {
            await using var evicted = await Cache.TryGetAsync(
                evictedId,
                propertyBag,
                CancellationToken.None
            );
            Assert.False(evicted.IsActive);
        }

        // The eviction releases the cache's references, so each team is disposed.
        await firstDisposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await secondDisposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    [Fact]
    public async Task ClearAsync_KeepsATeamCachedAfterIt()
    {
        var mockTeam = CreateMockTeam();
        var propertyBag = new PropertyBagDictionary();

        await Cache.ClearAsync(propertyBag, CancellationToken.None);

        await using var owner = AsyncSharedReference.Create(mockTeam.Object);
        await Cache.SetAsync(TeamId, owner, propertyBag, CancellationToken.None);

        await using var lease = await Cache.TryGetAsync(
            TeamId,
            propertyBag,
            CancellationToken.None
        );

        Assert.True(lease.IsActive);
        Assert.Same(mockTeam.Object, lease.Value);
    }

    #endregion

    #region SetAsync Tests

    [Fact]
    public async Task SetAsync_WhenTheLifetimeElapses_EvictsTheTeam()
    {
        var disposed = CreateCompletionSource();
        var mockTeam = CreateMockTeam();
        SetupDisposal(mockTeam, disposed);
        var propertyBag = new PropertyBagDictionary();
        var options = new OpenIdOptions
        {
            Team = { TeamCacheLifetime = TimeSpan.FromMilliseconds(50) },
        };

        using var shortLivedMemoryCache = new MemoryCache(new MemoryCacheOptions());
        using var shortLivedCache = new DefaultOpenIdTeamCache(
            Options.Create(options),
            shortLivedMemoryCache
        );

        await using (var owner = AsyncSharedReference.Create(mockTeam.Object))
        {
            await shortLivedCache.SetAsync(TeamId, owner, propertyBag, CancellationToken.None);
        }

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (true)
        {
            await using var lease = await shortLivedCache.TryGetAsync(
                TeamId,
                propertyBag,
                CancellationToken.None
            );

            if (!lease.IsActive)
                break;

            Assert.True(DateTime.UtcNow < deadline, "The team was not evicted within 5 seconds.");

            await Task.Delay(TimeSpan.FromMilliseconds(20), CancellationToken.None);
        }

        // The expiry releases the cache's reference, so the team is disposed.
        await disposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    [Fact]
    public async Task SetAsync_ReadsTheLifetimeFromTheOptionsOnUse()
    {
        var disposed = CreateCompletionSource();
        var mockTeam = CreateMockTeam();
        SetupDisposal(mockTeam, disposed);
        var propertyBag = new PropertyBagDictionary();
        var options = new OpenIdOptions();

        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        using var cache = new DefaultOpenIdTeamCache(Options.Create(options), memoryCache);

        // The lifetime changes after construction, so only a lifetime read on use evicts the team.
        options.Team.TeamCacheLifetime = TimeSpan.FromMilliseconds(50);

        await using (var owner = AsyncSharedReference.Create(mockTeam.Object))
        {
            await cache.SetAsync(TeamId, owner, propertyBag, CancellationToken.None);
        }

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (true)
        {
            await using var lease = await cache.TryGetAsync(
                TeamId,
                propertyBag,
                CancellationToken.None
            );

            if (!lease.IsActive)
                break;

            Assert.True(DateTime.UtcNow < deadline, "The team was not evicted within 5 seconds.");

            await Task.Delay(TimeSpan.FromMilliseconds(20), CancellationToken.None);
        }

        // The expiry releases the cache's reference, so the team is disposed.
        await disposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    #endregion

    #region GetRevisionsAsync Tests

    [Fact]
    public async Task GetRevisionsAsync_ReturnsTheRevisionOfEachCachedTeam()
    {
        var firstTeam = CreateMockTeam("first", "first-ct");
        var secondTeam = CreateMockTeam("second", "second-ct");
        var propertyBag = new PropertyBagDictionary();

        await using var firstOwner = AsyncSharedReference.Create(firstTeam.Object);
        await using var secondOwner = AsyncSharedReference.Create(secondTeam.Object);
        await Cache.SetAsync("first", firstOwner, propertyBag, CancellationToken.None);
        await Cache.SetAsync("second", secondOwner, propertyBag, CancellationToken.None);

        var revisions = await Cache.GetRevisionsAsync(propertyBag, CancellationToken.None);

        Assert.Equal(2, revisions.Count);
        Assert.Contains(new TeamRevision("first", "first-ct"), revisions);
        Assert.Contains(new TeamRevision("second", "second-ct"), revisions);
    }

    [Fact]
    public async Task GetRevisionsAsync_AfterRemoveAsync_OmitsTheTeam()
    {
        var disposed = CreateCompletionSource();
        var mockTeam = CreateMockTeam();
        SetupDisposal(mockTeam, disposed);
        var propertyBag = new PropertyBagDictionary();

        await using (var owner = AsyncSharedReference.Create(mockTeam.Object))
        {
            await Cache.SetAsync(TeamId, owner, propertyBag, CancellationToken.None);
        }

        await Cache.RemoveAsync(TeamId, propertyBag, CancellationToken.None);

        // The eviction callback removes the index entry before it releases the team.
        await disposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        var revisions = await Cache.GetRevisionsAsync(propertyBag, CancellationToken.None);

        Assert.Empty(revisions);
    }

    [Fact]
    public async Task GetRevisionsAsync_AfterTheEntryIsReplaced_ReportsTheReplacement()
    {
        var replacedDisposed = CreateCompletionSource();
        var replacedTeam = CreateMockTeam(concurrencyToken: "replaced-ct");
        SetupDisposal(replacedTeam, replacedDisposed);
        var replacementTeam = CreateMockTeam(concurrencyToken: "replacement-ct");
        var propertyBag = new PropertyBagDictionary();

        await using var replacementOwner = AsyncSharedReference.Create(replacementTeam.Object);
        await using (var replacedOwner = AsyncSharedReference.Create(replacedTeam.Object))
        {
            await Cache.SetAsync(TeamId, replacedOwner, propertyBag, CancellationToken.None);
            await Cache.SetAsync(TeamId, replacementOwner, propertyBag, CancellationToken.None);
        }

        // The replaced entry's eviction callback removes its index entry before it releases the team.
        await replacedDisposed.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        var revisions = await Cache.GetRevisionsAsync(propertyBag, CancellationToken.None);

        Assert.Equal(new TeamRevision(TeamId, "replacement-ct"), Assert.Single(revisions));
    }

    [Fact]
    public async Task GetRevisionsAsync_WithACachedChildTeam_ReportsItsParentsRevision()
    {
        const string childTeamId = "acme-web";
        var childTeam = CreateMockTeam(
            childTeamId,
            "child-ct",
            parent: CreateMockParentTeam(TeamId, "parent-ct")
        );
        var propertyBag = new PropertyBagDictionary();

        // Only the child is cached; its revision lists the parent it was materialized over.
        await using var owner = AsyncSharedReference.Create(childTeam.Object);
        await Cache.SetAsync(childTeamId, owner, propertyBag, CancellationToken.None);

        var revisions = await Cache.GetRevisionsAsync(propertyBag, CancellationToken.None);

        Assert.Equal(2, revisions.Count);
        Assert.Contains(new TeamRevision(childTeamId, "child-ct"), revisions);
        Assert.Contains(new TeamRevision(TeamId, "parent-ct"), revisions);
    }

    #endregion
}
