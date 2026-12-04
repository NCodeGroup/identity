// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using NCode.Buffers;
using NCode.Identity.Cryptography;
using NCode.Identity.OpenId;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Environments;
using NCode.Identity.OpenId.Management;
using NCode.Identity.OpenId.Management.Authorization;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.OpenId.Tenants;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Identity.Secrets.Persistence.Protection;
using NCode.Identity.Server.DevelopmentEnvironment;
using NCode.Identity.Settings;
using Xunit;

namespace NCode.Identity.Server.Tests;

public class BootstrapAdminSeedHandlerTests : SecretProtectionTestBase
{
    private const string ClientId = "bootstrap-admin";
    private const string ClientSecret = "secret-value";
    private const string WorkloadTenantId = "default";
    private const string SecretText = "bootstrap-secret-value";
    private const string GeneratedSecretId = "generated-secret-id";
    private const string StaleSecretId = "stale-secret-id";
    private const string BootstrapPrincipalId = "bootstrap-principal";

    // The option holds the Base64Url of the secret's UTF-8 bytes.
    private static string EncodedSecret { get; } =
        BinaryTextEncoding.EncodeToString(
            SecureEncoding.UTF8.GetBytes(SecretText),
            BinaryTextFormat.Base64UrlStrict
        );

    private BootstrapAdminSeedHandler CreateHandler(
        BootstrapAdminOptions bootstrapOptions,
        SeededClientValidator? seededClientValidator = null
    )
    {
        // Strict mocks: none of these collaborators are touched on the no-op guard paths.
        var mockClientSecretIssuer = CreateStrictMock<IClientSecretIssuer>();
        var mockSecretProtectorProvider = CreateStrictMock<ISecretProtectorProvider>();
        var mockCryptoService = CreateStrictMock<ICryptoService>();
        var mockLogger = CreateLooseMock<ILogger<BootstrapAdminSeedHandler>>();

        return new BootstrapAdminSeedHandler(
            Options.Create(bootstrapOptions),
            mockClientSecretIssuer.Object,
            mockSecretProtectorProvider.Object,
            mockCryptoService.Object,
            TimeProvider.System,
            seededClientValidator ?? CreateStrictSeededClientValidator(),
            mockLogger.Object
        );
    }

    private BootstrapAdminSeedHandler CreateHandler(
        BootstrapAdminOptions bootstrapOptions,
        ServiceProvider secretServices,
        SeededClientValidator? seededClientValidator = null,
        IClientSecretIssuer? clientSecretIssuer = null
    )
    {
        // The real generator and protector provider, because the generator's ImportSharedSecretVerifier takes a span that
        // a Moq mock cannot set up; by default no method keys from its secret. The crypto service hands out the id of the
        // one secret that the seed path creates.
        var mockCryptoService = CreateStrictMock<ICryptoService>();
        mockCryptoService
            .Setup(x => x.GenerateKey(16, BinaryEncodings.Base64Url))
            .Returns(GeneratedSecretId)
            .Verifiable();
        var mockLogger = CreateLooseMock<ILogger<BootstrapAdminSeedHandler>>();

        return new BootstrapAdminSeedHandler(
            Options.Create(bootstrapOptions),
            clientSecretIssuer
                ?? new TestClientSecretIssuer(
                    secretServices.GetRequiredService<ISecretGenerator>()
                ),
            secretServices.GetRequiredService<ISecretProtectorProvider>(),
            mockCryptoService.Object,
            TimeProvider.System,
            seededClientValidator ?? CreateStrictSeededClientValidator(),
            mockLogger.Object
        );
    }

    // Strict mocks: none of the validator's collaborators is touched unless the seed reaches the check.
    private SeededClientValidator CreateStrictSeededClientValidator() =>
        new(
            CreateStrictMock<ISettingSerializer>().Object,
            CreateStrictMock<IOpenIdEnvironmentProvider>().Object,
            CreateStrictMock<IEffectiveSettingsResolver>().Object,
            CreateStrictMock<IClientCoherenceValidator>().Object
        );

