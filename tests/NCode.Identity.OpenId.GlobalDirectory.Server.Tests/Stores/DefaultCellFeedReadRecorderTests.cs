// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NCode.Identity.OpenId.GlobalDirectory.Server.Entities;
using NCode.Identity.OpenId.GlobalDirectory.Server.Logging;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server.Stores;

public sealed class DefaultCellFeedReadRecorderTests : IDisposable
{
    private const string CellName = "cell-a";

    private MockRepository Mocks { get; } = new(MockBehavior.Strict);

    private Mock<ILogger<DefaultCellFeedReadRecorder>> LoggerMock { get; }

    private SqliteConnection Connection { get; }

    private ServiceProvider Provider { get; }

    private IDbContextFactory<DirectoryDbContext> DbContextFactory { get; }

    private FakeTimeProvider TimeProvider { get; } =
        new(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

    private DefaultCellFeedReadRecorder Recorder { get; }

    public DefaultCellFeedReadRecorderTests()
    {
        LoggerMock = Mocks.Create<ILogger<DefaultCellFeedReadRecorder>>();

        Connection = new SqliteConnection("DataSource=:memory:");
        Connection.Open();

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddDbContextFactory<DirectoryDbContext>(options =>
            options.UseSqlite(Connection)
        );
        Provider = serviceCollection.BuildServiceProvider();
        DbContextFactory = Provider.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();

        Recorder = new DefaultCellFeedReadRecorder(
            DbContextFactory,
            TimeProvider,
            LoggerMock.Object
        );
    }

    public void Dispose()
    {
        Provider.Dispose();
        Connection.Dispose();
        Mocks.Verify();
    }

    private async ValueTask CreateSchemaAndCellAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.EnsureCreatedAsync(cancellationToken);
        dbContext.Cells.Add(
            new CellRecord
            {
                Name = CellName,
                Region = "region-a",
                Kind = CellKinds.Shared,
                ClientJwksJson = """{"keys":[]}""",
            }
        );
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask<CellRecord> ReadCellAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext
            .Cells.AsNoTracking()
            .SingleAsync(entity => entity.Name == CellName, cancellationToken);
    }

    #region RecordReadAsync Tests

    [Fact]
    public async Task RecordReadAsync_WhenTheCellIsRegistered_StoresTheSequenceAndTheReadTime()
    {
        await CreateSchemaAndCellAsync();

        await Recorder.RecordReadAsync(CellName, 3, CancellationToken.None);

        var cell = await ReadCellAsync();
        var expectedReadWhen = TimeProvider.GetUtcNow();
        Assert.Equal(3, cell.FeedSequence);
        Assert.Equal(expectedReadWhen, cell.FeedReadWhen);
    }

    [Fact]
    public async Task RecordReadAsync_WhenTheCellReadsAgain_StoresTheLatestRead()
    {
        await CreateSchemaAndCellAsync();
        await Recorder.RecordReadAsync(CellName, 3, CancellationToken.None);
        TimeProvider.Advance(TimeSpan.FromMinutes(5));

        await Recorder.RecordReadAsync(CellName, 5, CancellationToken.None);

        var cell = await ReadCellAsync();
        var expectedReadWhen = TimeProvider.GetUtcNow();
        Assert.Equal(5, cell.FeedSequence);
        Assert.Equal(expectedReadWhen, cell.FeedReadWhen);
    }

    [Fact]
    public async Task RecordReadAsync_WhenTheCellIsUnknown_StoresNothing()
    {
        await CreateSchemaAndCellAsync();

        await Recorder.RecordReadAsync("cell-z", 3, CancellationToken.None);

        var cell = await ReadCellAsync();
        Assert.Null(cell.FeedSequence);
        Assert.Null(cell.FeedReadWhen);
    }

    [Fact]
    public async Task RecordReadAsync_WhenTheDatabaseHasNoSchema_LogsTheFailureAndReturns()
    {
        LoggerMock.Setup(x => x.IsEnabled(LogLevel.Warning)).Returns(true).Verifiable();
#pragma warning disable CA1873 // The arguments are matchers of a mock setup, not log arguments.
        LoggerMock
            .Setup(x =>
                x.Log(
                    LogLevel.Warning,
                    It.Is<EventId>(eventId => eventId.Id == EventIds.CellFeedReadNotRecorded),
                    It.IsAny<It.IsAnyType>(),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()
                )
            )
#pragma warning restore CA1873
            .Verifiable(Times.Once);

        await Recorder.RecordReadAsync(CellName, 3, CancellationToken.None);
    }

    [Fact]
    public async Task RecordReadAsync_WhenTheTokenIsCancelled_Throws()
    {
        await CreateSchemaAndCellAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await Recorder.RecordReadAsync(CellName, 3, cancellationTokenSource.Token)
        );
    }

    #endregion
}
