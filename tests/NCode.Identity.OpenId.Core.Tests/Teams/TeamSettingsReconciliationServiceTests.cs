// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NCode.Identity.OpenId.Environments;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Persistence.Tenants;
using NCode.Identity.OpenId.Platform;
using NCode.Identity.OpenId.Teams;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Settings;
using Xunit;

namespace NCode.Identity.OpenId.Core.Tests.Teams;

public sealed class TeamSettingsReconciliationServiceTests : BaseTests
{
    private const string TeamId = "acme";
    private const string OtherTeamId = "globex";
    private const string ChildTeamId = "acme-web";

    private static TimeSpan Deadline { get; } = TimeSpan.FromSeconds(5);

    private OpenIdOptions OpenIdOptions { get; } =
        new() { Team = { ReconciliationLeaseDuration = TimeSpan.FromMilliseconds(20) } };

    private Mock<IMaterializedPlatformRegistry> MockRegistry { get; }
    private Mock<IOpenIdPlatformProvider> MockPlatformProvider { get; }
    private Mock<IOpenIdEnvironmentProvider> MockEnvironmentProvider { get; }
    private Mock<OpenIdEnvironment> MockEnvironment { get; }
    private Mock<ITeamSettingsReconciler> MockReconciler { get; }
    private Mock<ITeamDescendantWalker> MockWalker { get; }
    private Mock<IStoreManagerFactory> MockStoreManagerFactory { get; }
    private Mock<IStoreManager> MockStoreManager { get; }
    private Mock<ITeamStore> MockTeamStore { get; }
    private Mock<IAmbientTenantAccessor> MockAmbientTenantAccessor { get; }
    private TeamSettingsReconciliationQueue Queue { get; } = new();
    private DefaultTeamSettingsReconciliationTrigger Trigger { get; }
    private Mock<OpenIdPlatform> MockPlatform { get; }
    private Mock<IReadOnlySettingCollectionProvider> MockSettingsProvider { get; }
    private TeamSettingsReconciliationService Service { get; }

    // The source of the change token that the settings provider hands out next.
    private CancellationTokenSource Changes { get; set; } = new();

    // One completion source per reconciler call, so a test awaits the call it needs.
    private TaskCompletionSource[] Calls { get; } =
    [
        new(TaskCreationOptions.RunContinuationsAsynchronously),
        new(TaskCreationOptions.RunContinuationsAsynchronously),
        new(TaskCreationOptions.RunContinuationsAsynchronously),
        new(TaskCreationOptions.RunContinuationsAsynchronously),
    ];

    // The teams the reconciler was called for, in call order.
    private List<string> ReconciledTeams { get; } = [];

    // Completes when the walker has walked the descendants of a team for the first time.
    private TaskCompletionSource DescendantsRead { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int _callCount;

    public TeamSettingsReconciliationServiceTests()
    {
        MockRegistry = CreateStrictMock<IMaterializedPlatformRegistry>();
        MockPlatformProvider = CreateStrictMock<IOpenIdPlatformProvider>();
        MockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        MockEnvironment = CreateStrictMock<OpenIdEnvironment>();
        MockReconciler = CreateStrictMock<ITeamSettingsReconciler>();
        MockWalker = CreateStrictMock<ITeamDescendantWalker>();
        MockPlatform = CreateStrictMock<OpenIdPlatform>();
        MockSettingsProvider = CreateStrictMock<IReadOnlySettingCollectionProvider>();
        MockStoreManagerFactory = CreateStrictMock<IStoreManagerFactory>();
        MockStoreManager = CreateStrictMock<IStoreManager>();
        MockTeamStore = CreateStrictMock<ITeamStore>();
        MockAmbientTenantAccessor = CreateStrictMock<IAmbientTenantAccessor>();

        // Every pass opens an unscoped scope, and the first test asserts it.
        MockAmbientTenantAccessor
            .Setup(x => x.BeginUnscoped(It.IsAny<string>()))
            .Returns(Mock.Of<IDisposable>());

        Trigger = new DefaultTeamSettingsReconciliationTrigger(Queue);

        Service = new TeamSettingsReconciliationService(
            MockRegistry.Object,
            MockPlatformProvider.Object,
            MockEnvironmentProvider.Object,
            MockStoreManagerFactory.Object,
            MockAmbientTenantAccessor.Object,
            MockReconciler.Object,
            MockWalker.Object,
            Queue,
            Options.Create(OpenIdOptions),
            TimeProvider.System,
            CreateLooseMock<ILogger<TeamSettingsReconciliationService>>().Object
        );
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Service.Dispose();
            Changes.Dispose();
        }

        base.Dispose(disposing);
    }