    // A validator that accepts the client the seed creates: its settings are valid and no coherence rule refuses them.
    private SeededClientValidator CreateAcceptingSeededClientValidator()
    {
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var mockEnvironment = CreateLooseMock<OpenIdEnvironment>();
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(jsonOptions);
        var mockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        mockEnvironmentProvider.Setup(x => x.Get()).Returns(mockEnvironment.Object).Verifiable();

        var mockSettingSerializer = CreateStrictMock<ISettingSerializer>();
        mockSettingSerializer
            .Setup(x =>
                x.ValidateSettings(It.IsAny<JsonElement>(), OpenIdSettingScopes.Client, jsonOptions)
            )
            .Returns([])
            .Verifiable();

        var platform = CreateLooseMock<ISettingCollection>().Object;
        var tenantSettings = CreateLooseMock<ISettingCollection>().Object;
        var mockResolver = CreateStrictMock<IEffectiveSettingsResolver>();
        mockResolver
            .Setup(x => x.ResolveTeamAsync("platform", It.IsAny<CancellationToken>()))
            .ReturnsAsync(platform)
            .Verifiable();
        mockResolver
            .Setup(x => x.Resolve(platform, OpenIdSettingScopes.Tenant, It.IsAny<JsonElement>()))
            .Returns(tenantSettings)
            .Verifiable();

        var mockValidator = CreateStrictMock<IClientCoherenceValidator>();
        mockValidator
            .Setup(x => x.Validate(tenantSettings, It.IsAny<JsonElement>()))
            .Returns([])
            .Verifiable();

        return new SeededClientValidator(
            mockSettingSerializer.Object,
            mockEnvironmentProvider.Object,
            mockResolver.Object,
            mockValidator.Object
        );
    }

    private SeedTenantCommand CreateCommand(
        string tenantId,
        TenantPlane plane,
        IStoreManager? storeManager = null
    )
    {
        // Strict mock: the store manager is untouched on the guard paths under test.
        storeManager ??= CreateStrictMock<IStoreManager>().Object;

        var persistedTenant = new PersistedTenantBuilder { TenantId = tenantId }.Build();

        return new SeedTenantCommand(
            new TenantSeedContext
            {
                Tenant = persistedTenant,
                Plane = plane,
                StoreManager = storeManager,
            }
        );
    }

    private IStoreManager CreateStoreManager(
        IClientStore clientStore,
        IRoleAssignmentStore? roleAssignmentStore = null
    )
    {
        var mockStoreManager = CreateStrictMock<IStoreManager>();
        mockStoreManager.Setup(x => x.GetStore<IClientStore>()).Returns(clientStore).Verifiable();
        if (roleAssignmentStore is not null)
        {
            mockStoreManager
                .Setup(x => x.GetStore<IRoleAssignmentStore>())
                .Returns(roleAssignmentStore)
                .Verifiable();
        }

        return mockStoreManager.Object;
    }

