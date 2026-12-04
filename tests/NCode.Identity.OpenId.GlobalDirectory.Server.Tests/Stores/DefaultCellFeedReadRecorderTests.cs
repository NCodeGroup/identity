// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using NCode.Identity.OpenId.GlobalDirectory.Server.Entities;
using NCode.Identity.OpenId.GlobalDirectory.Server.Logging;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server.Stores;

public sealed class DefaultCellFeedReadRecorderTests : IDisposable
{
    private const string CellName = "cell-a";

    private FakeLogger<DefaultCellFeedReadRecorder> Logger { get; } = new();

    private SqliteConnection Connection { get; }

    private ServiceProvider Provider { get; }

    private IDbContextFactory<DirectoryDbContext> DbContextFactory { get; }

    private FakeTimeProvider TimeProvider { get; } =
        new(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

    private DefaultCellFeedReadRecorder Recorder { get; }

    public DefaultCellFeedReadRecorderTests()
    {
        Connection = new SqliteConnection("DataSource=:memory:");
        Connection.Open();

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddDbContextFactory<DirectoryDbContext>(options =>
            options.UseSqlite(Connection)
        );
        Provider = serviceCollection.BuildServiceProvider();
        DbContextFactory = Provider.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();

        Recorder = new DefaultCellFeedReadRecorder(DbContextFactory, TimeProvider, Logger);
    }

    public void Dispose()
    {
        Provider.Dispose();
        Connection.Dispose();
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
        var records = Logger.Collector.GetSnapshot();
        Assert.Equal(3, cell.FeedSequence);
        Assert.Equal(expectedReadWhen, cell.FeedReadWhen);
        Assert.Empty(records);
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
        var records = Logger.Collector.GetSnapshot();
        Assert.Equal(5, cell.FeedSequence);
        Assert.Equal(expectedReadWhen, cell.FeedReadWhen);
        Assert.Empty(records);
    }

    [Fact]
    public async Task RecordReadAsync_WhenTheCellIsUnknown_StoresNothing()
    {
        await CreateSchemaAndCellAsync();

        await Recorder.RecordReadAsync("cell-z", 3, CancellationToken.None);

        var cell = await ReadCellAsync();
        var records = Logger.Collector.GetSnapshot();
        Assert.Null(cell.FeedSequence);
        Assert.Null(cell.FeedReadWhen);
        Assert.Empty(records);
    }

    [Fact]
    public async Task RecordReadAsync_WhenTheDatabaseHasNoSchema_LogsTheFailureAndReturns()
    {
        await Recorder.RecordReadAsync(CellName, 3, CancellationToken.None);

        var records = Logger.Collector.GetSnapshot();
        var record = Assert.Single(records);
        Assert.Equal(EventIds.CellFeedReadNotRecorded, record.Id.Id);
        Assert.Equal(LogLevel.Warning, record.Level);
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
