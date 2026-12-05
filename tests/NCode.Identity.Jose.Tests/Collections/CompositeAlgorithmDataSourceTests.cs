// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Primitives;
using NCode.Identity.Jose.Algorithms;
using NCode.LiveCollections;
using NCode.LiveCollections.DataSources;

namespace NCode.Identity.Jose.Tests.Collections;

public class CompositeCollectionDataSourceTests : BaseTests
{
    [Fact]
    public async Task Collection_InitialState_ReturnsAllAlgorithmsFromDataSources()
    {
        var mockAlgorithm1 = CreateStrictMock<Algorithm>();
        var mockAlgorithm2 = CreateStrictMock<Algorithm>();
        var mockAlgorithm3 = CreateStrictMock<Algorithm>();
        var expected = new[]
        {
            mockAlgorithm1.Object,
            mockAlgorithm2.Object,
            mockAlgorithm3.Object,
        };

        var mockDataSource1 = CreateStrictMock<ICollectionDataSource<Algorithm>>();
        mockDataSource1
            .Setup(x => x.GetChangeToken())
            .Returns(NullChangeToken.Singleton)
            .Verifiable();
        mockDataSource1
            .Setup(x => x.Collection)
            .Returns(new[] { mockAlgorithm1.Object })
            .Verifiable();

        var mockDataSource2 = CreateStrictMock<ICollectionDataSource<Algorithm>>();
        mockDataSource2
            .Setup(x => x.GetChangeToken())
            .Returns(NullChangeToken.Singleton)
            .Verifiable();
        mockDataSource2
            .Setup(x => x.Collection)
            .Returns(new[] { mockAlgorithm2.Object })
            .Verifiable();

        var mockDataSource3 = CreateStrictMock<ICollectionDataSource<Algorithm>>();
        mockDataSource3
            .Setup(x => x.GetChangeToken())
            .Returns(NullChangeToken.Singleton)
            .Verifiable();
        mockDataSource3
            .Setup(x => x.Collection)
            .Returns(new[] { mockAlgorithm3.Object })
            .Verifiable();

        var dataSources = new[]
        {
            mockDataSource1.Object,
            mockDataSource2.Object,
            mockDataSource3.Object,
        };

        await using var composite = new CompositeCollectionDataSource<Algorithm>(dataSources);
        var algorithms = composite.Collection;
        Assert.Equal(expected, algorithms);
    }

    [Fact]
    public async Task Collection_AfterChangeToken_ReturnsUpdatedCollection()
    {
        var mockAlgorithm1 = CreateStrictMock<Algorithm>();
        var mockAlgorithm2 = CreateStrictMock<Algorithm>();

        using var cancellationTokenSource = new CancellationTokenSource();
        var changeTokenSource = new CancellationChangeToken(cancellationTokenSource.Token);

        var mockDataSource1 = CreateStrictMock<ICollectionDataSource<Algorithm>>();
        mockDataSource1
            .Setup(x => x.GetChangeToken())
            .Returns(() =>
                changeTokenSource.HasChanged ? NullChangeToken.Singleton : changeTokenSource
            )
            .Verifiable();
        mockDataSource1
            .Setup(x => x.Collection)
            .Returns(() =>
                new[]
                {
                    changeTokenSource.HasChanged ? mockAlgorithm2.Object : mockAlgorithm1.Object,
                }
            )
            .Verifiable();

        var dataSources = new[] { mockDataSource1.Object };

        await using var composite = new CompositeCollectionDataSource<Algorithm>(dataSources);

        var algorithmsBefore = composite.Collection;
        Assert.Equal(new[] { mockAlgorithm1.Object }, algorithmsBefore);

        var changeTokenBefore = composite.GetChangeToken();
        Assert.False(changeTokenBefore.HasChanged);

        await cancellationTokenSource.CancelAsync();

        var algorithmsAfter = composite.Collection;
        Assert.Equal(new[] { mockAlgorithm2.Object }, algorithmsAfter);

        var changeTokenAfter = composite.GetChangeToken();
        Assert.False(changeTokenAfter.HasChanged);
        Assert.True(changeTokenBefore.HasChanged);
    }

    [Fact]
    public async Task DisposeAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        var mockAlgorithm1 = CreateStrictMock<Algorithm>();
        var mockDataSource1 = CreateStrictMock<ICollectionDataSource<Algorithm>>();
        mockDataSource1
            .Setup(x => x.GetChangeToken())
            .Returns(NullChangeToken.Singleton)
            .Verifiable();
        mockDataSource1
            .Setup(x => x.Collection)
            .Returns(() => new[] { mockAlgorithm1.Object })
            .Verifiable();

        var dataSources = new[] { mockDataSource1.Object };

        var composite = new CompositeCollectionDataSource<Algorithm>(dataSources);
        await composite.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => composite.Collection);
        Assert.Throws<ObjectDisposedException>(() => composite.GetChangeToken());
    }
}