    #region ExecuteAsync Tests

    [Fact]
    public async Task ExecuteAsync_WhenThePlatformIsMaterialized_ReconcilesItsSettings()
    {
        SetupPlatform();
        SetupTeams(TeamId);
        SetupReconciler(_ => ValueTask.FromResult(true));

        await Service.StartAsync(CancellationToken.None);
        await Calls[0].Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None);

        MockAmbientTenantAccessor.Verify(
            x => x.BeginUnscoped("team settings reconciliation"),
            Times.AtLeastOnce
        );
    }

    [Fact]
    public async Task ExecuteAsync_WhenMaterializingAtStartFails_ReconcilesOnceARequestMaterializesThePlatform()
    {
        SetupPlatformMembers();
        SetupTeams(TeamId);
        MockEnvironmentProvider.Setup(x => x.Get()).Returns(MockEnvironment.Object).Verifiable();
        MockPlatformProvider
            .Setup(x => x.GetAsync(MockEnvironment.Object, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("unreachable"))
            .Verifiable();
        MockRegistry
            .Setup(x => x.GetPlatformAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MockPlatform.Object)
            .Verifiable();
        SetupReconciler(_ => ValueTask.FromResult(true));

        await Service.StartAsync(CancellationToken.None);
        await Calls[0].Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WhenThePlatformSettingsChange_ReconcilesEveryTeam()
    {
        SetupPlatform();
        SetupTeams(TeamId, OtherTeamId);
        SetupReconciler(_ => ValueTask.FromResult(true));

        await Service.StartAsync(CancellationToken.None);
        await Calls[1].Task.WaitAsync(Deadline);
        SignalChange();
        await Calls[3].Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None);

        Assert.Equal([TeamId, OtherTeamId, TeamId, OtherTeamId], ReconciledTeams.Take(4));
    }

    [Fact]
    public async Task ExecuteAsync_WhenATeamIsTriggered_ReconcilesOnlyThatTeam()
    {
        // The pass over every team lists no team; a team triggered after that pass has taken its request is
        // reconciled on its own.
        SetupPlatform();
        SetupTeams();
        var listed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MockTeamStore
            .Setup(x => x.GetPageAsync(It.IsAny<PageRequest>(), It.IsAny<CancellationToken>()))
            .Callback(() => listed.TrySetResult())
            .ReturnsAsync(new PagedResult<PersistedTeam> { Items = [], NextCursor = null })
            .Verifiable();
        SetupReconciler(_ => ValueTask.FromResult(true));
        SetupDescendants();

        await Service.StartAsync(CancellationToken.None);
        await listed.Task.WaitAsync(Deadline);
        Trigger.Trigger(OtherTeamId);
        await Calls[0].Task.WaitAsync(Deadline);
        await DescendantsRead.Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None);

        Assert.Equal([OtherTeamId], ReconciledTeams);
    }

    [Fact]
    public async Task ExecuteAsync_WhenATeamWithAChildIsTriggered_ReconcilesBoth()
    {
        SetupPlatform();
        var listed = SetupNoTeamsListed();
        SetupReconciler(_ => ValueTask.FromResult(true));
        SetupDescendants((TeamId, [ChildTeamId]));

        await Service.StartAsync(CancellationToken.None);
        await listed.Task.WaitAsync(Deadline);
        Trigger.Trigger(TeamId);
        await Calls[1].Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None);

        Assert.Equal([TeamId, ChildTeamId], ReconciledTeams);
    }

    [Fact]
    public async Task ExecuteAsync_WhenAParentAndItsChildAreTriggeredTogether_ReconcilesTheChildOnce()
    {
        // The pass over every team blocks on the parent, so both triggers coalesce into one request. The team
        // triggered last proves that the request has finished.
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconciled = Channel.CreateUnbounded<string>();
        MockReconciler
            .Setup(x => x.ReconcileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(
                (string teamId, CancellationToken cancellationToken) =>
                    ReconcileAfterReleaseAsync(
                        teamId,
                        started,
                        release,
                        reconciled.Writer,
                        cancellationToken
                    )
            )
            .Verifiable();
        SetupPlatform();
        SetupTeams(TeamId);
        SetupDescendants((TeamId, [ChildTeamId]));

        await Service.StartAsync(CancellationToken.None);
        await started.Task.WaitAsync(Deadline);
        Trigger.Trigger(TeamId);
        Trigger.Trigger(ChildTeamId);
        release.TrySetResult();

        var seen = new List<string>();
        while (seen.Count < 3)
        {
            seen.Add(await reconciled.Reader.ReadAsync().AsTask().WaitAsync(Deadline));
        }

        Trigger.Trigger(OtherTeamId);
        while (seen[^1] != OtherTeamId)
        {
            seen.Add(await reconciled.Reader.ReadAsync().AsTask().WaitAsync(Deadline));
        }

        await Service.StopAsync(CancellationToken.None);

        Assert.Equal(1, seen.Count(x => x == ChildTeamId));
    }

    [Fact]
    public async Task ExecuteAsync_WhenWalkingTheDescendantsFails_TriesTheTeamAgainAfterTheLease()
    {
        SetupPlatform();
        var listed = SetupNoTeamsListed();
        SetupReconciler(_ => ValueTask.FromResult(true));
        var walks = 0;
        var secondWalk = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        MockWalker
            .Setup(x =>
                x.WalkDescendantsAsync(
                    TeamId,
                    It.IsAny<Func<PersistedTeam, CancellationToken, ValueTask<bool>>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    string _,
                    Func<PersistedTeam, CancellationToken, ValueTask<bool>> _,
                    CancellationToken _
                ) =>
                {
                    if (Interlocked.Increment(ref walks) == 1)
                        return ValueTask.FromException(new InvalidOperationException("boom"));

                    secondWalk.TrySetResult();
                    return ValueTask.CompletedTask;
                }
            )
            .Verifiable();

        await Service.StartAsync(CancellationToken.None);
        await listed.Task.WaitAsync(Deadline);
        Trigger.Trigger(TeamId);
        await Calls[1].Task.WaitAsync(Deadline);
        await secondWalk.Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None);

        Assert.Equal([TeamId, TeamId], ReconciledTeams.Take(2));
    }

    [Fact]
    public async Task ExecuteAsync_WhenTheReconciliationIsUnsettled_TriesAgainAfterTheLease()
    {
        SetupPlatform();
        SetupTeams(TeamId);
        SetupReconciler(call => ValueTask.FromResult(call > 1));
        SetupDescendants();

        await Service.StartAsync(CancellationToken.None);
        await Calls[1].Task.WaitAsync(Deadline);
        await DescendantsRead.Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTriggersKeepComing_RetriesAnUnsettledTeamAtItsDeadline()
    {
        var timeProvider = new FakeTimeProvider(
            new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)
        );
        var lease = OpenIdOptions.Team.ReconciliationLeaseDuration;
        var reconciled = Channel.CreateUnbounded<string>();
        var acmeCalls = 0;
        MockReconciler
            .Setup(x => x.ReconcileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(
                (string teamId, CancellationToken _) =>
                {
                    // Each triggered pass moves the clock a quarter of the lease on the service's own loop, after its
                    // wait's timer is gone and before it reads the clock again, so the fourth pass ends exactly at the
                    // deadline.
                    if (teamId == OtherTeamId)
                        timeProvider.Advance(lease / 4);
                    var settled = teamId != TeamId || Interlocked.Increment(ref acmeCalls) > 1;
                    reconciled.Writer.TryWrite(teamId);
                    return ValueTask.FromResult(settled);
                }
            )
            .Verifiable();
        SetupPlatform();
        SetupTeams(TeamId);
        SetupDescendants();
        using var service = new TeamSettingsReconciliationService(
            MockRegistry.Object,
            MockPlatformProvider.Object,
            MockEnvironmentProvider.Object,
            MockStoreManagerFactory.Object,
            MockAmbientTenantAccessor.Object,
            MockReconciler.Object,
            MockWalker.Object,
            Queue,
            Options.Create(OpenIdOptions),
            timeProvider,
            CreateLooseMock<ILogger<TeamSettingsReconciliationService>>().Object
        );

        await service.StartAsync(CancellationToken.None);
        Assert.Equal(TeamId, await reconciled.Reader.ReadAsync().AsTask().WaitAsync(Deadline));

        // Each trigger arrives within the lease, and the clock reaches the deadline as the fourth trigger's pass ends.
        for (var i = 0; i < 4; i++)
        {
            Trigger.Trigger(OtherTeamId);
            Assert.Equal(
                OtherTeamId,
                await reconciled.Reader.ReadAsync().AsTask().WaitAsync(Deadline)
            );
        }

        // The deadline has passed, so the unsettled team is attempted again whatever the triggers did.
        var next = await reconciled.Reader.ReadAsync().AsTask().WaitAsync(Deadline);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(TeamId, next);
    }

    [Fact]
    public async Task ExecuteAsync_WhenManyTeamsAreTriggeredDuringAPass_ReconcilesEveryTriggeredTeam()
    {
        const int TriggeredTeamCount = 100;
        string[] triggered =
        [
            .. Enumerable.Range(0, TriggeredTeamCount).Select(i => $"team-{i:D3}"),
        ];
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconciled = Channel.CreateUnbounded<string>();
        MockReconciler
            .Setup(x => x.ReconcileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(
                (string teamId, CancellationToken cancellationToken) =>
                    ReconcileAfterReleaseAsync(
                        teamId,
                        started,
                        release,
                        reconciled.Writer,
                        cancellationToken
                    )
            )
            .Verifiable();
        SetupPlatform();
        SetupTeams(TeamId);
        SetupDescendants();

        await Service.StartAsync(CancellationToken.None);
        await started.Task.WaitAsync(Deadline);
        foreach (var teamId in triggered)
        {
            Trigger.Trigger(teamId);
        }

        release.TrySetResult();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (!seen.IsSupersetOf(triggered))
        {
            seen.Add(await reconciled.Reader.ReadAsync().AsTask().WaitAsync(Deadline));
        }

        await Service.StopAsync(CancellationToken.None);

        Assert.True(seen.IsSupersetOf(triggered));
    }

    [Fact]
    public async Task ExecuteAsync_WhenTheReconciliationFails_TriesAgainAfterTheLease()
    {
        SetupPlatform();
        SetupTeams(TeamId);
        SetupReconciler(call =>
            call > 1
                ? ValueTask.FromResult(true)
                : ValueTask.FromException<bool>(new InvalidOperationException("boom"))
        );
        SetupDescendants();

        await Service.StartAsync(CancellationToken.None);
        await Calls[1].Task.WaitAsync(Deadline);
        await DescendantsRead.Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None);
    }

    #endregion

    #region StopAsync Tests

    [Fact]
    public async Task StopAsync_BeforeThePlatformIsMaterialized_Completes()
    {
        // The host may run ExecuteAsync on another thread, so the stop waits until the service is waiting for the platform.
        var requested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        MockEnvironmentProvider.Setup(x => x.Get()).Returns(MockEnvironment.Object).Verifiable();
        MockPlatformProvider
            .Setup(x => x.GetAsync(MockEnvironment.Object, It.IsAny<CancellationToken>()))
            .Returns(
                (OpenIdEnvironment _, CancellationToken cancellationToken) =>
                {
                    requested.TrySetResult();
                    return WaitForeverAsync(cancellationToken);
                }
            )
            .Verifiable();

        await Service.StartAsync(CancellationToken.None);
        await requested.Task.WaitAsync(Deadline);
        await Service.StopAsync(CancellationToken.None).WaitAsync(Deadline);

        Assert.NotNull(Service.ExecuteTask);
        Assert.True(Service.ExecuteTask.IsCompletedSuccessfully);
    }

    #endregion

    #region Scaffolding

    private static async ValueTask<OpenIdPlatform> WaitForeverAsync(
        CancellationToken cancellationToken
    )
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException("The wait for the platform ended without a platform.");
    }

    // The reconciliation of the team TeamId blocks until the release, so a test triggers teams during a pass.
    private static async ValueTask<bool> ReconcileAfterReleaseAsync(
        string teamId,
        TaskCompletionSource started,
        TaskCompletionSource release,
        ChannelWriter<string> reconciled,
        CancellationToken cancellationToken
    )
    {
        if (teamId == TeamId)
        {
            started.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
        }

        await reconciled.WriteAsync(teamId, cancellationToken);
        return true;
    }

    // Replaces the source before it cancels the old one, so the producer never hands out a cancelled token again.
    private void SignalChange()
    {
        var previous = Changes;
        Changes = new CancellationTokenSource();
        previous.Cancel();
        previous.Dispose();
    }

    private void SetupPlatform()
    {
        SetupPlatformMembers();
        MockEnvironmentProvider.Setup(x => x.Get()).Returns(MockEnvironment.Object).Verifiable();
        MockPlatformProvider
            .Setup(x => x.GetAsync(MockEnvironment.Object, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MockPlatform.Object)
            .Verifiable();
    }

    private void SetupPlatformMembers()
    {
        MockSettingsProvider
            .Setup(x => x.GetChangeToken())
            .Returns(() => new CancellationChangeToken(Changes.Token))
            .Verifiable();
        MockPlatform
            .Setup(x => x.SettingsProvider)
            .Returns(MockSettingsProvider.Object)
            .Verifiable();
    }

    // Counts the calls and completes the call's completion source after choosing its result.
    private void SetupReconciler(Func<int, ValueTask<bool>> result) =>
        MockReconciler
            .Setup(x => x.ReconcileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(
                (string teamId, CancellationToken _) =>
                {
                    var call = Interlocked.Increment(ref _callCount);
                    ReconciledTeams.Add(teamId);
                    var outcome = result(call);
                    if (call <= Calls.Length)
                    {
                        Calls[call - 1].TrySetResult();
                    }

                    return outcome;
                }
            )
            .Verifiable();

    // The store lists the teams on one page, as it does for each unit of work.
    private void SetupTeams(params string[] teamIds)
    {
        MockStoreManagerFactory
            .Setup(x => x.CreateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MockStoreManager.Object)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.GetStore<ITeamStore>())
            .Returns(MockTeamStore.Object)
            .Verifiable();
        MockStoreManager.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask).Verifiable();
        MockTeamStore
            .Setup(x => x.GetPageAsync(It.IsAny<PageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new PagedResult<PersistedTeam>
                {
                    Items = [.. teamIds.Select(CreateTeam)],
                    NextCursor = null,
                }
            )
            .Verifiable();
    }

    // The pass over every team lists no team. The returned source completes once that page is listed, which is after
    // the pass has taken its request, so a team triggered then is reconciled on its own.
    private TaskCompletionSource SetupNoTeamsListed()
    {
        SetupTeams();
        var listed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MockTeamStore
            .Setup(x => x.GetPageAsync(It.IsAny<PageRequest>(), It.IsAny<CancellationToken>()))
            .Callback(() => listed.TrySetResult())
            .ReturnsAsync(new PagedResult<PersistedTeam> { Items = [], NextCursor = null })
            .Verifiable();
        return listed;
    }

    // The walker visits the given descendants for each team named, and none for any other team.
    private void SetupDescendants(params IEnumerable<(string TeamId, string[] DescendantIds)> teams)
    {
        var buffered = teams.ToArray();
        MockWalker
            .Setup(x =>
                x.WalkDescendantsAsync(
                    It.IsAny<string>(),
                    It.IsAny<Func<PersistedTeam, CancellationToken, ValueTask<bool>>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    string teamId,
                    Func<PersistedTeam, CancellationToken, ValueTask<bool>> visitAsync,
                    CancellationToken cancellationToken
                ) => WalkDescendantsAsync(buffered, teamId, visitAsync, cancellationToken)
            )
            .Verifiable();
    }

    private async ValueTask WalkDescendantsAsync(
        (string TeamId, string[] DescendantIds)[] teams,
        string teamId,
        Func<PersistedTeam, CancellationToken, ValueTask<bool>> visitAsync,
        CancellationToken cancellationToken
    )
    {
        DescendantsRead.TrySetResult();
        string[] descendantIds = [];
        foreach (var team in teams)
        {
            if (team.TeamId == teamId)
                descendantIds = team.DescendantIds;
        }

        foreach (var descendantId in descendantIds)
        {
            await visitAsync(CreateTeam(descendantId), cancellationToken);
        }
    }

    private static PersistedTeam CreateTeam(string teamId) =>
        new PersistedTeamBuilder { TeamId = teamId }.Build();

    #endregion
}
