// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NCode.Identity.OpenId.Core.Tests;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.OpenId.Teams;
using NCode.Identity.OpenId.Tenants;
using NCode.Identity.OpenId.Tenants.Keys;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Identity.Settings;
using NCode.Jose.Secrets;
using NCode.Mediator;
using Xunit;

namespace NCode.Identity.OpenId.Core.Tenants.Keys;

public sealed class TenantKeyReconciliationHandlerTests : BaseTests
{
    private const string TeamId = "platform";
    private const string OtherTeamId = "other-team";
    private const string FirstTenantId = "acme";
    private const string SecondTenantId = "globex";

    private static TenantKeySpecification Rs256 { get; } =
        new()
        {
            Algorithm = "RS256",
            Use = SecretKeyUses.Signature,
            SecretType = SecretKeyTypes.Rsa,
            KeySizeBits = 3072,
        };

    private static TenantKeySpecification Es256 { get; } =
        new()
        {
            Algorithm = "ES256",
            Use = SecretKeyUses.Signature,
            SecretType = SecretKeyTypes.Ecc,
            KeySizeBits = 256,
        };

    private static DateTimeOffset Now { get; } = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private OpenIdOptions OpenIdOptions { get; } = new();

    private Mock<ITenantKeyPolicy> MockPolicy { get; }
    private Mock<ITenantKeyRolloverPlanner> MockPlanner { get; }
    private Mock<IEffectiveSettingsResolver> MockEffectiveSettingsResolver { get; }
    private Mock<IStoreManagerFactory> MockStoreManagerFactory { get; }
    private Mock<IStoreManager> MockStoreManager { get; }
    private Mock<ITenantStore> MockTenantStore { get; }
    private Mock<IMediator> MockMediator { get; }
    private IReadOnlySettingCollection TeamSettings { get; }
    private IReadOnlySettingCollection PreviousTeamSettings { get; }
    private ServiceProvider ServiceProvider { get; }
    private TenantKeyReconciliationHandler Handler { get; }

    public TenantKeyReconciliationHandlerTests()
    {
        MockPolicy = CreateStrictMock<ITenantKeyPolicy>();
        MockPlanner = CreateStrictMock<ITenantKeyRolloverPlanner>();
        MockEffectiveSettingsResolver = CreateStrictMock<IEffectiveSettingsResolver>();
        MockStoreManagerFactory = CreateStrictMock<IStoreManagerFactory>();
        MockStoreManager = CreateStrictMock<IStoreManager>();
        MockTenantStore = CreateStrictMock<ITenantStore>();
        MockMediator = CreateStrictMock<IMediator>();

        TeamSettings = CreateStrictMock<IReadOnlySettingCollection>().Object;
        PreviousTeamSettings = CreateStrictMock<IReadOnlySettingCollection>().Object;

        ServiceProvider = new ServiceCollection()
            .AddScoped(_ => MockMediator.Object)
            .BuildServiceProvider();

        Handler = CreateHandler(CreateLooseMock<ILogger<TenantKeyReconciliationHandler>>().Object);
    }

