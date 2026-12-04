// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NCode.Identity.OpenId.GlobalDirectory.Server.Logging;
using NCode.Identity.OpenId.GlobalDirectory.Server.Stores;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

public sealed class TenantMoveOfferPruneServiceTests : IDisposable
{
    private static DateTimeOffset Now { get; } = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static TimeSpan WaitTimeout { get; } = TimeSpan.FromSeconds(5);

    private MockRepository MockRepository { get; }
    private Mock<ITenantMoveOfferPruner> MockPruner { get; }
    private Mock<ILogger<TenantMoveOfferPruneService>> MockLogger { get; }
    private FakeTimeProvider TimeProvider { get; } = new(Now);
    private TenantMoveOfferPruneService Service { get; }

    public TenantMoveOfferPruneServiceTests()
    {
        MockRepository = new MockRepository(MockBehavior.Strict);
        MockPruner = MockRepository.Create<ITenantMoveOfferPruner>();
        MockLogger = MockRepository.Create<ILogger<TenantMoveOfferPruneService>>();
        Service = new TenantMoveOfferPruneService(
            MockPruner.Object,
            TimeProvider,
            MockLogger.Object
        );
    }

    public void Dispose()
    {
        Service.Dispose();
        MockRepository.Verify();
    }

    private void SetupFailureLogged()
    {
        MockLogger.Setup(x => x.IsEnabled(LogLevel.Warning)).Returns(true).Verifiable();
#pragma warning disable CA1873 // The arguments are matchers of a mock setup, not log arguments.
        MockLogger
            .Setup(x =>
                x.Log(
                    LogLevel.Warning,
                    It.Is<EventId>(eventId => eventId.Id == EventIds.MoveOfferPruneFailed),
                    It.IsAny<It.IsAnyType>(),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()
                )
            )
#pragma warning restore CA1873
            .Verifiable(Times.Once);
    }

    private void SetupPrunedLogged()
    {
        MockLogger.Setup(x => x.IsEnabled(LogLevel.Information)).Returns(true).Verifiable();
#pragma warning disable CA1873 // The arguments are matchers of a mock setup, not log arguments.
        MockLogger
            .Setup(x =>
                x.Log(
                    LogLevel.Information,
                    It.Is<EventId>(eventId => eventId.Id == EventIds.MoveOffersPruned),
                    It.IsAny<It.IsAnyType>(),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()
                )
            )
#pragma warning restore CA1873
            .Verifiable(Times.Once);
    }

    #region ExecuteAsync Tests

    [Fact]
    public async Task ExecuteAsync_WhenAPruneFails_PrunesAgainAtTheNextTick()
    {
        var timerCreated = new TaskCompletionSource<(TimerCallback Callback, object? State)>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var mockTimer = MockRepository.Create<ITimer>();
        mockTimer.Setup(x => x.Dispose()).Verifiable();
        var mockTimeProvider = MockRepository.Create<TimeProvider>();
        mockTimeProvider
            .Setup(x =>
                x.CreateTimer(
                    It.IsAny<TimerCallback>(),
                    It.IsAny<object?>(),
                    TenantMoveOfferPruneService.PruneInterval,
                    TenantMoveOfferPruneService.PruneInterval
                )
            )
            .Callback(
                (TimerCallback callback, object? state, TimeSpan _, TimeSpan _) =>
                    timerCreated.SetResult((callback, state))
            )
            .Returns(mockTimer.Object)
            .Verifiable();
        SetupFailureLogged();
        var firstPrune = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var secondPrune = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var prunes = 0;
        var failure = new InvalidOperationException("unreachable");
        MockPruner
            .Setup(x => x.PruneExpiredAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                if (++prunes == 1)
                {
                    firstPrune.SetResult();
                    return ValueTask.FromException<int>(failure);
                }

                secondPrune.SetResult();
                return ValueTask.FromResult(0);
            })
            .Verifiable(Times.Exactly(2));
        using var service = new TenantMoveOfferPruneService(
            MockPruner.Object,
            mockTimeProvider.Object,
            MockLogger.Object
        );

        await service.StartAsync(CancellationToken.None);
        var (tick, state) = await timerCreated.Task.WaitAsync(WaitTimeout);
        tick(state);
        await firstPrune.Task.WaitAsync(WaitTimeout);
        tick(state);
        await secondPrune.Task.WaitAsync(WaitTimeout);
        await service.StopAsync(CancellationToken.None);

        Assert.NotNull(service.ExecuteTask);
        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
    }

    #endregion

    #region PruneAsync Tests

    [Fact]
    public async Task PruneAsync_WhenCalled_PrunesTheExpiredOffers()
    {
        var cancellationToken = CancellationToken.None;
        MockPruner
            .Setup(x => x.PruneExpiredAsync(cancellationToken))
            .ReturnsAsync(2)
            .Verifiable(Times.Once);
        SetupPrunedLogged();

        await Service.PruneAsync(cancellationToken);
    }

    [Fact]
    public async Task PruneAsync_WhenNoOfferExpired_LogsNothing()
    {
        var cancellationToken = CancellationToken.None;
        MockPruner
            .Setup(x => x.PruneExpiredAsync(cancellationToken))
            .ReturnsAsync(0)
            .Verifiable(Times.Once);

        await Service.PruneAsync(cancellationToken);
    }

    [Fact]
    public async Task PruneAsync_WhenThePruneFails_LogsTheFailure()
    {
        var cancellationToken = CancellationToken.None;
        MockPruner
            .Setup(x => x.PruneExpiredAsync(cancellationToken))
            .Returns(() =>
                ValueTask.FromException<int>(new InvalidOperationException("unreachable"))
            )
            .Verifiable(Times.Once);
        SetupFailureLogged();

        await Service.PruneAsync(cancellationToken);
    }

    [Fact]
    public async Task PruneAsync_WhenThePruneTimesOut_LogsTheFailure()
    {
        var cancellationToken = CancellationToken.None;
        MockPruner
            .Setup(x => x.PruneExpiredAsync(cancellationToken))
            .Returns(() => ValueTask.FromException<int>(new OperationCanceledException()))
            .Verifiable(Times.Once);
        SetupFailureLogged();

        await Service.PruneAsync(cancellationToken);
    }

    [Fact]
    public async Task PruneAsync_WhenTheTokenIsCancelled_Throws()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();
        var cancellationToken = cancellationTokenSource.Token;
        MockPruner
            .Setup(x => x.PruneExpiredAsync(cancellationToken))
            .Returns(() =>
                ValueTask.FromException<int>(new OperationCanceledException(cancellationToken))
            )
            .Verifiable(Times.Once);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await Service.PruneAsync(cancellationToken)
        );
    }

    #endregion
}