    // The seed reads the assignments at the platform node in the tenant's scope. A strict store without an AddAsync
    // setup refuses an assignment that would be written.
    private Mock<IRoleAssignmentStore> CreateRoleAssignmentStore(
        IReadOnlyList<PersistedRoleAssignment> existing,
        Action<PersistedRoleAssignment>? onAdd = null
    )
    {
        var mockStore = CreateStrictMock<IRoleAssignmentStore>();
        mockStore
            .Setup(x =>
                x.GetByResourceAsync(
                    ResourceNodeTypes.Platform,
                    OpenIdConstants.PlatformResourceId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(existing)
            .Verifiable();
        if (onAdd is not null)
        {
            mockStore
                .Setup(x =>
                    x.AddAsync(It.IsAny<PersistedRoleAssignment>(), It.IsAny<CancellationToken>())
                )
                .Callback(
                    (PersistedRoleAssignment assignment, CancellationToken _) => onAdd(assignment)
                )
                .Returns(ValueTask.CompletedTask)
                .Verifiable();
        }

        return mockStore;
    }

    private static PersistedRoleAssignment CreatePlatformAssignment(
        string roleName,
        string principalId
    ) =>
        new()
        {
            TenantId = WorkloadTenantId,
            AssignmentId = "existing-assignment",
            PrincipalId = principalId,
            RoleName = roleName,
            ResourceType = ResourceNodeTypes.Platform,
            ResourceId = OpenIdConstants.PlatformResourceId,
            ConcurrencyToken = string.Empty,
        };

    private static void AssertIsGlobalAdminAtThePlatform(PersistedRoleAssignment? assignment)
    {
        Assert.NotNull(assignment);
        Assert.Equal(WorkloadTenantId, assignment.TenantId);
        Assert.Equal(BootstrapPrincipalId, assignment.PrincipalId);
        Assert.Equal(BuiltInRoles.GlobalAdmin, assignment.RoleName);
        Assert.Equal(ResourceNodeTypes.Platform, assignment.ResourceType);
        Assert.Equal(OpenIdConstants.PlatformResourceId, assignment.ResourceId);
        Assert.Equal(GeneratedSecretId, assignment.AssignmentId);
    }

    private static BootstrapAdminOptions CreateConfiguredOptions() =>
        new()
        {
            ClientId = ClientId,
            ClientSecret = EncodedSecret,
            TenantId = WorkloadTenantId,
        };

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_WhenNotConfigured_DoesNothing()
    {
        var handler = CreateHandler(new BootstrapAdminOptions());

        await handler.HandleAsync(
            CreateCommand(WorkloadTenantId, TenantPlane.Workload),
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_WhenNoTenantIsNamed_DoesNothing()
    {
        var handler = CreateHandler(
            new BootstrapAdminOptions { ClientId = ClientId, ClientSecret = ClientSecret }
        );

        await handler.HandleAsync(CreateCommand("root", TenantPlane.Root), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenTenantDoesNotMatchConfiguredTarget_DoesNothing()
    {
        var handler = CreateHandler(
            new BootstrapAdminOptions
            {
                ClientId = ClientId,
                ClientSecret = ClientSecret,
                TenantId = "tenant-a",
            }
        );

        await handler.HandleAsync(
            CreateCommand("tenant-b", TenantPlane.Workload),
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_WhenClientIsNew_SeedsItWithTheSecretProtectedUnderTheTenantsMasterKey()
    {
        var owner = SecretOwner.ForTenant(WorkloadTenantId);
        var secretServices = CreateSecretServices(owner);
        var handler = CreateHandler(
            CreateConfiguredOptions(),
            secretServices,
            CreateAcceptingSeededClientValidator()
        );

        PersistedClient? addedClient = null;
        PersistedRoleAssignment? addedAssignment = null;
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<PersistedClient?>((PersistedClient?)null))
            .Verifiable();
        // The store assigns the client's principal identifier when it adds the client.
        mockClientStore
            .Setup(x => x.AddAsync(It.IsAny<PersistedClient>(), It.IsAny<CancellationToken>()))
            .Callback(
                (PersistedClient client, CancellationToken _) =>
                {
                    client.PrincipalId = BootstrapPrincipalId;
                    addedClient = client;
                }
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        var mockAssignmentStore = CreateRoleAssignmentStore(
            [],
            assignment => addedAssignment = assignment
        );

        await handler.HandleAsync(
            CreateCommand(
                WorkloadTenantId,
                TenantPlane.Workload,
                CreateStoreManager(mockClientStore.Object, mockAssignmentStore.Object)
            ),
            CancellationToken.None
        );

        Assert.NotNull(addedClient);
        Assert.Equal(WorkloadTenantId, addedClient.TenantId);
        Assert.Equal(ClientId, addedClient.ClientId);
        AssertIsGlobalAdminAtThePlatform(addedAssignment);
        var secret = Assert.Single(addedClient.Secrets.Value);
        await AssertSecretIsVerifierUnderTenantAsync(
            secretServices,
            owner,
            secret,
            GeneratedSecretId,
            SecretText,
            CancellationToken.None
        );
    }

    [Theory]
    [InlineData("client_secret_basic", false)]
    [InlineData("client_secret_jwt", true)]
    public async Task HandleAsync_WhenClientExists_ReplacesItsSecretUnderTheTenantsMasterKey(
        string tokenEndpointAuthMethod,
        bool usesClientSecretAsKey
    )
    {
        // The refreshed secret's form follows the method the client is registered for, which an operator may set to
        // another method than the seeded one. See ADR-1391.
        var owner = SecretOwner.ForTenant(WorkloadTenantId);
        var secretServices = CreateSecretServices(owner);
        var clientSettings = JsonElement.Parse(
            $"{{\"token_endpoint_auth_method\":\"{tokenEndpointAuthMethod}\"}}"
        );
        var issuer = new TestClientSecretIssuer(
            secretServices.GetRequiredService<ISecretGenerator>(),
            usesClientSecretAsKey ? [tokenEndpointAuthMethod] : []
        )
        {
            ResolvedMethod = tokenEndpointAuthMethod,
        };
        var handler = CreateHandler(
            CreateConfiguredOptions(),
            secretServices,
            clientSecretIssuer: issuer
        );

        // The handler reads the client's settings; it works on the client's secrets through the store.
        var existingClient = new PersistedClientBuilder
        {
            TenantId = WorkloadTenantId,
            ClientId = ClientId,
            PrincipalId = BootstrapPrincipalId,
            Settings = clientSettings,
        }.Build();
        var staleSecret = new PersistedSecretBuilder
        {
            SecretId = StaleSecretId,
            KeySizeBits = 8,
            EncodedValue = "nce1.stale",
        }.Build();
        var existingSecrets = new PersistedClientBuilder
        {
            TenantId = WorkloadTenantId,
            ClientId = ClientId,
            Secrets = [staleSecret],
        }.BuildSecrets();

        PersistedSecret? addedSecret = null;
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<PersistedClient?>(existingClient))
            .Verifiable();
        mockClientStore
            .Setup(x => x.GetSecretsOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<PersistedClientSecrets?>(existingSecrets))
            .Verifiable();
        mockClientStore
            .Setup(x => x.RemoveSecretAsync(ClientId, StaleSecretId, It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<bool>(true))
            .Verifiable();
        mockClientStore
            .Setup(x =>
                x.AddSecretAsync(
                    ClientId,
                    It.IsAny<PersistedSecret>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(
                (string _, PersistedSecret secret, CancellationToken _) => addedSecret = secret
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        PersistedRoleAssignment? addedAssignment = null;
        var mockAssignmentStore = CreateRoleAssignmentStore(
            [],
            assignment => addedAssignment = assignment
        );

        await handler.HandleAsync(
            CreateCommand(
                WorkloadTenantId,
                TenantPlane.Workload,
                CreateStoreManager(mockClientStore.Object, mockAssignmentStore.Object)
            ),
            CancellationToken.None
        );

        var resolvedSettings = Assert.Single(issuer.ResolvedClientSettings);
        Assert.Equal(clientSettings.GetRawText(), resolvedSettings.GetRawText());
        Assert.Equal([tokenEndpointAuthMethod], issuer.IssuedMethods);
        AssertIsGlobalAdminAtThePlatform(addedAssignment);
        Assert.NotNull(addedSecret);
        if (usesClientSecretAsKey)
        {
            await AssertSecretIsProtectedUnderTenantAsync(
                secretServices,
                owner,
                addedSecret,
                GeneratedSecretId,
                SecretText,
                CancellationToken.None
            );
        }
        else
        {
            await AssertSecretIsVerifierUnderTenantAsync(
                secretServices,
                owner,
                addedSecret,
                GeneratedSecretId,
                SecretText,
                CancellationToken.None
            );
        }
    }

    [Theory]
    [InlineData(BuiltInRoles.GlobalAdmin, BootstrapPrincipalId, false)]
    [InlineData(BuiltInRoles.TeamAdmin, BootstrapPrincipalId, true)]
    [InlineData(BuiltInRoles.GlobalAdmin, "another-principal", true)]
    public async Task HandleAsync_WhenClientExists_AssignsGlobalAdminOnlyWhenItIsNotAlreadyHeld(
        string heldRole,
        string holderId,
        bool expectsAssignment
    )
    {
        var owner = SecretOwner.ForTenant(WorkloadTenantId);
        var secretServices = CreateSecretServices(owner);
        var issuer = new TestClientSecretIssuer(
            secretServices.GetRequiredService<ISecretGenerator>()
        )
        {
            ResolvedMethod = "client_secret_basic",
        };
        var handler = CreateHandler(
            CreateConfiguredOptions(),
            secretServices,
            clientSecretIssuer: issuer
        );

        var existingClient = new PersistedClientBuilder
        {
            TenantId = WorkloadTenantId,
            ClientId = ClientId,
            PrincipalId = BootstrapPrincipalId,
        }.Build();
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<PersistedClient?>(existingClient))
            .Verifiable();
        mockClientStore
            .Setup(x => x.GetSecretsOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<PersistedClientSecrets?>((PersistedClientSecrets?)null))
            .Verifiable();
        mockClientStore
            .Setup(x =>
                x.AddSecretAsync(
                    ClientId,
                    It.IsAny<PersistedSecret>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        // A strict store without an AddAsync setup refuses a duplicate of the assignment the client already holds.
        PersistedRoleAssignment? addedAssignment = null;
        var mockAssignmentStore = CreateRoleAssignmentStore(
            [CreatePlatformAssignment(heldRole, holderId)],
            expectsAssignment ? assignment => addedAssignment = assignment : null
        );

        await handler.HandleAsync(
            CreateCommand(
                WorkloadTenantId,
                TenantPlane.Workload,
                CreateStoreManager(mockClientStore.Object, mockAssignmentStore.Object)
            ),
            CancellationToken.None
        );

        if (expectsAssignment)
        {
            AssertIsGlobalAdminAtThePlatform(addedAssignment);
        }
        else
        {
            Assert.Null(addedAssignment);
        }
    }

    [Fact]
    public async Task HandleAsync_WhenTheClientWouldBeIncoherent_ThrowsWithoutStoringIt()
    {
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var mockEnvironment = CreateLooseMock<OpenIdEnvironment>();
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(jsonOptions);
        var mockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        mockEnvironmentProvider.Setup(x => x.Get()).Returns(mockEnvironment.Object).Verifiable();

        var mockSettingSerializer = CreateStrictMock<ISettingSerializer>();
        mockSettingSerializer
            .Setup(x =>
                x.ValidateSettings(It.IsAny<JsonElement>(), OpenIdSettingScopes.Client, jsonOptions)
            )
            .Returns([])
            .Verifiable();

        var platform = CreateLooseMock<ISettingCollection>().Object;
        var tenantSettings = CreateLooseMock<ISettingCollection>().Object;
        var mockResolver = CreateStrictMock<IEffectiveSettingsResolver>();
        mockResolver
            .Setup(x => x.ResolveTeamAsync("platform", It.IsAny<CancellationToken>()))
            .ReturnsAsync(platform)
            .Verifiable();
        mockResolver
            .Setup(x => x.Resolve(platform, OpenIdSettingScopes.Tenant, It.IsAny<JsonElement>()))
            .Returns(tenantSettings)
            .Verifiable();

        var mockValidator = CreateStrictMock<IClientCoherenceValidator>();
        mockValidator
            .Setup(x => x.Validate(tenantSettings, It.IsAny<JsonElement>()))
            .Returns([
                new ClientCoherenceViolation(
                    OpenIdSettingNames.TokenEndpointAuthMethod,
                    "client_secret_basic",
                    OpenIdSettingNames.TokenEndpointAuthMethodsSupported
                ),
            ])
            .Verifiable();

        var handler = CreateHandler(
            new BootstrapAdminOptions
            {
                ClientId = ClientId,
                ClientSecret = ClientSecret,
                TenantId = WorkloadTenantId,
            },
            new SeededClientValidator(
                mockSettingSerializer.Object,
                mockEnvironmentProvider.Object,
                mockResolver.Object,
                mockValidator.Object
            )
        );

        // No AddAsync setup: the strict store refuses a client that would be stored. The strict secret generator and
        // protector provider have no setup either, because the tenant's master key is loaded and the secret is imported
        // only after the client is accepted.
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();
        var mockStoreManager = CreateStrictMock<IStoreManager>();
        mockStoreManager
            .Setup(x => x.GetStore<IClientStore>())
            .Returns(mockClientStore.Object)
            .Verifiable();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.HandleAsync(
                CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
                CancellationToken.None
            )
        );

        Assert.Contains("'bootstrap-admin'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("client_secret_basic", exception.Message, StringComparison.Ordinal);
    }

    #endregion
}