    private TenantKeyReconciliationHandler CreateHandler(
        ILogger<TenantKeyReconciliationHandler> logger
    ) =>
        new(
            Options.Create(OpenIdOptions),
            MockPolicy.Object,
            MockPlanner.Object,
            MockEffectiveSettingsResolver.Object,
            MockStoreManagerFactory.Object,
            ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            new FakeTimeProvider(Now),
            logger
        );

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ServiceProvider.Dispose();
        }

        base.Dispose(disposing);
    }

    private OpenIdTenantKeyProvisioningOptions KeyProvisioning =>
        OpenIdOptions.Tenant.KeyProvisioning;

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_WhenATenantLacksAKeyItsSettingsUse_AnnouncesItsSettingsChange()
    {
        SetupLocalCustody();
        SetupSpecifications();
        SetupStoreManager();

        // Two pages, so the pass follows the cursor rather than stopping after the first page.
        SetupTenantPage(cursor: null, nextCursor: "next", FirstTenantId);
        SetupTenantPage(cursor: "next", nextCursor: null, SecondTenantId);

        // The first tenant lists RS256 and holds only a key that does not satisfy it; the second lists ES256 and holds a
        // key that satisfies it.
        var other = CreateSecret("other");
        var held = CreateSecret("held");
        SetupTenantSettings(FirstTenantId, ["RS256"]);
        SetupSecrets(FirstTenantId, [other]);
        SetupServingKey(Rs256, [other], false);
        SetupAnnouncement(FirstTenantId);
        SetupTenantSettings(SecondTenantId, ["ES256"]);
        SetupSecrets(SecondTenantId, [held]);
        SetupServingKey(Es256, [held], true);

        await Handler.HandleAsync(CreateCommand(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenATenantUsesNoConfiguredAlgorithm_DoesNotReadItsKeys()
    {
        SetupSpecifications();
        SetupStoreManager();
        SetupTenantPage(cursor: null, nextCursor: null, FirstTenantId);

        // PS256 is listed but not configured, so no key is needed. Strict mocks: no secrets setup, so reading the
        // tenant's keys would fail the test.
        SetupTenantSettings(FirstTenantId, ["PS256"]);

        await Handler.HandleAsync(CreateCommand(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenAnAnnouncementFails_ContinuesWithTheNextTenant()
    {
        SetupLocalCustody();
        SetupSpecifications();
        SetupStoreManager();
        SetupTenantPage(cursor: null, nextCursor: null, FirstTenantId, SecondTenantId);

        // Both tenants list RS256 and hold only a key that does not satisfy it.
        var other = CreateSecret("other");
        SetupServingKey(Rs256, [other], false);
        SetupTenantSettings(FirstTenantId, ["RS256"]);
        SetupSecrets(FirstTenantId, [other]);
        SetupAnnouncement(FirstTenantId, new InvalidOperationException("boom"));
        SetupTenantSettings(SecondTenantId, ["RS256"]);
        SetupSecrets(SecondTenantId, [other]);
        SetupAnnouncement(SecondTenantId);

        await Handler.HandleAsync(CreateCommand(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenATenantHoldsNoKey_LeavesItToItsFirstMaterialization()
    {
        SetupLocalCustody();
        SetupSpecifications();
        SetupStoreManager();
        SetupTenantPage(cursor: null, nextCursor: null, FirstTenantId, SecondTenantId);

        // Both tenants list RS256 and hold no key, one without any secrets and one with an empty collection. Strict
        // mocks: no announcement setup, so sending one, or testing a key that does not exist, fails the test.
        SetupTenantSettings(FirstTenantId, ["RS256"]);
        SetupSecrets(FirstTenantId, secrets: null);
        SetupTenantSettings(SecondTenantId, ["RS256"]);
        SetupSecrets(SecondTenantId, secrets: []);

        await Handler.HandleAsync(CreateCommand(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenTheChangeAddsNoAlgorithmATenantUses_DoesNotReadItsKeys()
    {
        SetupLocalCustody();
        SetupSpecifications();
        SetupStoreManager();
        SetupTenantPage(cursor: null, nextCursor: null, FirstTenantId);

        // The tenant uses RS256 under the current settings and used RS256 and ES256 under the previous ones, so the
        // change adds nothing it uses. The handler logs a tenant it cannot handle and continues, so a strict logger
        // without setups fails the test when the handler reads the tenant's keys.
        SetupTenantSettings(FirstTenantId, ["RS256"]);
        SetupTenantSettings(PreviousTeamSettings, FirstTenantId, ["RS256", "ES256"]);
        var handler = CreateHandler(
            CreateStrictMock<ILogger<TenantKeyReconciliationHandler>>().Object
        );

        await handler.HandleAsync(CreateCommandWithPreviousSettings(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenTheChangeAddsAnAlgorithmATenantUses_AnnouncesItsSettingsChange()
    {
        SetupLocalCustody();
        SetupSpecifications();
        SetupStoreManager();
        SetupTenantPage(cursor: null, nextCursor: null, FirstTenantId);

        // The tenant uses RS256 under the current settings and used PS256 under the previous ones, and holds only a key
        // that does not satisfy RS256.
        var other = CreateSecret("other");
        SetupTenantSettings(FirstTenantId, ["RS256"]);
        SetupTenantSettings(PreviousTeamSettings, FirstTenantId, ["PS256"]);
        SetupSecrets(FirstTenantId, [other]);
        SetupServingKey(Rs256, [other], false);
        SetupAnnouncement(FirstTenantId);

        await Handler.HandleAsync(CreateCommandWithPreviousSettings(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenATenantsCustodyChangedWithTheSameAlgorithms_AnnouncesItsSettingsChange()
    {
        SetupLocalCustody();
        SetupSpecifications();
        SetupStoreManager();
        SetupTenantPage(cursor: null, nextCursor: null, FirstTenantId);

        // The tenant used RS256 under the previous settings and uses it under the current ones, but under the current
        // ones its keys are held by a remote key provider, and the key it holds is a local one that does not satisfy
        // that custody.
        var other = CreateSecret("other");
        var current = SetupTenantSettings(FirstTenantId, ["RS256"]);
        SetupTenantSettings(PreviousTeamSettings, FirstTenantId, ["RS256"]);
        SetupCustody(current, "aws-kms");
        SetupSecrets(FirstTenantId, [other]);
        SetupServingKey(Rs256 with { RemoteKeyProvider = "aws-kms" }, [other], false);
        SetupAnnouncement(FirstTenantId);

        await Handler.HandleAsync(CreateCommandWithPreviousSettings(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenATenantHoldsKeysOfItsCustody_DoesNotAnnounceIt()
    {
        SetupSpecifications();
        SetupStoreManager();
        SetupTenantPage(cursor: null, nextCursor: null, FirstTenantId);

        // The tenant's keys are held by a remote key provider, and the key it holds serves RS256 in that custody. No
        // announcement is set up on the strict mediator, so sending one fails the test.
        var held = CreateSecret("held");
        var current = SetupTenantSettings(FirstTenantId, ["RS256"]);
        SetupCustody(current, "aws-kms");
        SetupSecrets(FirstTenantId, [held]);
        SetupServingKey(Rs256 with { RemoteKeyProvider = "aws-kms" }, [held], true);

        await Handler.HandleAsync(CreateCommand(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenTheCustodyAndTheAlgorithmsAreUnchanged_DoesNotReadItsKeys()
    {
        SetupSpecifications();
        SetupStoreManager();
        SetupTenantPage(cursor: null, nextCursor: null, FirstTenantId);

        // The tenant used RS256 in the same custody before the change, so it was reconciled with it already. The
        // handler logs a tenant it cannot handle and continues, so a strict logger without setups fails the test when
        // the handler reads the tenant's keys.
        var current = SetupTenantSettings(FirstTenantId, ["RS256"]);
        var previous = SetupTenantSettings(PreviousTeamSettings, FirstTenantId, ["RS256"]);
        SetupCustody(current, "aws-kms");
        SetupCustody(previous, "aws-kms");
        var handler = CreateHandler(
            CreateStrictMock<ILogger<TenantKeyReconciliationHandler>>().Object
        );

        await handler.HandleAsync(CreateCommandWithPreviousSettings(), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_ReadsOnlyTheTeamsTenants()
    {
        SetupSpecifications();
        SetupStoreManager();

        // Strict mocks: only the other team's page is set up, so reading the first team's tenants fails the test.
        SetupTeamTenantPage(OtherTeamId, cursor: null, nextCursor: null, SecondTenantId);
        SetupTenantSettings(SecondTenantId, ["PS256"]);

        await Handler.HandleAsync(
            new ReconcileTeamSettingsCommand(OtherTeamId, TeamSettings),
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_WhenProvisioningIsDisabled_ReadsNoTenant()
    {
        // Every mock is strict with no setup: resolving the specifications or reading a tenant fails the test.
        KeyProvisioning.Enabled = false;

        await Handler.HandleAsync(CreateCommand(), CancellationToken.None);
    }

    #endregion

    #region Scaffolding

    private static bool IsTenantDocument(JsonElement element, string tenantId) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty("tenant", out var value)
        && value.GetString() == tenantId;

    private ReconcileTeamSettingsCommand CreateCommand() => new(TeamId, TeamSettings);

    private ReconcileTeamSettingsCommand CreateCommandWithPreviousSettings() =>
        new(TeamId, TeamSettings) { PreviousSettings = PreviousTeamSettings };

    private void SetupSpecifications() =>
        MockPolicy
            .Setup(x => x.ResolveSpecifications(KeyProvisioning))
            .Returns(
                new TenantKeySpecificationResolution
                {
                    Specifications = [Rs256, Es256],
                    Errors = [],
                }
            )
            .Verifiable();

    private void SetupStoreManager()
    {
        MockStoreManagerFactory
            .Setup(x => x.CreateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MockStoreManager.Object)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.GetStore<ITenantStore>())
            .Returns(MockTenantStore.Object)
            .Verifiable();
        MockStoreManager.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask).Verifiable();
    }

    private void SetupTenantPage(string? cursor, string? nextCursor, params string[] tenantIds) =>
        SetupTeamTenantPage(TeamId, cursor, nextCursor, tenantIds);

    private void SetupTeamTenantPage(
        string teamId,
        string? cursor,
        string? nextCursor,
        params string[] tenantIds
    ) =>
        MockTenantStore
            .Setup(x =>
                x.GetSettingsPageAsync(
                    teamId,
                    It.Is<PageRequest>(page => page.Cursor == cursor && page.Limit == 100),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new PagedResult<PersistedTenantSettings>
                {
                    Items = [.. tenantIds.Select(CreateTenantSettings)],
                    NextCursor = nextCursor,
                }
            )
            .Verifiable();

    private static PersistedTenantSettings CreateTenantSettings(string tenantId) =>
        new PersistedTenantBuilder
        {
            TenantId = tenantId,
            Settings = JsonElement.Parse($$"""{"tenant":"{{tenantId}}"}"""),
        }.BuildSettings();

    private IReadOnlySettingCollection SetupTenantSettings(string tenantId, string[] algorithms) =>
        SetupTenantSettings(TeamSettings, tenantId, algorithms);

    private IReadOnlySettingCollection SetupTenantSettings(
        IReadOnlySettingCollection teamSettings,
        string tenantId,
        string[] algorithms
    )
    {
        var settings = CreateSettings(algorithms);
        MockEffectiveSettingsResolver
            .Setup(x =>
                x.Resolve(
                    teamSettings,
                    OpenIdSettingScopes.Tenant,
                    It.Is<JsonElement>(e => IsTenantDocument(e, tenantId))
                )
            )
            .Returns(settings)
            .Verifiable();
        return settings;
    }

    // A tenant whose settings name no remote key provider holds its keys in the server's store, so its provisioned
    // keys are the configured ones; a test that gives a tenant another custody sets up its own settings.
    private void SetupLocalCustody() =>
        MockPolicy
            .Setup(x =>
                x.ForTenant(
                    It.IsAny<IReadOnlyList<TenantKeySpecification>>(),
                    It.IsAny<IReadOnlySettingCollection>()
                )
            )
            .Returns(
                (
                    IReadOnlyList<TenantKeySpecification> specifications,
                    IReadOnlySettingCollection _
                ) => specifications
            )
            .Verifiable();

    // The tenant holds its keys in the custody of the provider that its effective settings name.
    private void SetupCustody(IReadOnlySettingCollection settings, string provider) =>
        MockPolicy
            .Setup(x => x.ForTenant(It.IsAny<IReadOnlyList<TenantKeySpecification>>(), settings))
            .Returns(
                (
                    IReadOnlyList<TenantKeySpecification> specifications,
                    IReadOnlySettingCollection _
                ) =>
                    [
                        .. specifications.Select(specification =>
                            specification with
                            {
                                RemoteKeyProvider = provider,
                            }
                        ),
                    ]
            )
            .Verifiable();

    private void SetupServingKey(
        TenantKeySpecification specification,
        PersistedSecret[] held,
        bool hasServingKey
    ) =>
        MockPlanner
            .Setup(x =>
                x.HasServingKey(
                    specification,
                    It.Is<IReadOnlyCollection<PersistedSecret>>(secrets =>
                        secrets.SequenceEqual(held)
                    ),
                    Now
                )
            )
            .Returns(hasServingKey)
            .Verifiable();

    private void SetupSecrets(string tenantId, IReadOnlyCollection<PersistedSecret>? secrets)
    {
        var tenantSecrets = secrets is null
            ? null
            : new PersistedTenantBuilder { TenantId = tenantId, Secrets = secrets }.BuildSecrets();
        MockTenantStore
            .Setup(x => x.GetSecretsOrDefaultAsync(tenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tenantSecrets)
            .Verifiable();
    }

    private void SetupAnnouncement(string tenantId, Exception? failure = null)
    {
        var setup = MockMediator.Setup(x =>
            x.SendAsync(
                It.Is<TenantChangedCommand>(command =>
                    command.TenantId == tenantId && command.SettingsChanged
                ),
                It.IsAny<CancellationToken>()
            )
        );

        if (failure is null)
        {
            setup.Returns(ValueTask.CompletedTask).Verifiable();
        }
        else
        {
            setup.ThrowsAsync(failure).Verifiable();
        }
    }

    private IReadOnlySettingCollection CreateSettings(string[] algorithms)
    {
        // The tenant lists its algorithms under one setting only; every other lookup finds nothing.
        object? value = algorithms.ToList();
        var mockSettings = CreateLooseMock<ISettingCollection>();
        mockSettings
            .Setup(x =>
                x.TryGetValue(OpenIdSettingNames.IdTokenSigningAlgValuesSupported, out value)
            )
            .Returns(true);
        return mockSettings.Object;
    }

    private static PersistedSecret CreateSecret(string secretId) =>
        new PersistedSecretBuilder
        {
            SecretId = secretId,
            SecretType = SecretKeyTypes.Ecc,
            SecretEncoding = SecretEncodings.Pkcs8,
        }.Build();

    #endregion
}
