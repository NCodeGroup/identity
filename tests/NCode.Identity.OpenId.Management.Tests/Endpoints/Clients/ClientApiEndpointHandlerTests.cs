// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NCode.Buffers;
using NCode.Identity.Cryptography;
using NCode.Identity.Events.Audit;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.OutboundHttp;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Environments;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Management.Auditing;
using NCode.Identity.OpenId.Management.Authorization;
using NCode.Identity.OpenId.Management.Clients;
using NCode.Identity.OpenId.Management.Contracts;
using NCode.Identity.OpenId.Management.Contracts.Clients;
using NCode.Identity.OpenId.Management.Contracts.Secrets;
using NCode.Identity.OpenId.Management.ControlPlane;
using NCode.Identity.OpenId.Management.Endpoints.Secrets;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Persistence.Tenants;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.OpenId.Tenants;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Identity.Secrets.Persistence.Protection;
using NCode.Identity.Settings;
using NCode.Jose;
using NCode.Jose.Algorithms;
using NCode.Jose.JsonWebKeys;
using NCode.Secrets;
using NCode.Secrets.KeyMaterial;
using NCode.Secrets.KeyTypes;
using NCode.Secrets.RemoteKeys;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

namespace NCode.Identity.OpenId.Management.Endpoints.Clients;

public sealed class ClientApiEndpointHandlerTests : IAsyncLifetime
{
    private const string TenantId = "tenant-1";
    private const string ClientId = "client-1";

    private MockRepository MockRepository { get; }
    private Mock<IControlPlanePrincipalDirectory> MockPrincipalDirectory { get; }
    private Mock<IStoreManagerFactory> MockStoreManagerFactory { get; }
    private Mock<IStoreManager> MockStoreManager { get; }
    private Mock<IClientStore> MockClientStore { get; }
    private Mock<IAuthorizationService> MockAuthorizationService { get; }
    private Mock<ISecretGenerator> MockSecretGenerator { get; }
    private Mock<IClientKeyImporter> MockClientKeyImporter { get; }
    private Mock<ISecretPublicKeyConverter> MockSecretPublicKeyConverter { get; }
    private Mock<ISecretProtectorProvider> MockSecretProtectorProvider { get; }
    private Mock<IClientValidator> MockClientValidator { get; }
    private Mock<ISecretValidator> MockSecretValidator { get; }
    private Mock<ICryptoService> MockCryptoService { get; }
    private Mock<ISettingSerializer> MockSettingSerializer { get; }
    private Mock<ISettingScopeCollectionProvider> MockSettingScopeCollectionProvider { get; }
    private Mock<IEffectiveSettingsResolver> MockEffectiveSettingsResolver { get; }
    private Mock<IClientCoherenceValidator> MockClientCoherenceValidator { get; }
    private Mock<IClientCoherenceReporter> MockClientCoherenceReporter { get; }
    private Mock<IClientSecretIssuer> MockClientSecretIssuer { get; }
    private Mock<ITenantStore> MockTenantStore { get; }
    private Mock<ITeamStore> MockTeamStore { get; }
    private Mock<IResourceOwnershipService> MockResourceOwnershipService { get; }
    private Mock<IManagementAuditRecorder> MockManagementAuditRecorder { get; }
    private Mock<IHostManagedClientPolicy> MockHostManagedClientPolicy { get; }
    private Mock<IOutboundHostChecker> MockOutboundHostChecker { get; }
    private Mock<IAmbientTenantAccessor> MockAmbientTenantAccessor { get; }
    private ServiceProvider ServiceProvider { get; }
    private ClientApiEndpointHandler Handler { get; }

    public ClientApiEndpointHandlerTests()
    {
        // The real key-type catalog and algorithms are the sources of truth the key rules read.
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        var secrets = serviceCollection.AddSecretsLibrary();
        secrets.AddPersistenceLibrary();
        secrets.AddJoseLibrary();
        ServiceProvider = serviceCollection.BuildServiceProvider();

        MockRepository = new MockRepository(MockBehavior.Strict);
        MockStoreManagerFactory = MockRepository.Create<IStoreManagerFactory>();
        MockStoreManager = MockRepository.Create<IStoreManager>();
        MockClientStore = MockRepository.Create<IClientStore>();
        MockAuthorizationService = MockRepository.Create<IAuthorizationService>();
        MockSecretGenerator = MockRepository.Create<ISecretGenerator>();
        MockClientKeyImporter = MockRepository.Create<IClientKeyImporter>();
        MockSecretPublicKeyConverter = MockRepository.Create<ISecretPublicKeyConverter>();
        MockSecretProtectorProvider = MockRepository.Create<ISecretProtectorProvider>();
        MockClientValidator = MockRepository.Create<IClientValidator>();
        MockSecretValidator = MockRepository.Create<ISecretValidator>();
        MockCryptoService = MockRepository.Create<ICryptoService>();
        MockSettingSerializer = MockRepository.Create<ISettingSerializer>();
        MockSettingScopeCollectionProvider =
            MockRepository.Create<ISettingScopeCollectionProvider>();
        MockEffectiveSettingsResolver = MockRepository.Create<IEffectiveSettingsResolver>();
        MockClientCoherenceValidator = MockRepository.Create<IClientCoherenceValidator>();
        MockClientCoherenceReporter = MockRepository.Create<IClientCoherenceReporter>();
        MockClientSecretIssuer = MockRepository.Create<IClientSecretIssuer>();
        MockTenantStore = MockRepository.Create<ITenantStore>();
        MockTeamStore = MockRepository.Create<ITeamStore>();
        MockResourceOwnershipService = MockRepository.Create<IResourceOwnershipService>();

        MockManagementAuditRecorder = MockRepository.Create<IManagementAuditRecorder>();
        MockPrincipalDirectory = MockRepository.Create<IControlPlanePrincipalDirectory>();
        MockHostManagedClientPolicy = MockRepository.Create<IHostManagedClientPolicy>();
        MockOutboundHostChecker = MockRepository.Create<IOutboundHostChecker>();
        MockAmbientTenantAccessor = MockRepository.Create<IAmbientTenantAccessor>();

        Handler = CreateHandler();
    }

    // The default handler has no host-managed client policy, so no client is host-managed.
    private ClientApiEndpointHandler CreateHandler(
        params IHostManagedClientPolicy[] hostManagedClientPolicies
    )
    {
        // The real evaluator and creator run over the strict mocks, so each test sees the creation flow end to end.
        var keySourceChecker = new DefaultClientKeySourceChecker(
            ServiceProvider.GetRequiredService<ISecretKeyTypeCatalog>()
        );
        var jwksUriChecker = new DefaultClientJwksUriChecker(MockOutboundHostChecker.Object);
        var clientSettingsEvaluator = new DefaultClientSettingsEvaluator(
            MockEffectiveSettingsResolver.Object,
            MockClientCoherenceValidator.Object,
            MockClientSecretIssuer.Object
        );
        var openIdEnvironmentProvider = Mock.Of<IOpenIdEnvironmentProvider>(provider =>
            provider.Get()
            == Mock.Of<OpenIdEnvironment>(environment =>
                environment.JsonSerializerOptions == JsonSerializerOptions.Default
            )
        );
        var clientCreator = new DefaultClientCreator(
            MockClientValidator.Object,
            clientSettingsEvaluator,
            MockSettingSerializer.Object,
            MockClientKeyImporter.Object,
            keySourceChecker,
            jwksUriChecker,
            TimeProvider.System,
            openIdEnvironmentProvider
        );

        return new(
            MockStoreManagerFactory.Object,
            MockAuthorizationService.Object,
            MockClientValidator.Object,
            MockSecretValidator.Object,
            MockSecretGenerator.Object,
            MockClientKeyImporter.Object,
            MockSecretPublicKeyConverter.Object,
            MockSecretProtectorProvider.Object,
            TimeProvider.System,
            MockCryptoService.Object,
            MockSettingSerializer.Object,
            MockSettingScopeCollectionProvider.Object,
            clientSettingsEvaluator,
            clientCreator,
            MockClientCoherenceReporter.Object,
            MockClientSecretIssuer.Object,
            MockResourceOwnershipService.Object,
            MockPrincipalDirectory.Object,
            MockManagementAuditRecorder.Object,
            new DefaultHostManagedClientChecker(hostManagedClientPolicies),
            keySourceChecker,
            jwksUriChecker,
            NullLogger<ClientApiEndpointHandler>.Instance,
            MockAmbientTenantAccessor.Object
        );
    }

    // Only a request that updates a secret validates the update.
    private void SetupSecretUpdateValidation()
    {
        // Update metadata is checked by the real validator against the real key-type catalog and algorithms.
        var secretValidator = new DefaultSecretValidator(
            ServiceProvider.GetRequiredService<IAlgorithmCollectionProvider>(),
            ServiceProvider.GetRequiredService<ISecretKeyTypeCatalog>(),
            ServiceProvider.GetRequiredService<IJsonWebKeyProjectionCatalog>(),
            ServiceProvider.GetRequiredService<ISecretSerializer>(),
            ServiceProvider.GetRequiredService<IRemoteKeyDescriptorCatalog>()
        );
        MockSecretValidator
            .Setup(x =>
                x.ValidateUpdate(It.IsAny<PersistedSecret>(), It.IsAny<UpdateSecretRequest>())
            )
            .Returns(
                (PersistedSecret secret, UpdateSecretRequest request) =>
                    secretValidator.ValidateUpdate(secret, request)
            )
            .Verifiable();
    }

    // Only a request that adds a secret validates its creation.
    private void SetupSecretCreateValidation()
    {
        MockSecretValidator
            .Setup(x =>
                x.ValidateCreate(It.IsAny<CreateSecretRequest>(), It.IsAny<DateTimeOffset>())
            )
            .Returns(
                (CreateSecretRequest request, DateTimeOffset _) =>
                    SecretCreateValidation.Valid(
                        new SecretKeyGenerationParameters
                        {
                            KeySizeBits = request.KeySizeBits,
                            Curve = request.Curve,
                        }
                    )
            )
            .Verifiable();
    }

    // Only a request that creates the resource assigns its creator as its owner.
    private void SetupCreatorAssignment(PersistedRoleAssignment? assignment = null) =>
        MockResourceOwnershipService
            .Setup(x =>
                x.AssignCreatorAsync(
                    It.IsAny<OpenIdContext>(),
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(assignment)
            .Verifiable();

    // Only a request that grants or revokes a role records it.
    private void SetupRoleAssignmentChangedAuditCapture(
        Action<RoleAssignmentChangedAuditEvent> capture
    ) =>
        MockManagementAuditRecorder
            .Setup(x =>
                x.RecordResourceChangeAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<RoleAssignmentChangedAuditEvent>()
                )
            )
            .Callback(
                (HttpContext _, ResourceChangeAuditEvent auditEvent) =>
                    capture((RoleAssignmentChangedAuditEvent)auditEvent)
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

    private static PersistedRoleAssignment CreateCreatorAssignment() =>
        new()
        {
            TenantId = TenantId,
            AssignmentId = "assignment-principal-1",
            PrincipalId = "principal-1",
            RoleName = BuiltInRoles.Owner,
            ResourceType = ResourceNodeTypes.Client,
            ResourceId = "generated-id",
            ConcurrencyToken = "assignment-ct",
        };

    // Only a request that changes a secret records it.
    private void SetupClientSecretChangedAudit() =>
        MockManagementAuditRecorder
            .Setup(x =>
                x.RecordClientSecretChangedAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<JsonElement?>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

    // Only a request that changes the resource records it.
    private void SetupClientChangedAudit() =>
        MockManagementAuditRecorder
            .Setup(x =>
                x.RecordClientChangedAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<JsonElement?>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        MockRepository.Verify();
        await ServiceProvider.DisposeAsync();
    }

    #region Helpers

    // The caller's authority, which the validator asserts from the route and the request before any row is read.
    private void SetupAuthorizeCreate(string? resourceServerId, ManagementError? error) =>
        MockClientValidator
            .Setup(x =>
                x.AuthorizeCreateAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    TenantId,
                    resourceServerId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(error)
            .Verifiable();

    private void SetupAuthorizeUpdate(ManagementError? error) =>
        MockClientValidator
            .Setup(x =>
                x.AuthorizeUpdateAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    TenantId,
                    ClientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(error)
            .Verifiable();

    private void SetupAuthorizeDelete(ManagementError? error) =>
        MockClientValidator
            .Setup(x =>
                x.AuthorizeDeleteAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    TenantId,
                    ClientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(error)
            .Verifiable();

    private static ManagementError Forbidden() =>
        new() { StatusCode = StatusCodes.Status403Forbidden, Detail = "forbidden" };

    // A request refused before it stages the client opens the store manager and never gets the client store.
    private void SetupStoreManager()
    {
        MockStoreManagerFactory
            .Setup(x => x.CreateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MockStoreManager.Object)
            .Verifiable();

        MockStoreManager.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask).Verifiable();
    }

    private void SetupStore()
    {
        SetupStoreManager();

        MockStoreManager
            .Setup(x => x.GetStore<IClientStore>())
            .Returns(MockClientStore.Object)
            .Verifiable();
    }

    // A create route reads the addressed tenant before it validates or inserts.
    private void SetupTenant(bool exists)
    {
        MockStoreManager
            .Setup(x => x.GetStore<ITenantStore>())
            .Returns(MockTenantStore.Object)
            .Verifiable();
        MockTenantStore
            .Setup(x => x.GetOrDefaultAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(exists ? CreateTenant() : null)
            .Verifiable();
    }

    // Only a request that changes one of a client's secrets, which the store reads by secret, reads the client too.
    private void SetupClientLookup() =>
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();

    // A request that changes a machine client reads the client to find the node that owns it.
    private void SetupMachineClientLookup() =>
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateMachineClient())
            .Verifiable();

    // The authorization of the client itself, which the caller's own authority over the client decides.
    private void SetupClientAuthorization(AuthorizationResult result) =>
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object?>(resource => resource is PersistedClient),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                )
            )
            .ReturnsAsync(result)
            .Verifiable();

    // The authorization of the client's node, which the caller's own authority to update the client decides.
    private void SetupClientNodeAuthorization(AuthorizationResult result) =>
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object?>(resource =>
                        resource is ResourceNode
                        && ((ResourceNode)resource).TenantId == TenantId
                        && ((ResourceNode)resource).ResourceType == ResourceNodeTypes.Client
                        && ((ResourceNode)resource).ResourceId == ClientId
                    ),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                )
            )
            .ReturnsAsync(result)
            .Verifiable();

    // The authorization of the client's node for one operation, which the caller's authority for that operation decides.
    private void SetupClientNodeAuthorization(
        IAuthorizationRequirement operation,
        AuthorizationResult result
    ) =>
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object?>(resource =>
                        resource is ResourceNode
                        && ((ResourceNode)resource).TenantId == TenantId
                        && ((ResourceNode)resource).ResourceType == ResourceNodeTypes.Client
                        && ((ResourceNode)resource).ResourceId == ClientId
                    ),
                    It.Is<IEnumerable<IAuthorizationRequirement>>(requirements =>
                        requirements.Contains(operation)
                    )
                )
            )
            .ReturnsAsync(result)
            .Verifiable();

    // The authorization of the node that owns a machine client, which the caller's authority to create there decides.
    private void SetupOwningNodeAuthorization(AuthorizationResult result) =>
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object?>(resource =>
                        resource is ResourceNode
                        && ((ResourceNode)resource).ResourceType == ResourceNodeTypes.Team
                        && ((ResourceNode)resource).ResourceId == "team-1"
                    ),
                    It.Is<IEnumerable<IAuthorizationRequirement>>(requirements =>
                        requirements.Contains(Operations.Create)
                    )
                )
            )
            .ReturnsAsync(result)
            .Verifiable();

    private static PersistedRoleAssignment CreateOwnerAssignment() =>
        new()
        {
            TenantId = TenantId,
            AssignmentId = "assignment-owner",
            PrincipalId = "principal-1",
            RoleName = BuiltInRoles.Owner,
            ResourceType = ResourceNodeTypes.Client,
            ResourceId = ClientId,
            ConcurrencyToken = "assignment-ct",
        };

    // Only a request that lists a client's owners reads the assignments of the owner role at the client.
    private void SetupOwners() =>
        MockResourceOwnershipService
            .Setup(x =>
                x.GetAssignmentsAsync(
                    MockStoreManager.Object,
                    ResourceNodeTypes.Client,
                    ClientId,
                    BuiltInRoles.Owner,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([CreateOwnerAssignment()])
            .Verifiable();

    // The host configures the client, so a handler built with the policy refuses every change to it.
    private ClientApiEndpointHandler CreateHostManagedHandler()
    {
        MockHostManagedClientPolicy
            .Setup(x => x.IsHostManaged(TenantId, ClientId))
            .Returns(true)
            .Verifiable();
        return CreateHandler(MockHostManagedClientPolicy.Object);
    }

    private void SetupAuthorization(AuthorizationResult result)
    {
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<object?>(),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                )
            )
            .ReturnsAsync(result)
            .Verifiable();
    }

    private void SetupResourceId(string id = "generated-id")
    {
        MockCryptoService
            .Setup(x => x.GenerateKey(16, BinaryEncodings.Base64Url))
            .Returns(id)
            .Verifiable();
    }

    private void SetupAuthorizationCapture(Action<object?> capture)
    {
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<object?>(),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                )
            )
            .Callback(
                (ClaimsPrincipal _, object? resource, IEnumerable<IAuthorizationRequirement> _) =>
                    capture(resource)
            )
            .ReturnsAsync(AuthorizationResult.Success())
            .Verifiable();
    }

    private void SetupValidSettings() =>
        MockSettingSerializer
            .Setup(x =>
                x.ValidateSettings(
                    It.IsAny<JsonElement>(),
                    OpenIdSettingScopes.Client,
                    It.IsAny<JsonSerializerOptions>()
                )
            )
            .Returns([])
            .Verifiable();

    private void SetupNoChangedLimits(string name, string value) =>
        SetupChangedLimits([], name, value);

    private void SetupJwksUriHostCheck(bool isRefused) =>
        MockOutboundHostChecker
            .Setup(x => x.IsRefusedAsync("client.example", It.IsAny<CancellationToken>()))
            .ReturnsAsync(isRefused)
            .Verifiable();

    private void SetupChangedLimits(IReadOnlyList<string> limits, string name, string value)
    {
        var proposed = JsonSerializer.SerializeToElement(new JsonObject { [name] = value });
        MockSettingSerializer
            .Setup(x =>
                x.GetChangedLimits(
                    It.Is<JsonElement>(element => JsonElement.DeepEquals(element, EmptyObject())),
                    It.Is<JsonElement>(element => JsonElement.DeepEquals(element, proposed))
                )
            )
            .Returns(limits)
            .Verifiable();
    }

    private void SetupInvalidSettings() =>
        MockSettingSerializer
            .Setup(x =>
                x.ValidateSettings(
                    It.IsAny<JsonElement>(),
                    OpenIdSettingScopes.Client,
                    It.IsAny<JsonSerializerOptions>()
                )
            )
            .Returns([
                new SettingError(
                    "unregistered_setting",
                    "'unregistered_setting' is not a registered setting."
                ),
            ])
            .Verifiable();

    private static void AssertSettingsValidationProblem(IResult result)
    {
        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal(["unregistered_setting"], problem.ProblemDetails.Errors.Keys);
        Assert.Contains(
            "'unregistered_setting' is not a registered setting.",
            problem.ProblemDetails.Detail
        );
    }

    private static HttpContext CreateHttpContext(bool authenticated)
    {
        var identity = authenticated
            ? new ClaimsIdentity(authenticationType: "test")
            : new ClaimsIdentity();
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        // The management caller gate publishes the context in the pipeline; emulate it for direct handler calls.
        httpContext.Features.Set<IOpenIdContextFeature>(
            Mock.Of<IOpenIdContextFeature>(feature =>
                feature.OpenIdContext
                == Mock.Of<OpenIdContext>(context =>
                    context.Tenant == Mock.Of<OpenIdTenant>(tenant => tenant.TenantId == TenantId)
                    && context.Environment
                        == Mock.Of<OpenIdEnvironment>(environment =>
                            environment.JsonSerializerOptions == JsonSerializerOptions.Default
                        )
                )
            )
        );
        return httpContext;
    }

    private static JsonElement EmptyObject() => JsonSerializer.SerializeToElement(new JsonObject());

    private static PersistedTenant CreateTenant() =>
        new PersistedTenantBuilder
        {
            TenantId = TenantId,
            ConcurrencyToken = "tenant-ct",
            SettingsConcurrencyToken = "tenant-settings-ct",
        }.Build();

    private static PersistedClientSecrets CreateSecretsCollection(
        string concurrencyToken,
        params PersistedSecret[] secrets
    ) =>
        new PersistedClientBuilder
        {
            TenantId = TenantId,
            ClientId = ClientId,
            SecretsConcurrencyToken = concurrencyToken,
            Secrets = secrets,
        }.BuildSecrets();

    private static PersistedClientSecret CreateClientSecret(string secretId = "secret-1") =>
        new()
        {
            TenantId = TenantId,
            ClientId = ClientId,
            Value = CreatePersistedSecret(secretId),
        };

    private static PersistedClient CreateClient(string concurrencyToken) =>
        CreateClient(concurrencyToken, EmptyObject());

    private static PersistedClient CreateClient(
        string concurrencyToken,
        JsonElement settings,
        params PersistedSecret[] secrets
    ) =>
        new PersistedClientBuilder
        {
            TenantId = TenantId,
            ClientId = ClientId,
            ConcurrencyToken = concurrencyToken,
            SettingsConcurrencyToken = "settings-ct",
            SecretsConcurrencyToken = "secrets-ct",
            Settings = settings,
            Secrets = secrets,
        }.Build();

    private static PersistedClient CreateMachineClient() =>
        new PersistedClientBuilder
        {
            TenantId = TenantId,
            ClientId = ClientId,
            ConcurrencyToken = "client-ct",
            SettingsConcurrencyToken = "settings-ct",
            SecretsConcurrencyToken = "secrets-ct",
            OwningNodeType = ResourceNodeTypes.Team,
            OwningNodeId = "team-1",
            Settings = JsonElement.Parse("""{"grant_types_supported":["client_credentials"]}"""),
        }.Build();

    private static JsonElement JwksUriSettings() =>
        JsonSerializer.SerializeToElement(
            new JsonObject { [OpenIdSettingNames.JwksUri] = "https://client.example/jwks" }
        );

    // A real public key, because an update reads the stored key to check its algorithm against it.
    private static string RsaSubjectPublicKeyInfo { get; } = CreateRsaSubjectPublicKeyInfo();

    private static string CreateRsaSubjectPublicKeyInfo()
    {
        using var rsa = RSA.Create(2048);
        return BinaryTextEncoding.EncodeToString(
            rsa.ExportSubjectPublicKeyInfo(),
            BinaryTextFormat.Base64UrlStrict
        );
    }

    private static PersistedSecret CreatePublicKeySecret(string secretId, string? keyId) =>
        new PersistedSecretBuilder
        {
            SecretId = secretId,
            KeyId = keyId,
            ConcurrencyToken = "secret-ct",
            Use = "sig",
            Algorithm = "RS256",
            SecretType = SecretTypes.Rsa,
            SecretEncoding = NCode.Secrets.SecretEncodings.Spki,
            KeySizeBits = 2048,
            EncodedValue = RsaSubjectPublicKeyInfo,
        }.Build();

    private static PersistedSecret CreatePersistedSecret(
        string secretId = "secret-1",
        string concurrencyToken = "secret-ct"
    ) =>
        new PersistedSecretBuilder
        {
            SecretId = secretId,
            ConcurrencyToken = concurrencyToken,
            Use = "sig",
            Algorithm = "RS256",
            EncodedValue = "encoded",
        }.Build();

    private static CreateSecretRequest CreateSecretRequest() =>
        new()
        {
            SecretType = SecretTypes.Symmetric,
            KeySizeBits = 256,
            Use = "sig",
            Algorithm = "RS256",
            ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(1),
        };

    private static CreateSecretRequest CreateAsymmetricSecretRequest() =>
        new()
        {
            SecretType = SecretTypes.Rsa,
            KeySizeBits = 2048,
            Use = "sig",
            Algorithm = "RS256",
            ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(1),
        };

    private static UpdateSecretRequest UpdateSecretRequest() =>
        new()
        {
            Use = "sig",
            Algorithm = "HS256",
            ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(2),
        };

    private static JsonPatchDocument<JsonObject> CreateAddPatch(string name, string value)
    {
        var patch = new JsonPatchDocument<JsonObject>();
        patch.Operations.Add(
            new Operation<JsonObject>("add", $"/{name}", from: null, value: value)
        );
        return patch;
    }

    // A machine client is created and listed inside the control-plane tenant's scope, which the owning node carries.
    private void SetupMachineClientScope()
    {
        var scope = MockRepository.Create<IDisposable>();
        scope.Setup(x => x.Dispose()).Verifiable();
        MockAmbientTenantAccessor
            .Setup(x => x.BeginScope(TenantId))
            .Returns(scope.Object)
            .Verifiable();
    }

    // A machine client of a team is created only when the team exists, which the creation reads from the team store.
    private void SetupTeamLookup(string teamId, PersistedTeam? team)
    {
        MockStoreManager
            .Setup(x => x.GetStore<ITeamStore>())
            .Returns(MockTeamStore.Object)
            .Verifiable();
        MockTeamStore
            .Setup(x => x.GetOrDefaultAsync(teamId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(team)
            .Verifiable();
    }

    private static PersistedTeam CreateTeam(string teamId) =>
        new PersistedTeamBuilder
        {
            TeamId = teamId,
            ConcurrencyToken = "team-ct",
            DisplayName = "Team One",
            SettingsConcurrencyToken = "team-settings-ct",
        }.Build();

    private void SetupAuthorizeCreateMachineClient(
        string owningNodeType,
        string owningNodeId,
        ManagementError? error
    ) =>
        MockClientValidator
            .Setup(x =>
                x.AuthorizeCreateMachineClientAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    TenantId,
                    owningNodeType,
                    owningNodeId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(error)
            .Verifiable();

    private void SetupMachineClientValidation(Action<PersistedClient>? capture)
    {
        MockClientValidator
            .Setup(x =>
                x.ValidateCreateAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(
                (PersistedClient client, IStoreManager _, CancellationToken _) =>
                    capture?.Invoke(client)
            )
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();
    }

    // The creation of a machine client that the validators accept, whose stored client the capture receives. A request
    // that names its client id generates none.
    private void SetupMachineClientCreation(
        Action<PersistedClient> capture,
        string? suppliedClientId = null
    )
    {
        SetupMachineClientScope();
        SetupValidSettings();
        SetupStore();
        if (suppliedClientId is null)
        {
            SetupResourceId("generated-id");
        }
        SetupMachineClientValidation(capture);
        MockClientStore
            .Setup(x => x.AddAsync(It.IsAny<PersistedClient>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        SetupClientChangedAudit();
        SetupEffectiveSettings();
        SetupCreatedClientAuthenticationMethod(suppliedClientId ?? "generated-id");
    }

    #endregion

    #region ToClientResource Tests

    [Fact]
    public void ToClientResource_MapsTheClientsPrincipalId()
    {
        var client = CreateClient("ct-1");
        client.PrincipalId = "principal-1";

        var resource = Handler.ToClientResource(client);

        Assert.Equal("principal-1", resource.PrincipalId);
        Assert.Equal(ClientId, resource.ClientId);
    }

    [Fact]
    public void ToClientResource_ForAMachineClient_CarriesItsOwningNode()
    {
        var client = new PersistedClientBuilder
        {
            TenantId = TenantId,
            ClientId = ClientId,
            ConcurrencyToken = "ct-1",
            SettingsConcurrencyToken = "settings-ct",
            SecretsConcurrencyToken = "secrets-ct",
            OwningNodeType = "team",
            OwningNodeId = "team-1",
        }.Build();

        var resource = Handler.ToClientResource(client);

        Assert.Equal("team", resource.OwningNodeType);
        Assert.Equal("team-1", resource.OwningNodeId);
    }

    #endregion

    #region GetNodeAbove Tests

    [Fact]
    public void GetNodeAbove_ForAMachineClient_ReturnsItsOwningNode()
    {
        var client = new PersistedClientBuilder
        {
            TenantId = TenantId,
            ClientId = ClientId,
            ConcurrencyToken = "ct-1",
            SettingsConcurrencyToken = "settings-ct",
            SecretsConcurrencyToken = "secrets-ct",
            OwningNodeType = ResourceNodeTypes.Team,
            OwningNodeId = "team-1",
        }.Build();

        var node = ClientApiEndpointHandler.GetNodeAbove(client);

        Assert.Equal(TenantId, node.TenantId);
        Assert.Equal(ResourceNodeTypes.Team, node.ResourceType);
        Assert.Equal("team-1", node.ResourceId);
    }

    [Fact]
    public void GetNodeAbove_ForAnOrdinaryClient_ReturnsItsTenant()
    {
        var client = CreateClient("ct-1");

        var node = ClientApiEndpointHandler.GetNodeAbove(client);

        Assert.Equal(TenantId, node.TenantId);
        Assert.Equal(ResourceNodeTypes.Tenant, node.ResourceType);
        Assert.Equal(TenantId, node.ResourceId);
    }

    #endregion

    #region CreateClientAsync Tests

    [Fact]
    public async Task CreateClientAsync_UsesAmbientTenant()
    {
        SetupAuthorizeCreate(resourceServerId: null, error: null);
        SetupCreatorAssignment();
        SetupClientChangedAudit();
        SetupValidSettings();
        SetupStore();
        SetupTenant(exists: true);
        SetupResourceId("generated-id");

        PersistedClient? captured = null;
        MockClientValidator
            .Setup(x =>
                x.ValidateCreateAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback((PersistedClient c, IStoreManager _, CancellationToken _) => captured = c)
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddAsync(It.IsAny<PersistedClient>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        SetupEffectiveSettings();
        SetupCreatedClientAuthenticationMethod();

        var request = new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() };
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateClientAsync(
            httpContext,
            TenantId,
            request,
            CancellationToken.None
        );

        Assert.IsType<Created<ClientResource>>(result);
        Assert.NotNull(captured);
        Assert.Equal(TenantId, captured.TenantId);
        Assert.Equal(TenantId, captured.Settings.TenantId);
        Assert.Equal(TenantId, captured.Secrets.TenantId);
        Assert.Null(captured.ResourceServerId);

        // The request names no method, so the stored document names the tenant's. See ADR-1391.
        Assert.Equal(
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            captured
                .Settings.Value.GetProperty(OpenIdSettingNames.TokenEndpointAuthMethod)
                .GetString()
        );
    }

    // The issuer resolves the created client's method from the tenant's stored settings.
    private void SetupCreatedClientAuthenticationMethod(string clientId = "generated-id") =>
        MockClientSecretIssuer
            .Setup(x =>
                x.GetTokenEndpointAuthMethodAsync(
                    "platform",
                    TenantId,
                    It.Is<JsonElement?>(settings => settings.HasValue),
                    clientId,
                    It.IsAny<JsonElement>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic)
            .Verifiable();

    [Fact]
    public async Task CreateClientAsync_WhenBoundToAResourceServer_PersistsAndReturnsTheBinding()
    {
        SetupAuthorizeCreate("rs-1", error: null);
        SetupCreatorAssignment();
        SetupClientChangedAudit();
        SetupValidSettings();
        SetupStore();
        SetupTenant(exists: true);
        SetupResourceId("generated-id");

        PersistedClient? captured = null;
        MockClientValidator
            .Setup(x =>
                x.ValidateCreateAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback((PersistedClient c, IStoreManager _, CancellationToken _) => captured = c)
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddAsync(It.IsAny<PersistedClient>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        SetupEffectiveSettings();
        SetupCreatedClientAuthenticationMethod();

        var request = new CreateClientRequest
        {
            IsDisabled = false,
            ResourceServerId = "rs-1",
            Settings = EmptyObject(),
        };
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateClientAsync(
            httpContext,
            TenantId,
            request,
            CancellationToken.None
        );

        var created = Assert.IsType<Created<ClientResource>>(result);
        Assert.Equal("rs-1", captured?.ResourceServerId);
        Assert.Equal("rs-1", created.Value?.ResourceServerId);
    }

    [Fact]
    public async Task CreateClientAsync_WhenTheCreatorIsAssignedOwner_RecordsTheCreatorsAssignment()
    {
        SetupCreatorAssignment(CreateCreatorAssignment());
        SetupClientChangedAudit();
        var recorded = new List<RoleAssignmentChangedAuditEvent>();
        SetupRoleAssignmentChangedAuditCapture(recorded.Add);

        await CreateClientAsync(CancellationToken.None);

        var auditEvent = Assert.Single(recorded);
        Assert.Equal(ResourceChangeTypes.Created, auditEvent.ChangeType);
        Assert.Equal(ResourceNodeTypes.Client, auditEvent.NodeType);
        Assert.Equal("generated-id", auditEvent.NodeId);
        Assert.Equal("principal-1", auditEvent.SubjectId);
        Assert.Equal("assignment-principal-1", auditEvent.ResourceId);
    }

    [Fact]
    public async Task CreateClientAsync_WhenTheCallerHasNoPrincipal_RecordsNoRoleAssignment()
    {
        // Strict mocks: no RoleAssignmentChangedAuditEvent setup, so recording one would fail the test.
        SetupCreatorAssignment();
        SetupClientChangedAudit();

        var result = await CreateClientAsync(CancellationToken.None);

        Assert.IsType<Created<ClientResource>>(result);
    }

    private async ValueTask<IResult> CreateClientAsync(CancellationToken cancellationToken)
    {
        SetupValidSettings();
        SetupStore();
        SetupTenant(exists: true);
        SetupResourceId("generated-id");
        SetupAuthorizeCreate(resourceServerId: null, error: null);
        MockClientValidator
            .Setup(x =>
                x.ValidateCreateAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddAsync(It.IsAny<PersistedClient>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        SetupEffectiveSettings();
        SetupCreatedClientAuthenticationMethod();

        return await Handler.CreateClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() },
            cancellationToken
        );
    }

    [Fact]
    public async Task CreateClientAsync_WhenSettingsCannotBeHonored_ReturnsValidationProblem()
    {
        SetupAuthorizeCreate(resourceServerId: null, error: null);
        SetupInvalidSettings();
        SetupStoreManager();
        SetupTenant(exists: true);
        SetupResourceId("generated-id");
        MockClientValidator
            .Setup(x =>
                x.ValidateCreateAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();

        var request = new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() };
        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: no AddAsync / SaveChangesAsync setup, so persisting the client would fail the test.
        var result = await Handler.CreateClientAsync(
            httpContext,
            TenantId,
            request,
            CancellationToken.None
        );

        AssertSettingsValidationProblem(result);
    }

    [Fact]
    public async Task CreateClientAsync_WhenARegisteredAlgorithmIsNotPermitted_ReturnsValidationProblem()
    {
        SetupAuthorizeCreate(resourceServerId: null, error: null);
        SetupValidSettings();
        SetupStoreManager();
        SetupTenant(exists: true);
        SetupResourceId("generated-id");
        MockClientValidator
            .Setup(x =>
                x.ValidateCreateAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();
        SetupEffectiveSettings(
            new ClientCoherenceViolation(
                OpenIdSettingNames.IdTokenSignedResponseAlg,
                "RS256",
                OpenIdSettingNames.IdTokenSigningAlgValuesSupported
            )
        );

        var request = new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() };
        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: no AddAsync / SaveChangesAsync setup, so persisting the client would fail the test.
        var result = await Handler.CreateClientAsync(
            httpContext,
            TenantId,
            request,
            CancellationToken.None
        );

        AssertAlgorithmNotPermitted(result, OpenIdSettingNames.IdTokenSignedResponseAlg, "RS256");
    }

    [Fact]
    public async Task CreateClientAsync_WhenJwksUriHostIsRefused_ReturnsValidationProblem()
    {
        SetupAuthorizeCreate(resourceServerId: null, error: null);
        SetupValidSettings();
        SetupStoreManager();
        SetupTenant(exists: true);
        SetupResourceId("generated-id");
        MockClientValidator
            .Setup(x =>
                x.ValidateCreateAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();
        SetupEffectiveSettings();
        SetupJwksUriHostCheck(isRefused: true);

        var request = new CreateClientRequest { IsDisabled = false, Settings = JwksUriSettings() };
        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: no AddAsync / SaveChangesAsync setup, so persisting the client would fail the test.
        var result = await Handler.CreateClientAsync(
            httpContext,
            TenantId,
            request,
            CancellationToken.None
        );

        AssertJwksUriRefused(result);
    }

    [Fact]
    public async Task CreateClientAsync_WithClientId_ReturnsValidationProblem()
    {
        SetupAuthorizeCreate(resourceServerId: null, error: null);

        var request = new CreateClientRequest
        {
            ClientId = "chosen-id",
            IsDisabled = false,
            Settings = EmptyObject(),
        };

        // Strict mocks: no IStoreManagerFactory.CreateAsync setup, so opening the store would fail the test.
        var result = await Handler.CreateClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            request,
            CancellationToken.None
        );

        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal(["clientId"], problem.ProblemDetails.Errors.Keys);
    }

    [Fact]
    public async Task CreateClientAsync_WhenTheTenantDoesNotExist_ReturnsNotFoundWithoutStoring()
    {
        SetupAuthorizeCreate(resourceServerId: null, error: null);
        SetupStoreManager();
        SetupTenant(exists: false);

        // Strict mocks: no validator or AddAsync setup, so validating or storing would fail the test.
        var result = await Handler.CreateClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() },
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, problem.StatusCode);
    }

    [Fact]
    public async Task CreateClientAsync_WhenUnauthorized_ReturnsTheErrorWithoutOpeningTheStore()
    {
        SetupAuthorizeCreate("rs-1", Forbidden());

        var request = new CreateClientRequest
        {
            IsDisabled = false,
            ResourceServerId = "rs-1",
            Settings = EmptyObject(),
        };

        // Strict mocks: no IStoreManagerFactory.CreateAsync setup, so opening the store would fail the test.
        var result = await Handler.CreateClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            request,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region CreateTeamClientAsync Tests

    [Fact]
    public async Task CreateTeamClientAsync_StoresAClientCredentialsOnlyClientOwnedByTheTeamWithoutACreatorOwner()
    {
        SetupAuthorizeCreateMachineClient(ResourceNodeTypes.Team, "team-1", error: null);
        SetupTeamLookup("team-1", CreateTeam("team-1"));
        PersistedClient? captured = null;
        SetupMachineClientCreation(client => captured = client);

        var request = new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() };

        // Strict mocks: no AssignCreatorAsync setup, so assigning the creator an Owner role would fail the test.
        var result = await Handler.CreateTeamClientAsync(
            CreateHttpContext(authenticated: true),
            "team-1",
            request,
            CancellationToken.None
        );

        var created = Assert.IsType<Created<ClientResource>>(result);
        Assert.Equal("team", created.Value?.OwningNodeType);
        Assert.Equal("team-1", created.Value?.OwningNodeId);
        Assert.NotNull(captured);
        Assert.Equal(TenantId, captured.TenantId);
        Assert.Equal(ResourceNodeTypes.Team, captured.OwningNodeType);
        Assert.Equal("team-1", captured.OwningNodeId);
        Assert.Null(captured.ResourceServerId);
        Assert.True(
            DefaultClientSettingsEvaluator.IsClientCredentialsOnly(captured.Settings.Value)
        );
    }

    [Fact]
    public async Task CreateTeamClientAsync_WhenForbidden_ReturnsForbiddenWithoutReading()
    {
        SetupAuthorizeCreateMachineClient(ResourceNodeTypes.Team, "team-1", Forbidden());

        var request = new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() };

        // Strict mocks: no scope or IStoreManagerFactory.CreateAsync setup, so reading would fail the test.
        var result = await Handler.CreateTeamClientAsync(
            CreateHttpContext(authenticated: true),
            "team-1",
            request,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task CreateTeamClientAsync_WithAResourceServer_ReturnsBadRequest()
    {
        SetupAuthorizeCreateMachineClient(ResourceNodeTypes.Team, "team-1", error: null);

        var request = new CreateClientRequest
        {
            IsDisabled = false,
            ResourceServerId = "rs-1",
            Settings = EmptyObject(),
        };

        // Strict mocks: no scope or IStoreManagerFactory.CreateAsync setup, so reading would fail the test.
        var result = await Handler.CreateTeamClientAsync(
            CreateHttpContext(authenticated: true),
            "team-1",
            request,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
    }

    [Fact]
    public async Task CreateTeamClientAsync_WithAnotherGrantType_ReturnsValidationProblem()
    {
        SetupAuthorizeCreateMachineClient(ResourceNodeTypes.Team, "team-1", error: null);
        SetupTeamLookup("team-1", CreateTeam("team-1"));
        SetupMachineClientScope();
        SetupStoreManager();
        SetupResourceId("generated-id");
        SetupMachineClientValidation(capture: null);

        var settings = JsonElement.Parse("""{"grant_types_supported":["authorization_code"]}""");
        var request = new CreateClientRequest { IsDisabled = false, Settings = settings };

        // Strict mocks: no AddAsync / SaveChangesAsync setup, so persisting the client would fail the test.
        var result = await Handler.CreateTeamClientAsync(
            CreateHttpContext(authenticated: true),
            "team-1",
            request,
            CancellationToken.None
        );

        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal([OpenIdSettingNames.GrantTypesSupported], problem.ProblemDetails.Errors.Keys);
    }

    #endregion

    #region CreateMachineClientAsync Tests

    [Fact]
    public async Task CreateMachineClientAsync_WhenTheTeamDoesNotExist_ReturnsNotFound()
    {
        SetupAuthorizeCreateMachineClient(ResourceNodeTypes.Team, "missing", error: null);
        SetupMachineClientScope();
        MockStoreManagerFactory
            .Setup(x => x.CreateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MockStoreManager.Object)
            .Verifiable();
        MockStoreManager.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask).Verifiable();
        SetupTeamLookup("missing", team: null);

        var request = new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() };
        var owningNode = ResourceNode.For(TenantId, ResourceNodeTypes.Team, "missing");

        // Strict mocks: no client store write is set up, so storing a client would fail the test.
        var result = await Handler.CreateMachineClientAsync(
            CreateHttpContext(authenticated: true),
            owningNode,
            request,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task CreateMachineClientAsync_ForTeamWithClientId_ReturnsValidationProblem()
    {
        SetupAuthorizeCreateMachineClient(ResourceNodeTypes.Team, "team-1", error: null);

        var request = new CreateClientRequest
        {
            ClientId = "cell-eu1",
            IsDisabled = false,
            Settings = EmptyObject(),
        };
        var owningNode = ResourceNode.For(TenantId, ResourceNodeTypes.Team, "team-1");

        // Strict mocks: no scope or IStoreManagerFactory.CreateAsync setup, so reading would fail the test.
        var result = await Handler.CreateMachineClientAsync(
            CreateHttpContext(authenticated: true),
            owningNode,
            request,
            CancellationToken.None
        );

        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal(["clientId"], problem.ProblemDetails.Errors.Keys);
    }

    [Theory]
    [InlineData("cell-")]
    [InlineData("cell-A")]
    [InlineData("cell--x")]
    [InlineData("x-a")]
    [InlineData("cell-1eu")]
    [InlineData("cell-eu-")]
    [InlineData("cell-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task CreateMachineClientAsync_ForPlatformWithMalformedCellClientId_ReturnsValidationProblem(
        string clientId
    )
    {
        SetupAuthorizeCreateMachineClient(
            ResourceNodeTypes.Platform,
            OpenIdConstants.PlatformResourceId,
            error: null
        );

        var request = new CreateClientRequest
        {
            ClientId = clientId,
            IsDisabled = false,
            Settings = EmptyObject(),
        };
        var owningNode = ResourceNode.For(
            TenantId,
            ResourceNodeTypes.Platform,
            OpenIdConstants.PlatformResourceId
        );

        // Strict mocks: no scope or IStoreManagerFactory.CreateAsync setup, so reading would fail the test.
        var result = await Handler.CreateMachineClientAsync(
            CreateHttpContext(authenticated: true),
            owningNode,
            request,
            CancellationToken.None
        );

        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal(["clientId"], problem.ProblemDetails.Errors.Keys);
    }

    [Fact]
    public async Task CreateMachineClientAsync_ForPlatformWithCellClientId_CreatesTheClientWithThatId()
    {
        SetupAuthorizeCreateMachineClient(
            ResourceNodeTypes.Platform,
            OpenIdConstants.PlatformResourceId,
            error: null
        );
        PersistedClient? captured = null;
        SetupMachineClientCreation(client => captured = client, suppliedClientId: "cell-eu1");

        var request = new CreateClientRequest
        {
            ClientId = "cell-eu1",
            IsDisabled = false,
            Settings = EmptyObject(),
        };
        var owningNode = ResourceNode.For(
            TenantId,
            ResourceNodeTypes.Platform,
            OpenIdConstants.PlatformResourceId
        );

        var result = await Handler.CreateMachineClientAsync(
            CreateHttpContext(authenticated: true),
            owningNode,
            request,
            CancellationToken.None
        );

        Assert.IsType<Created<ClientResource>>(result);
        Assert.NotNull(captured);
        Assert.Equal("cell-eu1", captured.ClientId);
    }

    #endregion

    #region CreatePlatformClientAsync Tests

    [Fact]
    public async Task CreatePlatformClientAsync_StoresAClientOwnedByThePlatform()
    {
        SetupAuthorizeCreateMachineClient(
            ResourceNodeTypes.Platform,
            OpenIdConstants.PlatformResourceId,
            error: null
        );
        PersistedClient? captured = null;
        SetupMachineClientCreation(client => captured = client);

        var request = new CreateClientRequest { IsDisabled = false, Settings = EmptyObject() };

        var result = await Handler.CreatePlatformClientAsync(
            CreateHttpContext(authenticated: true),
            request,
            CancellationToken.None
        );

        Assert.IsType<Created<ClientResource>>(result);
        Assert.NotNull(captured);
        Assert.Equal(TenantId, captured.TenantId);
        Assert.Equal(ResourceNodeTypes.Platform, captured.OwningNodeType);
        Assert.Equal(OpenIdConstants.PlatformResourceId, captured.OwningNodeId);
        Assert.True(
            DefaultClientSettingsEvaluator.IsClientCredentialsOnly(captured.Settings.Value)
        );
        Assert.Equal("generated-id", captured.ClientId);
    }

    [Fact]
    public async Task CreatePlatformClientAsync_WithAClientIdAndJwks_PassesBothToTheCreator()
    {
        SetupAuthorizeCreateMachineClient(
            ResourceNodeTypes.Platform,
            OpenIdConstants.PlatformResourceId,
            error: null
        );
        PersistedClient? captured = null;
        SetupMachineClientCreation(client => captured = client, suppliedClientId: "cell-eu1");

        var jwks = JsonElement.Parse("""{"keys":[]}""");
        IReadOnlyList<PersistedSecret>? importedSecrets = new List<PersistedSecret>();
        string? importError = null;
        MockClientKeyImporter
            .Setup(x =>
                x.TryImportRegisteredKeySet(
                    It.Is<JsonElement>(keySet => keySet.GetRawText() == jwks.GetRawText()),
                    It.IsAny<DateTimeOffset>(),
                    out importedSecrets,
                    out importError
                )
            )
            .Returns(true)
            .Verifiable();

        var request = new CreateClientRequest
        {
            ClientId = "cell-eu1",
            IsDisabled = false,
            Jwks = jwks,
            Settings = EmptyObject(),
        };

        var result = await Handler.CreatePlatformClientAsync(
            CreateHttpContext(authenticated: true),
            request,
            CancellationToken.None
        );

        Assert.IsType<Created<ClientResource>>(result);
        Assert.NotNull(captured);
        Assert.Equal("cell-eu1", captured.ClientId);
        Assert.Same(importedSecrets, captured.Secrets.Value);
    }

    #endregion

    #region UpdateClientAsync Tests

    [Fact]
    public async Task UpdateClientAsync_WhenUnauthorized_ReturnsTheErrorWithoutReadingTheClient()
    {
        SetupAuthorizeUpdate(Forbidden());

        // Strict mocks: no IStoreManagerFactory.CreateAsync setup, so reading the client would fail the test.
        var result = await Handler.UpdateClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            new JsonPatchDocument<UpdateClientRequest>(),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region ListClientsAsync Tests

    [Fact]
    public async Task ListClientsAsync_WhenAuthorized_ReturnsPage()
    {
        SetupAuthorization(AuthorizationResult.Success());
        SetupStore();
        MockClientStore
            .Setup(x => x.GetPageAsync(It.IsAny<PageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new PagedResult<PersistedClient>
                {
                    Items = [CreateClient("client-ct")],
                    NextCursor = "next",
                }
            )
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListClientsAsync(
            httpContext,
            TenantId,
            resourceServerId: null,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<ClientResource>>>(result);
        Assert.Single(json.Value!.Items);
        Assert.Equal("next", json.Value.ContinuationToken);
    }

    [Fact]
    public async Task ListClientsAsync_WhenFilteredByResourceServer_ListsOnlyItsClients()
    {
        SetupAuthorization(AuthorizationResult.Success());
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetPageByResourceServerAsync(
                    "rs-1",
                    It.IsAny<PageRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new PagedResult<PersistedClient>
                {
                    Items = [CreateClient("client-ct")],
                    NextCursor = null,
                }
            )
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListClientsAsync(
            httpContext,
            TenantId,
            resourceServerId: "rs-1",
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<ClientResource>>>(result);
        Assert.Single(json.Value!.Items);
    }

    [Fact]
    public async Task ListClientsAsync_WhenForbidden_ReturnsForbidWithoutQueryingStore()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListClientsAsync(
            httpContext,
            TenantId,
            resourceServerId: null,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        // No store scaffold is set up, so a strict-mock failure would mean authorization ran too late.
        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region ListTeamClientsAsync Tests

    [Fact]
    public async Task ListTeamClientsAsync_ListsTheClientsTheTeamOwns()
    {
        SetupAuthorization(AuthorizationResult.Success());
        SetupMachineClientScope();
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetPageByOwningNodeAsync(
                    ResourceNodeTypes.Team,
                    "team-1",
                    It.IsAny<PageRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new PagedResult<PersistedClient>
                {
                    Items = [CreateClient("client-ct")],
                    NextCursor = "next",
                }
            )
            .Verifiable();

        var result = await Handler.ListTeamClientsAsync(
            CreateHttpContext(authenticated: true),
            "team-1",
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<ClientResource>>>(result);
        Assert.NotNull(json.Value);
        Assert.Single(json.Value.Items);
        Assert.Equal("next", json.Value.ContinuationToken);
    }

    #endregion

    #region ListIncoherentClientsAsync Tests

    [Fact]
    public async Task ListIncoherentClientsAsync_WhenAuthorized_ReturnsTheIncoherentClients()
    {
        var violation = new ClientCoherenceViolation(
            OpenIdSettingNames.RedirectUris,
            "http://x",
            OpenIdSettingNames.RedirectUriKindsSupported
        );
        SetupAuthorization(AuthorizationResult.Success());
        var tenantSettings = SetupIncoherentClientsStore(CreateTenant());
        Assert.NotNull(tenantSettings);
        MockClientCoherenceReporter
            .Setup(x =>
                x.FindIncoherentClientsAsync(
                    MockStoreManager.Object,
                    TenantId,
                    tenantSettings,
                    It.Is<PageRequest>(page => page.Cursor == "c1" && page.Limit == 10),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new PagedResult<IncoherentClient>
                {
                    Items =
                    [
                        new IncoherentClient { ClientId = ClientId, Violations = [violation] },
                    ],
                    NextCursor = "next",
                }
            )
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListIncoherentClientsAsync(
            httpContext,
            TenantId,
            cursor: "c1",
            limit: 10,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<IncoherentClientResource>>>(
            result
        );
        var item = Assert.Single(json.Value!.Items);
        Assert.Equal(TenantId, item.TenantId);
        Assert.Equal(ClientId, item.ClientId);
        Assert.Null(item.DocumentError);
        var violationResource = Assert.Single(item.Violations);
        Assert.Equal(violation.SettingName, violationResource.SettingName);
        Assert.Equal(violation.Value, violationResource.Value);
        Assert.Equal(violation.GoverningSettingName, violationResource.GoverningSettingName);
        Assert.Equal(violation.Description, violationResource.Description);
        Assert.Equal("next", json.Value.ContinuationToken);
    }

    [Fact]
    public async Task ListIncoherentClientsAsync_WhenTheDocumentCannotBeHonored_ReturnsTheReason()
    {
        const string reason = "the document cannot be honored";
        SetupAuthorization(AuthorizationResult.Success());
        var tenantSettings = SetupIncoherentClientsStore(CreateTenant());
        Assert.NotNull(tenantSettings);
        MockClientCoherenceReporter
            .Setup(x =>
                x.FindIncoherentClientsAsync(
                    MockStoreManager.Object,
                    TenantId,
                    tenantSettings,
                    It.Is<PageRequest>(page => page.Cursor == null && page.Limit == 50),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new PagedResult<IncoherentClient>
                {
                    Items =
                    [
                        new IncoherentClient
                        {
                            ClientId = ClientId,
                            Violations = [],
                            DocumentError = reason,
                        },
                    ],
                    NextCursor = null,
                }
            )
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListIncoherentClientsAsync(
            httpContext,
            TenantId,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<IncoherentClientResource>>>(
            result
        );
        var item = Assert.Single(json.Value!.Items);
        Assert.Equal(reason, item.DocumentError);
        Assert.Empty(item.Violations);
        Assert.Null(json.Value.ContinuationToken);
    }

    [Fact]
    public async Task ListIncoherentClientsAsync_WhenTheTenantIsMissing_ReturnsAnEmptyPage()
    {
        SetupAuthorization(AuthorizationResult.Success());
        SetupIncoherentClientsStore(null);

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListIncoherentClientsAsync(
            httpContext,
            TenantId,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<IncoherentClientResource>>>(
            result
        );
        Assert.Empty(json.Value!.Items);
        Assert.Null(json.Value.ContinuationToken);
    }

    [Fact]
    public async Task ListIncoherentClientsAsync_WhenForbidden_ReturnsForbidWithoutQueryingStore()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListIncoherentClientsAsync(
            httpContext,
            TenantId,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        // No store scaffold is set up, so a strict-mock failure would mean authorization ran too late.
        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    // Returns the tenant's effective settings that the reporter receives, or null when the tenant has no settings.
    private IReadOnlySettingCollection? SetupIncoherentClientsStore(PersistedTenant? tenant)
    {
        MockStoreManagerFactory
            .Setup(x => x.CreateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MockStoreManager.Object)
            .Verifiable();
        MockStoreManager.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask).Verifiable();
        MockStoreManager
            .Setup(x => x.GetStore<ITenantStore>())
            .Returns(MockTenantStore.Object)
            .Verifiable();
        MockTenantStore
            .Setup(x => x.GetOrDefaultAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tenant)
            .Verifiable();

        return tenant is null ? null : SetupTenantEffectiveSettings();
    }

    #endregion

    #region GetClientAsync Tests

    [Fact]
    public async Task GetClientAsync_WhenAuthorized_ReturnsClient()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetClientAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<ClientResource>>(result);
        Assert.Equal(ClientId, json.Value?.ClientId);
        Assert.Equal(TenantId, json.Value?.TenantId);
    }

    [Fact]
    public async Task GetClientAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetClientAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetClientAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        var result = await Handler.GetClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task GetClientAsync_WhenTheClientIsHostManaged_ReturnsIsHostManaged()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        var handler = CreateHostManagedHandler();

        var result = await handler.GetClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<ClientResource>>(result);
        Assert.True(json.Value?.IsHostManaged);
    }

    #endregion

    #region GetSettingsAsync Tests

    [Fact]
    public async Task GetSettingsAsync_WhenAuthorized_ReturnsSettings()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<ClientSettingsResource>>(result);
        Assert.Equal(ClientId, json.Value?.ClientId);
    }

    [Fact]
    public async Task GetSettingsAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetSettingsAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        var result = await Handler.GetSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region GetSettingLimitsAsync Tests

    private void SetupClientLimits(params string[] limits) =>
        MockSettingSerializer
            .Setup(x => x.GetLimits(OpenIdSettingScopes.Client))
            .Returns(limits)
            .Verifiable();

    [Fact]
    public async Task GetSettingLimitsAsync_WhenTheCallerMayUpdateTheTenant_ReportsCanChange()
    {
        SetupClientLimits(OpenIdSettingNames.RateLimitClientPerMinute);
        SetupStore();
        SetupClientLookup();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetSettingLimitsAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<SettingLimitsResource>>(result);
        Assert.Equal([OpenIdSettingNames.RateLimitClientPerMinute], json.Value?.Names);
        Assert.True(json.Value?.CanChange);
        Assert.False(httpContext.Response.Headers.ContainsKey("ETag"));
    }

    [Fact]
    public async Task GetSettingLimitsAsync_WhenTheCallerMayNotUpdateTheTenant_ReportsCannotChange()
    {
        SetupClientLimits(OpenIdSettingNames.RateLimitClientPerMinute);
        SetupStore();
        SetupClientLookup();
        SetupAuthorization(AuthorizationResult.Success());
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object?>(resource =>
                        resource is ResourceNode
                        && ((ResourceNode)resource).TenantId == TenantId
                        && ((ResourceNode)resource).ResourceType == ResourceNodeTypes.Tenant
                        && ((ResourceNode)resource).ResourceId == TenantId
                    ),
                    It.Is<IEnumerable<IAuthorizationRequirement>>(requirements =>
                        requirements.Single() == Operations.Update
                    )
                )
            )
            .ReturnsAsync(AuthorizationResult.Failed())
            .Verifiable();

        var result = await Handler.GetSettingLimitsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<SettingLimitsResource>>(result);
        Assert.Equal([OpenIdSettingNames.RateLimitClientPerMinute], json.Value?.Names);
        Assert.False(json.Value?.CanChange);
    }

    [Fact]
    public async Task GetSettingLimitsAsync_ForAMachineClient_ReportsCanChangeAgainstItsOwningNode()
    {
        SetupClientLimits(OpenIdSettingNames.RateLimitClientPerMinute);
        SetupStore();
        var client = new PersistedClientBuilder
        {
            TenantId = TenantId,
            ClientId = ClientId,
            ConcurrencyToken = "client-ct",
            SettingsConcurrencyToken = "settings-ct",
            SecretsConcurrencyToken = "secrets-ct",
            OwningNodeType = ResourceNodeTypes.Team,
            OwningNodeId = "team-1",
        }.Build();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(client)
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object?>(resource =>
                        resource is ResourceNode
                        && ((ResourceNode)resource).TenantId == TenantId
                        && ((ResourceNode)resource).ResourceType == ResourceNodeTypes.Team
                        && ((ResourceNode)resource).ResourceId == "team-1"
                    ),
                    It.Is<IEnumerable<IAuthorizationRequirement>>(requirements =>
                        requirements.Single() == Operations.Update
                    )
                )
            )
            .ReturnsAsync(AuthorizationResult.Failed())
            .Verifiable();

        var result = await Handler.GetSettingLimitsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<SettingLimitsResource>>(result);
        Assert.False(json.Value?.CanChange);
    }

    [Fact]
    public async Task GetSettingLimitsAsync_WhenTheClientIsMissing_ReturnsNotFound()
    {
        SetupClientLimits(OpenIdSettingNames.RateLimitClientPerMinute);
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var result = await Handler.GetSettingLimitsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetSettingLimitsAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupClientLimits(OpenIdSettingNames.RateLimitClientPerMinute);
        SetupAuthorization(AuthorizationResult.Failed());

        var result = await Handler.GetSettingLimitsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region GetEffectiveSettingsAsync Tests

    [Fact]
    public async Task GetEffectiveSettingsAsync_WhenFoundAndAuthorized_ReturnsFlatSettings()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        MockStoreManager
            .Setup(x => x.GetStore<ITenantStore>())
            .Returns(MockTenantStore.Object)
            .Verifiable();
        MockTenantStore
            .Setup(x => x.GetOrDefaultAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateTenant())
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var descriptor = new SettingDescriptor<bool>
        {
            Name = "claims_parameter_supported",
            AppliesTo = ["tenant", "client"],
        };
        var tenantOnlyDescriptor = new SettingDescriptor<bool>
        {
            Name = "session_management_supported",
            AppliesTo = ["tenant"],
        };
        var effective = CreateSettingCollection(
            descriptor.Create(true),
            tenantOnlyDescriptor.Create(true)
        );
        SetupEffectiveSettingsResolver(effective);
        SetupSettingScopes(
            OpenIdSettingScopes.Client,
            (descriptor, true),
            (tenantOnlyDescriptor, false)
        );
        var httpContext = CreateHttpContextWithEnvironment(authenticated: true);

        var result = await Handler.GetEffectiveSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<ClientEffectiveSettingsResource>>(result);
        Assert.Equal(ClientId, json.Value?.ClientId);
        Assert.Equal(TenantId, json.Value?.TenantId);
        Assert.True(json.Value!.Settings.GetProperty("claims_parameter_supported").GetBoolean());

        // A setting the runtime reads only from the tenant's settings does not govern the client (ADR-1149).
        Assert.False(json.Value.Settings.TryGetProperty("session_management_supported", out _));
    }

    [Fact]
    public async Task GetEffectiveSettingsAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetEffectiveSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetEffectiveSettingsAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetEffectiveSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        // No store or resolver is set up, so a strict-mock failure would mean the client was read or the settings were
        // resolved before authorization.
        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    private static ISettingCollection CreateSettingCollection(params Setting[] settings)
    {
        var list = settings.ToList();
        var mock = new Mock<ISettingCollection>(MockBehavior.Loose);
        mock.Setup(x => x.GetEnumerator()).Returns(() => list.GetEnumerator());
        mock.Setup(x => x.Merge(It.IsAny<IEnumerable<Setting>>())).Returns(mock.Object);
        return mock.Object;
    }

    private void SetupSettingScopes(
        string scopeName,
        params (SettingDescriptor Descriptor, bool AppliesWithin)[] results
    )
    {
        var mockScopes = MockRepository.Create<ISettingScopeCollection>();
        foreach (var (descriptor, appliesWithin) in results)
        {
            mockScopes
                .Setup(x => x.AppliesWithin(descriptor, scopeName))
                .Returns(appliesWithin)
                .Verifiable();
        }

        MockSettingScopeCollectionProvider
            .Setup(x => x.Collection)
            .Returns(mockScopes.Object)
            .Verifiable();
    }

    // The client's effective token_endpoint_auth_method, which the client-secret issuer is handed to decide the form its
    // shared secret is issued in. See ADR-1391.
    private void SetupRegisteredAuthenticationMethod(bool usesClientSecretAsKey) =>
        SetupRegisteredAuthenticationMethod(
            usesClientSecretAsKey
                ? OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt
                : OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost
        );

    // The issuer resolves the method from the tenant's stored settings and the client's settings document.
    private void SetupRegisteredAuthenticationMethod(string method)
    {
        MockStoreManager
            .Setup(x => x.GetStore<ITenantStore>())
            .Returns(MockTenantStore.Object)
            .Verifiable();
        MockTenantStore
            .Setup(x => x.GetOrDefaultAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateTenant())
            .Verifiable();
        MockClientSecretIssuer
            .Setup(x =>
                x.GetTokenEndpointAuthMethodAsync(
                    "platform",
                    TenantId,
                    It.Is<JsonElement?>(settings => settings.HasValue),
                    ClientId,
                    It.IsAny<JsonElement>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(method)
            .Verifiable();
    }

    private void SetupEffectiveSettingsResolver(ISettingCollection effectiveSettings)
    {
        var tenantSettings = SetupTenantEffectiveSettings();

        MockEffectiveSettingsResolver
            .Setup(x =>
                x.ResolveStored(
                    tenantSettings,
                    OpenIdSettingScopes.Client,
                    ClientId,
                    It.IsAny<JsonElement>()
                )
            )
            .Returns(effectiveSettings)
            .Verifiable();
    }

    private IReadOnlySettingCollection SetupTenantEffectiveSettings()
    {
        var teamSettings = MockRepository.Create<IReadOnlySettingCollection>().Object;
        var tenantSettings = MockRepository.Create<IReadOnlySettingCollection>().Object;

        MockEffectiveSettingsResolver
            .Setup(x => x.ResolveTeamAsync("platform", It.IsAny<CancellationToken>()))
            .ReturnsAsync(teamSettings)
            .Verifiable();
        MockEffectiveSettingsResolver
            .Setup(x =>
                x.ResolveStored(
                    teamSettings,
                    OpenIdSettingScopes.Tenant,
                    TenantId,
                    It.IsAny<JsonElement>()
                )
            )
            .Returns(tenantSettings)
            .Verifiable();

        return tenantSettings;
    }

    private static HttpContext CreateHttpContextWithEnvironment(bool authenticated)
    {
        var identity = authenticated
            ? new ClaimsIdentity(authenticationType: "test")
            : new ClaimsIdentity();
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };

        var mockEnvironment = new Mock<OpenIdEnvironment>(MockBehavior.Loose);
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(JsonSerializerOptions.Default);

        var mockContext = new Mock<OpenIdContext>(MockBehavior.Loose);
        mockContext.Setup(x => x.Environment).Returns(mockEnvironment.Object);

        httpContext.Features.Set<IOpenIdContextFeature>(
            Mock.Of<IOpenIdContextFeature>(feature => feature.OpenIdContext == mockContext.Object)
        );
        return httpContext;
    }

    #endregion

    #region UpdateSettingsAsync Tests

    [Fact]
    public async Task UpdateSettingsAsync_WhenAuthorized_ReturnsNoContent()
    {
        SetupClientChangedAudit();
        SetupValidSettings();
        SetupNoChangedLimits("name", "value");
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        JsonElement? stored = null;
        MockClientStore
            .Setup(x =>
                x.UpdateSettingsAsync(
                    It.IsAny<PersistedClientSettings>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(
                (PersistedClientSettings settings, CancellationToken _) => stored = settings.Value
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        SetupEffectiveSettings();
        // The settings leave the method as it is, so the secrets are left as they are: no reconciliation is set up.
        SetupResolvedAuthenticationMethods(
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost
        );

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch("name", "value"),
            ifMatch: null,
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);

        // The settings name no method, so the stored document names the tenant's, which a later change to the tenant's
        // settings cannot move. See ADR-1391.
        Assert.NotNull(stored);
        Assert.Equal(
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
            stored.Value.GetProperty(OpenIdSettingNames.TokenEndpointAuthMethod).GetString()
        );
        Assert.Equal("value", stored.Value.GetProperty("name").GetString());
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenSettingsCannotBeHonored_ReturnsValidationProblem()
    {
        SetupInvalidSettings();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: no UpdateSettingsAsync / SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch("unregistered_setting", "value"),
            ifMatch: null,
            CancellationToken.None
        );

        AssertSettingsValidationProblem(result);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenARegisteredAlgorithmIsNotPermitted_ReturnsValidationProblem()
    {
        SetupValidSettings();
        SetupNoChangedLimits(OpenIdSettingNames.IdTokenSignedResponseAlg, "RS256");
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupEffectiveSettings(
            new ClientCoherenceViolation(
                OpenIdSettingNames.IdTokenSignedResponseAlg,
                "RS256",
                OpenIdSettingNames.IdTokenSigningAlgValuesSupported
            )
        );

        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: no UpdateSettingsAsync / SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.IdTokenSignedResponseAlg, "RS256"),
            ifMatch: null,
            CancellationToken.None
        );

        AssertAlgorithmNotPermitted(result, OpenIdSettingNames.IdTokenSignedResponseAlg, "RS256");
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupAuthorization(AuthorizationResult.Success());
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch("name", "value"),
            ifMatch: null,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenJwksUriIsAddedToAClientWithPublicKeys_ReturnsConflict()
    {
        SetupValidSettings();
        SetupNoChangedLimits(OpenIdSettingNames.JwksUri, "https://client.example/jwks");
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                CreateClient("client-ct", EmptyObject(), CreatePublicKeySecret("key-1", "kid-1"))
            )
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: no UpdateSettingsAsync / SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.JwksUri, "https://client.example/jwks"),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenJwksUriIsAddedToAClientWithOnlySharedSecrets_ReturnsNoContent()
    {
        SetupClientChangedAudit();
        SetupValidSettings();
        SetupNoChangedLimits(OpenIdSettingNames.JwksUri, "https://client.example/jwks");
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", EmptyObject(), CreatePersistedSecret()))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        MockClientStore
            .Setup(x =>
                x.UpdateSettingsAsync(
                    It.IsAny<PersistedClientSettings>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        SetupEffectiveSettings();
        SetupJwksUriHostCheck(isRefused: false);
        // The settings leave the method as it is, so the secrets are left as they are: no reconciliation is set up.
        SetupResolvedAuthenticationMethods(
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost
        );

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.JwksUri, "https://client.example/jwks"),
            ifMatch: null,
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenAddedJwksUriHostIsRefused_ReturnsValidationProblem()
    {
        SetupValidSettings();
        SetupNoChangedLimits(OpenIdSettingNames.JwksUri, "https://client.example/jwks");
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", EmptyObject(), CreatePersistedSecret()))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupEffectiveSettings();
        SetupJwksUriHostCheck(isRefused: true);

        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: no UpdateSettingsAsync / SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.JwksUri, "https://client.example/jwks"),
            ifMatch: null,
            CancellationToken.None
        );

        AssertJwksUriRefused(result);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenJwksUriIsUnchanged_DoesNotCheckItsHost()
    {
        SetupClientChangedAudit();
        SetupValidSettings();
        MockSettingSerializer
            .Setup(x => x.GetChangedLimits(It.IsAny<JsonElement>(), It.IsAny<JsonElement>()))
            .Returns([])
            .Verifiable();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", JwksUriSettings(), CreatePersistedSecret()))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        MockClientStore
            .Setup(x =>
                x.UpdateSettingsAsync(
                    It.IsAny<PersistedClientSettings>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        SetupEffectiveSettings();
        SetupResolvedAuthenticationMethods(
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost
        );

        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: the host checker has no setup, so checking the host would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.JwksUri, "https://client.example/jwks"),
            ifMatch: null,
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);
    }

    // The issuer resolves the stored settings to the stored method and the patched settings to the method they
    // register, and brings the client's secrets into that method's form.
    private ISecretProtector SetupReconciliation(
        ClientSecretReconciliation reconciliation,
        string storedMethod,
        string method
    )
    {
        SetupResolvedAuthenticationMethods(storedMethod);
        var protector = SetupGenerateSecretProtector();
        MockClientSecretIssuer
            .Setup(x =>
                x.ReconcileClientSecrets(
                    protector,
                    method,
                    It.IsAny<IReadOnlyCollection<PersistedSecret>>()
                )
            )
            .Returns(reconciliation)
            .Verifiable();
        return protector;
    }

    // A settings document that names a method resolves to it, and one that names none to the tenant's method.
    private void SetupResolvedAuthenticationMethods(string tenantMethod)
    {
        MockStoreManager
            .Setup(x => x.GetStore<ITenantStore>())
            .Returns(MockTenantStore.Object)
            .Verifiable();
        MockTenantStore
            .Setup(x => x.GetOrDefaultAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateTenant())
            .Verifiable();
        MockClientSecretIssuer
            .Setup(x =>
                x.GetTokenEndpointAuthMethodAsync(
                    "platform",
                    TenantId,
                    It.Is<JsonElement?>(settings => settings.HasValue),
                    ClientId,
                    It.IsAny<JsonElement>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (
                    string _,
                    string _,
                    JsonElement? _,
                    string _,
                    JsonElement settings,
                    CancellationToken _
                ) =>
                    settings.TryGetProperty(
                        OpenIdSettingNames.TokenEndpointAuthMethod,
                        out var method
                    )
                        ? method.GetString()
                        : tenantMethod
            )
            .Verifiable();
    }

    private void SetupSettingsWrite()
    {
        MockClientStore
            .Setup(x =>
                x.UpdateSettingsAsync(
                    It.IsAny<PersistedClientSettings>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenNoSharedSecretCanServeTheMethod_RevealsTheIssuedSecretOnce()
    {
        // The settings register a method none of the client's secrets can serve, so the issuer issues one, which this
        // response reveals once, as dynamic client registration does. See ADR-1391.
        var verifier = CreatePersistedSecret("verifier-1");
        var issued = CreatePersistedSecret("issued-1", "issued-ct");
        SetupClientChangedAudit();
        SetupClientSecretChangedAudit();
        SetupValidSettings();
        SetupNoChangedLimits(OpenIdSettingNames.TokenEndpointAuthMethod, "client_secret_post");
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", EmptyObject(), verifier))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupEffectiveSettings();
        SetupReconciliation(
            new ClientSecretReconciliation
            {
                Secrets = [issued],
                RemovedSecrets = [verifier],
                AddedSecrets = [issued],
                IssuedSecret = new GeneratedSecret
                {
                    Secret = issued,
                    SecretMaterial = Secret.Create<char>("issued-material"),
                },
            },
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost
        );
        SetupSettingsWrite();
        MockClientStore
            .Setup(x => x.RemoveSecretAsync(ClientId, "verifier-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true)
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, issued, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        var feature = new CompletableResponseFeature();
        var httpContext = CreateHttpContext(authenticated: true);
        httpContext.Features.Set<IHttpResponseFeature>(feature);

        var result = await Handler.UpdateSettingsAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.TokenEndpointAuthMethod, "client_secret_post"),
            ifMatch: null,
            CancellationToken.None
        );

        var ok = Assert.IsType<Ok<CreatedSecretResource>>(result);
        Assert.Equal("issued-1", ok.Value?.SecretId);
        Assert.NotNull(ok.Value);
        var material = ok.Value.SecretMaterial;
        Assert.NotNull(material);
        var revealed = material.Reveal().ToString();
        Assert.Equal("issued-material", revealed);
        Assert.Equal("\"settings-ct\"", httpContext.Response.Headers.ETag);

        await feature.CompleteAsync(CancellationToken.None);
        Assert.Throws<ObjectDisposedException>(() => material.Reveal().ToString());
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenTheIssuerConvertsASecret_StoresTheConversionAndRevealsNothing()
    {
        var reversible = CreatePersistedSecret("reversible-1");
        var converted = CreatePersistedSecret("converted-1");
        SetupClientChangedAudit();
        SetupClientSecretChangedAudit();
        SetupValidSettings();
        SetupNoChangedLimits(OpenIdSettingNames.TokenEndpointAuthMethod, "client_secret_post");
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", EmptyObject(), reversible))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupEffectiveSettings();
        SetupReconciliation(
            new ClientSecretReconciliation
            {
                Secrets = [converted],
                RemovedSecrets = [reversible],
                AddedSecrets = [converted],
            },
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost
        );
        SetupSettingsWrite();
        MockClientStore
            .Setup(x =>
                x.RemoveSecretAsync(ClientId, "reversible-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(true)
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, converted, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var result = await Handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.TokenEndpointAuthMethod, "client_secret_post"),
            ifMatch: null,
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenTheCallerMayNotCreateTheIssuedSecret_ReturnsForbiddenWithoutWriting()
    {
        // Issuing a secret is creating one, which needs the authority creating a secret needs.
        var issued = CreatePersistedSecret("issued-1");
        SetupValidSettings();
        SetupNoChangedLimits(OpenIdSettingNames.TokenEndpointAuthMethod, "client_secret_post");
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        MockAuthorizationService
            .SetupSequence(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<object?>(),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                )
            )
            .ReturnsAsync(AuthorizationResult.Success())
            .ReturnsAsync(AuthorizationResult.Failed());
        SetupEffectiveSettings();
        SetupReconciliation(
            new ClientSecretReconciliation
            {
                Secrets = [issued],
                RemovedSecrets = [],
                AddedSecrets = [issued],
                IssuedSecret = new GeneratedSecret
                {
                    Secret = issued,
                    SecretMaterial = Secret.Create<char>("issued-material"),
                },
            },
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost
        );

        // Strict mocks: no UpdateSettingsAsync / AddSecretAsync / SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.TokenEndpointAuthMethod, "client_secret_post"),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
        MockAuthorizationService.Verify(
            x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<object?>(),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                ),
            Times.Exactly(2)
        );
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenTheCallerCannotCreateAtTheMachineClientsOwningNode_ReturnsForbiddenWithoutWriting()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupStore();
        SetupMachineClientLookup();
        SetupOwningNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no UpdateSettingsAsync / SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateAddPatch("name", "value"),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenALimitChangesAndTheTenantRefuses_ReturnsForbiddenWithoutWriting()
    {
        SetupValidSettings();
        SetupChangedLimits(
            [OpenIdSettingNames.RateLimitClientPerMinute],
            OpenIdSettingNames.RateLimitClientPerMinute,
            "10"
        );
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object?>(resource =>
                        resource is ResourceNode
                        && ((ResourceNode)resource).ResourceType == ResourceNodeTypes.Tenant
                    ),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                )
            )
            .ReturnsAsync(AuthorizationResult.Failed())
            .Verifiable();

        // Strict mocks: no effective-settings or store-write setup, so continuing past the refusal would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateAddPatch(OpenIdSettingNames.RateLimitClientPerMinute, "10"),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
        Assert.Contains("'rate_limit_client_per_minute'", problem.ProblemDetails.Detail);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenTheClientIsHostManaged_ReturnsConflictWithoutWriting()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        var handler = CreateHostManagedHandler();

        // Strict mocks: no validation or store-write setup, so continuing past the refusal would fail the test.
        var result = await handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateAddPatch("name", "value"),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenTheCallerIsUnauthorizedForAHostManagedClient_ReturnsForbidden()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        // Strict mocks: the store and the policy have no setup, so reading the client or consulting the policy before
        // the authorization would fail the test.
        var handler = CreateHandler(MockHostManagedClientPolicy.Object);

        var result = await handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateAddPatch("name", "value"),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no store setup, so opening the store or reading the client would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateAddPatch("name", "value"),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task UpdateSettingsAsync_RequestsUpdateOnTheClientNode()
    {
        SetupStore();
        SetupClientLookup();
        object? authorizedResource = null;
        SetupAuthorizationCapture(resource => authorizedResource ??= resource);

        // The stale If-Match ends the route right after its own authorization.
        var result = await Handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateAddPatch("name", "value"),
            ifMatch: "stale-token",
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status412PreconditionFailed, problem.StatusCode);
        var node = Assert.IsType<ResourceNode>(authorizedResource);
        Assert.Equal(ResourceNodeTypes.Client, node.ResourceType);
        Assert.Equal(ClientId, node.ResourceId);
        Assert.Equal(TenantId, node.TenantId);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenAPatchGivesAMachineClientAnotherGrantType_ReturnsValidationProblemWithoutWriting()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateMachineClient())
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var patch = new JsonPatchDocument<JsonObject>();
        patch.Operations.Add(
            new Operation<JsonObject>(
                "replace",
                $"/{OpenIdSettingNames.GrantTypesSupported}",
                from: null,
                value: new[] { OpenIdProtocol.GrantTypes.AuthorizationCode }
            )
        );

        // Strict mocks: no setting validation or store-write setup, so continuing past the refusal would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            patch,
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal([OpenIdSettingNames.GrantTypesSupported], problem.ProblemDetails.Errors.Keys);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WhenAPatchRemovesAMachineClientsGrantTypes_ReturnsValidationProblemWithoutWriting()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateMachineClient())
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var patch = new JsonPatchDocument<JsonObject>();
        patch.Operations.Add(
            new Operation<JsonObject>(
                "remove",
                $"/{OpenIdSettingNames.GrantTypesSupported}",
                from: null
            )
        );

        // Strict mocks: no setting validation or store-write setup, so continuing past the refusal would fail the test.
        var result = await Handler.UpdateSettingsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            patch,
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal([OpenIdSettingNames.GrantTypesSupported], problem.ProblemDetails.Errors.Keys);
    }

    #endregion

    #region Effective Settings Helpers

    private void SetupEffectiveSettings(params ClientCoherenceViolation[] violations)
    {
        MockStoreManager
            .Setup(x => x.GetStore<ITenantStore>())
            .Returns(MockTenantStore.Object)
            .Verifiable();
        MockTenantStore
            .Setup(x => x.GetOrDefaultAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateTenant())
            .Verifiable();
        var tenantSettings = SetupTenantEffectiveSettings();
        MockClientCoherenceValidator
            .Setup(x => x.Validate(tenantSettings, It.IsAny<JsonElement>()))
            .Returns(violations)
            .Verifiable();
    }

    private static void AssertJwksUriRefused(IResult result)
    {
        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal([OpenIdSettingNames.JwksUri], problem.ProblemDetails.Errors.Keys);
    }

    private static void AssertAlgorithmNotPermitted(
        IResult result,
        string settingName,
        string registered
    )
    {
        var problem = Assert.IsType<ValidationProblem>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal([settingName], problem.ProblemDetails.Errors.Keys);
        Assert.Contains($"'{registered}'", problem.ProblemDetails.Detail, StringComparison.Ordinal);
    }

    #endregion

    #region GetSecretsAsync Tests

    [Fact]
    public async Task GetSecretsAsync_WhenAuthorized_ReturnsSecrets()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetSecretsOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateSecretsCollection("secrets-ct", CreatePersistedSecret()))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetSecretsAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<ClientSecretsResource>>(result);
        Assert.Equal(ClientId, json.Value?.ClientId);
        Assert.Single(json.Value!.Secrets);
    }

    [Fact]
    public async Task GetSecretsAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetSecretsOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClientSecrets?)null)
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetSecretsAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetSecretsAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        var result = await Handler.GetSecretsAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region CreateSecretAsync Tests

    private ISecretProtector SetupGenerateSecretProtector()
    {
        var protector = MockRepository.Create<ISecretProtector>().Object;
        MockSecretProtectorProvider
            .Setup(x =>
                x.GetProtectorAsync(
                    SecretOwner.ForTenant(TenantId),
                    It.Is<IReadOnlyCollection<string>>(v => v.Count == 0),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(protector)
            .Verifiable();
        return protector;
    }

    [Fact]
    public async Task CreateSecretAsync_WhenAuthorized_GeneratesAndReturnsCreated()
    {
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var protector = SetupGenerateSecretProtector();
        var generated = CreatePersistedSecret();
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
                    It.IsAny<SharedSecretRequest>()
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = generated,
                    SecretMaterial = Secret.Create<char>("revealed-material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, generated, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var feature = new CompletableResponseFeature();
        var httpContext = CreateHttpContext(authenticated: true);
        httpContext.Features.Set<IHttpResponseFeature>(feature);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        var created = Assert.IsType<Created<CreatedSecretResource>>(result);
        Assert.Equal("secret-1", created.Value?.SecretId);
        Assert.NotNull(created.Value);
        var material = created.Value.SecretMaterial;
        Assert.NotNull(material);
        var revealed = material.Reveal().ToString();
        Assert.Equal("revealed-material", revealed);
        Assert.Equal("\"secret-ct\"", httpContext.Response.Headers.ETag);

        await feature.CompleteAsync(CancellationToken.None);
        Assert.Throws<ObjectDisposedException>(() => material.Reveal().ToString());
    }

    [Fact]
    public async Task CreateSecretAsync_WhenTheCallerCannotCreateAtTheMachineClientsOwningNode_ReturnsForbiddenWithoutWriting()
    {
        SetupStore();
        SetupMachineClientLookup();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupOwningNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no validation, generation, AddSecretAsync or SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.CreateSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenTheCallerCanCreateAtTheMachineClientsOwningNode_ReturnsCreated()
    {
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        SetupMachineClientLookup();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupOwningNodeAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var protector = SetupGenerateSecretProtector();
        var generated = CreatePersistedSecret();
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
                    It.IsAny<SharedSecretRequest>()
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = generated,
                    SecretMaterial = Secret.Create<char>("revealed-material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, generated, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var result = await Handler.CreateSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        Assert.IsType<Created<CreatedSecretResource>>(result);
    }

    [Fact]
    public async Task CreateSecretAsync_ForAnOrdinaryClient_ChecksNoOwningNode()
    {
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        SetupClientLookup();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var protector = SetupGenerateSecretProtector();
        var generated = CreatePersistedSecret();
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
                    It.IsAny<SharedSecretRequest>()
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = generated,
                    SecretMaterial = Secret.Create<char>("revealed-material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, generated, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var result = await Handler.CreateSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        Assert.IsType<Created<CreatedSecretResource>>(result);
        MockAuthorizationService.Verify(
            x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<object?>(),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task CreateSecretAsync_WhenTheClientUsesItsSecretAsAKey_IssuesTheSecretForItsMethod()
    {
        // The secret is issued for the client's effective method, client_secret_jwt here, which the client-secret
        // issuer stores so the server can read it back. See ADR-1391.
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: true);

        var protector = SetupGenerateSecretProtector();
        var generated = CreatePersistedSecret();
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
                    It.IsAny<SharedSecretRequest>()
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = generated,
                    SecretMaterial = Secret.Create<char>("key-material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, generated, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var result = await Handler.CreateSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        var created = Assert.IsType<Created<CreatedSecretResource>>(result);
        Assert.NotNull(created.Value);
        var material = created.Value.SecretMaterial;
        Assert.NotNull(material);
        var revealed = material.Reveal().ToString();
        Assert.Equal("key-material", revealed);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenAsymmetric_DoesNotRevealMaterial()
    {
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId();

        var protector = SetupGenerateSecretProtector();
        var generated = CreatePersistedSecret();
        MockSecretGenerator
            .Setup(x => x.GenerateSecret(protector, It.IsAny<GenerateSecretRequest>()))
            .Returns(new GeneratedSecret { Secret = generated, SecretMaterial = null })
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, generated, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAsymmetricSecretRequest(),
            CancellationToken.None
        );

        var created = Assert.IsType<Created<CreatedSecretResource>>(result);
        Assert.Null(created.Value?.SecretMaterial);
    }

    // The key is generated with the parameters the validator resolves, such as the curve of an algorithm bound to one,
    // not with the request's own.
    [Fact]
    public async Task CreateSecretAsync_WhenValidationResolvesTheCurve_GeneratesTheKeyOnIt()
    {
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        MockSecretValidator
            .Setup(x =>
                x.ValidateCreate(It.IsAny<CreateSecretRequest>(), It.IsAny<DateTimeOffset>())
            )
            .Returns(
                SecretCreateValidation.Valid(
                    new SecretKeyGenerationParameters { KeySizeBits = 256, Curve = "secp256k1" }
                )
            )
            .Verifiable();

        var protector = SetupGenerateSecretProtector();
        var generated = CreatePersistedSecret();
        MockSecretGenerator
            .Setup(x =>
                x.GenerateSecret(
                    protector,
                    It.Is<GenerateSecretRequest>(generate =>
                        generate.GenerationParameters.KeySizeBits == 256
                        && generate.GenerationParameters.Curve == "secp256k1"
                    )
                )
            )
            .Returns(new GeneratedSecret { Secret = generated, SecretMaterial = null })
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, generated, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            new CreateSecretRequest
            {
                SecretType = SecretTypes.Ecc,
                KeySizeBits = 256,
                Use = "sig",
                Algorithm = "ES256K",
                ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(1),
            },
            CancellationToken.None
        );

        Assert.IsType<Created<CreatedSecretResource>>(result);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenClientNotFound_ReturnsNotFound()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no store setup, so opening the store or reading the client would fail the test.
        var result = await Handler.CreateSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenValidationFails_ReturnsBadRequest()
    {
        SetupSecretCreateValidation();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        MockSecretValidator
            .Setup(x =>
                x.ValidateCreate(It.IsAny<CreateSecretRequest>(), It.IsAny<DateTimeOffset>())
            )
            .Returns(
                SecretCreateValidation.Invalid(
                    new ManagementError
                    {
                        StatusCode = StatusCodes.Status400BadRequest,
                        Detail = "incoherent",
                    }
                )
            )
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenASharedSecretNamesAnActivationOrARetirement_ReturnsBadRequest()
    {
        // A shared secret is active for its whole validity, so an instant it cannot honor is refused rather than
        // dropped: the issuer is strict with no setup, so nothing is generated.
        SetupSecretCreateValidation();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            new CreateSecretRequest
            {
                SecretType = SecretTypes.Symmetric,
                KeySizeBits = 256,
                Use = "sig",
                Algorithm = "HS256",
                ActivatesWhen = DateTimeOffset.UnixEpoch.AddDays(1),
                ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(1),
            },
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Contains("shared secret", problem.ProblemDetails.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenSharedSecretIsBelowTheMinimumEntropy_ReturnsBadRequest()
    {
        SetupSecretCreateValidation();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        MockSecretValidator
            .Setup(x =>
                x.ValidateCreate(It.IsAny<CreateSecretRequest>(), It.IsAny<DateTimeOffset>())
            )
            .Returns(
                (CreateSecretRequest request, DateTimeOffset _) =>
                    SecretCreateValidation.Valid(
                        new SecretKeyGenerationParameters
                        {
                            KeySizeBits = request.KeySizeBits,
                            Curve = request.Curve,
                        }
                    )
            )
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            new CreateSecretRequest
            {
                SecretType = SecretTypes.Symmetric,
                KeySizeBits = 128,
                Use = "sig",
                Algorithm = "RS256",
                ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(1),
            },
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenClientPublishesJwksUriAndKeyIsAsymmetric_ReturnsConflict()
    {
        SetupSecretCreateValidation();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", JwksUriSettings()))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateAsymmetricSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenClientPublishesJwksUriAndSecretIsShared_ReturnsCreated()
    {
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", JwksUriSettings()))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var protector = SetupGenerateSecretProtector();
        var generated = CreatePersistedSecret();
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
                    It.IsAny<SharedSecretRequest>()
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = generated,
                    SecretMaterial = Secret.Create<char>("material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, generated, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.CreateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        Assert.IsType<Created<CreatedSecretResource>>(result);
    }

    [Fact]
    public async Task CreateSecretAsync_WhenTheSecretIdIsTaken_ReturnsConflictWithoutGenerating()
    {
        SetupSecretCreateValidation();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                CreateClient("client-ct", EmptyObject(), CreatePersistedSecret("generated-id"))
            )
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var result = await Handler.CreateSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
        Assert.Equal(
            "A secret with the specified identifier already exists.",
            problem.ProblemDetails.Detail
        );
    }

    [Fact]
    public async Task CreateSecretAsync_WhenTheStoreRefusesTheSecret_Throws()
    {
        SetupSecretCreateValidation();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var protector = SetupGenerateSecretProtector();
        var generated = CreatePersistedSecret();
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
                    It.IsAny<SharedSecretRequest>()
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = generated,
                    SecretMaterial = Secret.Create<char>("material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, generated, It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("refused"))
            .Verifiable();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await Handler.CreateSecretAsync(
                CreateHttpContext(authenticated: true),
                TenantId,
                ClientId,
                CreateSecretRequest(),
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task CreateSecretAsync_WhenTheClientIsHostManaged_ReturnsConflictWithoutWriting()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        var handler = CreateHostManagedHandler();

        // Strict mocks: no validation or generation setup, so continuing past the refusal would fail the test.
        var result = await handler.CreateSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    #endregion

    #region ImportSecretAsync Tests

    private static ImportSecretRequest CreateImportSecretRequest() =>
        new()
        {
            SecretType = SecretTypes.Rsa,
            Format = "jwk",
            KeyMaterial = """{"kty":"RSA","kid":"client-kid","n":"AQAB","e":"AQAB"}""",
            Use = null,
            Algorithm = null,
            ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(1),
        };

    private void SetupImportClient(PersistedClient client)
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(client)
            .Verifiable();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        MockSecretValidator
            .Setup(x =>
                x.ValidateImport(It.IsAny<ImportSecretRequest>(), It.IsAny<DateTimeOffset>())
            )
            .Returns((ManagementError?)null)
            .Verifiable();
    }

    private void SetupImportedKey(PersistedSecret imported)
    {
        SetupResourceId("secret-2");
        var importedSecret = (PersistedSecret?)imported;
        string? error = null;
        MockClientKeyImporter
            .Setup(x =>
                x.TryImportKey(
                    It.Is<SecretKeyImportRequest>(request =>
                        request.SecretId == "secret-2" && request.KeyId == null
                    ),
                    out importedSecret,
                    out error
                )
            )
            .Returns(true)
            .Verifiable();
    }

    [Fact]
    public async Task ImportSecretAsync_WhenKeyIsImported_ReturnsCreated()
    {
        SetupClientSecretChangedAudit();
        SetupImportClient(CreateClient("client-ct"));
        var imported = CreatePublicKeySecret("secret-2", "client-kid");
        SetupImportedKey(imported);
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, imported, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ImportSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateImportSecretRequest(),
            CancellationToken.None
        );

        var created = Assert.IsType<Created<SecretResource>>(result);
        Assert.Equal("secret-2", created.Value?.SecretId);
    }

    [Fact]
    public async Task ImportSecretAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no store setup, so opening the store or reading the client would fail the test.
        var result = await Handler.ImportSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateImportSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task ImportSecretAsync_WhenClientPublishesJwksUri_ReturnsConflict()
    {
        SetupImportClient(CreateClient("client-ct", JwksUriSettings()));

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ImportSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateImportSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    [Fact]
    public async Task ImportSecretAsync_WhenTheSecretIdIsTaken_ReturnsConflictWithoutImporting()
    {
        SetupImportClient(
            CreateClient("client-ct", EmptyObject(), CreatePublicKeySecret("secret-2", "other-kid"))
        );
        SetupResourceId("secret-2");

        var result = await Handler.ImportSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CreateImportSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
        Assert.Equal(
            "A secret with the specified identifier already exists.",
            problem.ProblemDetails.Detail
        );
    }

    [Fact]
    public async Task ImportSecretAsync_WhenKeyIsRefused_ReturnsBadRequestWithTheReason()
    {
        SetupImportClient(CreateClient("client-ct"));
        SetupResourceId("secret-2");
        PersistedSecret? importedSecret = null;
        var error = (string?)"The key is not public.";
        MockClientKeyImporter
            .Setup(x =>
                x.TryImportKey(It.IsAny<SecretKeyImportRequest>(), out importedSecret, out error)
            )
            .Returns(false)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ImportSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateImportSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("The key is not public.", problem.ProblemDetails.Detail);
    }

    [Theory]
    [InlineData("client-kid")]
    [InlineData(null)]
    public async Task ImportSecretAsync_WhenKidIsAlreadyRegisteredForTheClient_ReturnsConflict(
        string? registeredKeyId
    )
    {
        // A registered key without its own kid is selected by its secret identifier.
        var registered = CreatePublicKeySecret(registeredKeyId ?? "client-kid", registeredKeyId);
        SetupImportClient(CreateClient("client-ct", EmptyObject(), registered));
        SetupImportedKey(CreatePublicKeySecret("secret-2", "client-kid"));

        var httpContext = CreateHttpContext(authenticated: true);

        // Strict mocks: no AddSecretAsync / SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.ImportSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            CreateImportSecretRequest(),
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    #endregion

    #region GetPublicKeyAsync Tests

    private static PublicKeyResource CreatePublicKeyResource() =>
        new()
        {
            SecretId = "secret-1",
            SecretType = SecretTypes.Rsa,
            Jwk = EmptyObject(),
            Pem = "-----BEGIN PUBLIC KEY-----\nMII=\n-----END PUBLIC KEY-----",
        };

    [Fact]
    public async Task GetPublicKeyAsync_WhenAsymmetricAndAuthorized_ReturnsJson()
    {
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        MockSecretPublicKeyConverter
            .Setup(x => x.Convert(It.IsAny<PersistedSecret>()))
            .Returns(CreatePublicKeyResource())
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetPublicKeyAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<PublicKeyResource>>(result);
        Assert.Equal("secret-1", json.Value?.SecretId);
        Assert.StartsWith("-----BEGIN PUBLIC KEY-----", json.Value?.Pem);
    }

    [Fact]
    public async Task GetPublicKeyAsync_WhenSymmetric_ReturnsNotFound()
    {
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        MockSecretPublicKeyConverter
            .Setup(x => x.Convert(It.IsAny<PersistedSecret>()))
            .Returns((PublicKeyResource?)null)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetPublicKeyAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetPublicKeyAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "missing", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((PersistedClientSecret?)null)
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetPublicKeyAsync(
            httpContext,
            TenantId,
            ClientId,
            "missing",
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetPublicKeyAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetPublicKeyAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region GetSecretAsync / UpdateSecretAsync / DeleteSecretAsync Tests

    [Fact]
    public async Task GetSecretAsync_WhenAuthorized_ReturnsSecret()
    {
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<SecretResource>>(result);
        Assert.Equal("secret-1", json.Value?.SecretId);
        Assert.False(json.Value?.IsVerifier);
    }

    [Fact]
    public async Task GetSecretAsync_WhenTheSecretIsAVerifier_SaysSo()
    {
        // The operator can tell a secret that client_secret_jwt cannot use from one it can. See ADR-1391.
        SetupStore();
        var stored = CreatePersistedSecret();
        var verifier = new PersistedSecretBuilder
        {
            SecretId = stored.SecretId,
            ConcurrencyToken = stored.ConcurrencyToken,
            Use = stored.Use,
            Algorithm = stored.Algorithm,
            CreatedWhen = stored.CreatedWhen,
            ExpiresWhen = stored.ExpiresWhen,
            ActivatesWhen = stored.CreatedWhen,
            RetiresWhen = stored.ExpiresWhen,
            SecretType = stored.SecretType,
            SecretEncoding = NCode.Secrets.SecretEncodings.Verifier,
            KeySizeBits = stored.KeySizeBits,
            EncodedValue = stored.EncodedValue,
        }.Build();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                new PersistedClientSecret
                {
                    TenantId = TenantId,
                    ClientId = ClientId,
                    Value = verifier,
                }
            )
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var result = await Handler.GetSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<SecretResource>>(result);
        Assert.True(json.Value?.IsVerifier);
    }

    [Fact]
    public async Task GetSecretAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "missing", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((PersistedClientSecret?)null)
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.GetSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "missing",
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetSecretAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupAuthorization(AuthorizationResult.Failed());

        var result = await Handler.GetSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task GetSecretAsync_AuthorizesAgainstTheClientNode()
    {
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        object? capturedResource = null;
        SetupAuthorizationCapture(resource => capturedResource = resource);

        var httpContext = CreateHttpContext(authenticated: true);

        await Handler.GetSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        var node = Assert.IsType<ResourceNode>(capturedResource);
        Assert.Equal(TenantId, node.TenantId);
        Assert.Equal(ResourceNodeTypes.Client, node.ResourceType);
        Assert.Equal(ClientId, node.ResourceId);
    }

    [Fact]
    public async Task UpdateSecretAsync_WhenAuthorized_ReturnsNoContent()
    {
        SetupClientLookup();
        SetupSecretUpdateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        MockClientStore
            .Setup(x =>
                x.UpdateSecretAsync(
                    ClientId,
                    It.IsAny<PersistedSecret>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.UpdateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            UpdateSecretRequest(),
            ifMatch: null,
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);
    }

    [Fact]
    public async Task UpdateSecretAsync_WhenIfMatchMismatch_ReturnsPreconditionFailed()
    {
        SetupClientLookup();
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        SetupClientNodeAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.UpdateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            UpdateSecretRequest(),
            ifMatch: "stale",
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status412PreconditionFailed, problem.StatusCode);
    }

    [Theory]
    [InlineData("sig", "RS256")]
    [InlineData("enc", "HS256")]
    [InlineData("both", null)]
    public async Task UpdateSecretAsync_WhenMetadataDoesNotFitTheKey_ReturnsBadRequest(
        string use,
        string? algorithm
    )
    {
        SetupClientLookup();
        SetupSecretUpdateValidation();
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        SetupClientNodeAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);
        var request = new UpdateSecretRequest
        {
            Use = use,
            Algorithm = algorithm,
            ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(2),
        };

        // Strict mocks: no UpdateSecretAsync / SaveChangesAsync setup, so a write would fail the test.
        var result = await Handler.UpdateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            request,
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
    }

    [Fact]
    public async Task UpdateSecretAsync_WhenKeyHasAKid_KeepsIt()
    {
        SetupClientLookup();
        SetupSecretUpdateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetSecretOrDefaultAsync(ClientId, "key-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new PersistedClientSecret
                {
                    TenantId = TenantId,
                    ClientId = ClientId,
                    Value = CreatePublicKeySecret("key-1", "client-kid"),
                }
            )
            .Verifiable();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        PersistedSecret? updated = null;
        MockClientStore
            .Setup(x =>
                x.UpdateSecretAsync(
                    ClientId,
                    It.IsAny<PersistedSecret>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback((string _, PersistedSecret secret, CancellationToken _) => updated = secret)
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);
        var request = new UpdateSecretRequest
        {
            Use = "sig",
            Algorithm = "PS256",
            ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(2),
        };

        var result = await Handler.UpdateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "key-1",
            request,
            ifMatch: null,
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);
        Assert.NotNull(updated);
        Assert.Equal("client-kid", updated.KeyId);
        Assert.Equal("PS256", updated.Algorithm);
    }

    [Fact]
    public async Task DeleteSecretAsync_WhenAuthorized_ReturnsNoContent()
    {
        SetupClientLookup();
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        MockClientStore
            .Setup(x => x.RemoveSecretAsync(ClientId, "secret-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.DeleteSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);
    }

    [Fact]
    public async Task DeleteSecretAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "missing", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((PersistedClientSecret?)null)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.DeleteSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "missing",
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task DeleteSecretAsync_AuthorizesAgainstTheClientNode()
    {
        SetupClientLookup();
        SetupClientSecretChangedAudit();
        SetupStore();
        MockClientStore
            .Setup(x =>
                x.GetSecretOrDefaultAsync(ClientId, "secret-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(CreateClientSecret())
            .Verifiable();
        object? capturedResource = null;
        SetupAuthorizationCapture(resource => capturedResource = resource);
        MockClientStore
            .Setup(x => x.RemoveSecretAsync(ClientId, "secret-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.DeleteSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);
        var node = Assert.IsType<ResourceNode>(capturedResource);
        Assert.Equal(TenantId, node.TenantId);
        Assert.Equal(ResourceNodeTypes.Client, node.ResourceType);
        Assert.Equal(ClientId, node.ResourceId);
    }

    [Fact]
    public async Task DeleteSecretAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no store setup, so opening the store or reading the client would fail the test.
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.DeleteSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task UpdateSecretAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no store setup, so opening the store or reading the client would fail the test.
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.UpdateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            UpdateSecretRequest(),
            ifMatch: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region RotateSecretAsync Tests

    [Fact]
    public async Task RotateSecretAsync_WhenAuthorized_AddsTheReplacementAndKeepsTheRotatedSecret()
    {
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        var rotated = CreatePersistedSecret("secret-1", "rotated-ct");
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", EmptyObject(), rotated))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId("secret-2");
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var protector = SetupGenerateSecretProtector();
        var expiresWhen = DateTimeOffset.UnixEpoch.AddYears(3);
        var replacement = CreatePersistedSecret("secret-2", "replacement-ct");
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
                    It.Is<SharedSecretRequest>(generate =>
                        generate.SecretId == "secret-2"
                        && generate.EntropyBits == 256
                        && generate.Use == rotated.Use
                        && generate.Algorithm == rotated.Algorithm
                        && generate.ExpiresWhen == expiresWhen
                    )
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = replacement,
                    SecretMaterial = Secret.Create<char>("revealed-material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, replacement, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = expiresWhen },
            "rotated-ct",
            CancellationToken.None
        );

        var created = Assert.IsType<Created<CreatedSecretResource>>(result);
        Assert.Equal("secret-2", created.Value?.SecretId);
        Assert.NotNull(created.Value);
        var material = created.Value.SecretMaterial;
        Assert.NotNull(material);
        var revealed = material.Reveal().ToString();
        Assert.Equal("revealed-material", revealed);
        Assert.Equal($"/tenants/{TenantId}/clients/{ClientId}/secrets/secret-2", created.Location);
        Assert.Equal("\"replacement-ct\"", httpContext.Response.Headers.ETag);
        MockManagementAuditRecorder.Verify(
            x =>
                x.RecordClientSecretChangedAsync(
                    httpContext,
                    TenantId,
                    ClientId,
                    "secret-2",
                    ResourceChangeTypes.Created,
                    It.IsAny<JsonElement?>()
                ),
            Times.Once
        );
        MockManagementAuditRecorder.Verify(
            x =>
                x.RecordClientSecretChangedAsync(
                    httpContext,
                    TenantId,
                    ClientId,
                    "secret-1",
                    ResourceChangeTypes.Deleted,
                    It.IsAny<JsonElement?>()
                ),
            Times.Never
        );
        MockManagementAuditRecorder.Verify(
            x =>
                x.RecordClientSecretChangedAsync(
                    httpContext,
                    TenantId,
                    ClientId,
                    "secret-1",
                    ResourceChangeTypes.Updated,
                    It.IsAny<JsonElement?>()
                ),
            Times.Never
        );
        MockAuthorizationService.Verify(
            x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object?>(resource =>
                        resource is ResourceNode
                        && ((ResourceNode)resource).TenantId == TenantId
                        && ((ResourceNode)resource).ResourceType == ResourceNodeTypes.Client
                        && ((ResourceNode)resource).ResourceId == ClientId
                    ),
                    It.Is<IEnumerable<IAuthorizationRequirement>>(r =>
                        r.Contains(Operations.Update)
                    )
                ),
            Times.Once
        );
        MockAuthorizationService.Verify(
            x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<object?>(),
                    It.Is<IEnumerable<IAuthorizationRequirement>>(r =>
                        r.Contains(Operations.Delete)
                    )
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task RotateSecretAsync_WhenTheClientUsesItsSecretAsAKey_IssuesTheReplacementForItsMethod()
    {
        // The replacement's form follows the method the client is registered for when it is rotated. See ADR-1391.
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        SetupStore();
        var rotated = CreatePersistedSecret("secret-1", "rotated-ct");
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", EmptyObject(), rotated))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId("secret-2");
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: true);

        var protector = SetupGenerateSecretProtector();
        var replacement = CreatePersistedSecret("secret-2", "replacement-ct");
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
                    It.Is<SharedSecretRequest>(generate => generate.SecretId == "secret-2")
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = replacement,
                    SecretMaterial = Secret.Create<char>("key-material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, replacement, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var feature = new CompletableResponseFeature();
        var httpContext = CreateHttpContext(authenticated: true);
        httpContext.Features.Set<IHttpResponseFeature>(feature);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(3) },
            "rotated-ct",
            CancellationToken.None
        );

        var created = Assert.IsType<Created<CreatedSecretResource>>(result);
        Assert.NotNull(created.Value);
        var material = created.Value.SecretMaterial;
        Assert.NotNull(material);
        var revealed = material.Reveal().ToString();
        Assert.Equal("key-material", revealed);

        await feature.CompleteAsync(CancellationToken.None);
        Assert.Throws<ObjectDisposedException>(() => material.Reveal().ToString());
    }

    [Fact]
    public async Task RotateSecretAsync_WhenRotatedExpiresWhenIsEarlier_ShortensTheRotatedSecretsExpiry()
    {
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        var grace = DateTimeOffset.UnixEpoch.AddMonths(1);
        var httpContext = await RotateWithGraceAsync(grace, CancellationToken.None);

        MockClientStore.Verify(
            x =>
                x.UpdateSecretAsync(
                    ClientId,
                    It.Is<PersistedSecret>(s =>
                        s.SecretId == "secret-1"
                        && s.ExpiresWhen == grace
                        && s.EncodedValue == "encoded"
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        MockManagementAuditRecorder.Verify(
            x =>
                x.RecordClientSecretChangedAsync(
                    httpContext,
                    TenantId,
                    ClientId,
                    "secret-1",
                    ResourceChangeTypes.Updated,
                    It.IsAny<JsonElement?>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task RotateSecretAsync_WhenRotatedExpiresWhenPrecedesTheSecretsCreation_StopsItAtItsCreation()
    {
        // A value in the past stops the rotated secret at once; its creation is the earliest instant its lifecycle
        // can hold, and its active window collapses with its expiry so the instants stay in order.
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        await RotateWithGraceAsync(DateTimeOffset.UnixEpoch.AddDays(-1), CancellationToken.None);

        MockClientStore.Verify(
            x =>
                x.UpdateSecretAsync(
                    ClientId,
                    It.Is<PersistedSecret>(s =>
                        s.SecretId == "secret-1"
                        && s.CreatedWhen == DateTimeOffset.UnixEpoch
                        && s.ActivatesWhen == DateTimeOffset.UnixEpoch
                        && s.RetiresWhen == DateTimeOffset.UnixEpoch
                        && s.ExpiresWhen == DateTimeOffset.UnixEpoch
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task RotateSecretAsync_WhenRotatedExpiresWhenIsLater_KeepsTheRotatedSecretsExpiry()
    {
        SetupSecretCreateValidation();
        SetupClientSecretChangedAudit();
        var httpContext = await RotateWithGraceAsync(
            DateTimeOffset.UnixEpoch.AddYears(5),
            CancellationToken.None
        );

        MockClientStore.Verify(
            x =>
                x.UpdateSecretAsync(
                    It.IsAny<string>(),
                    It.IsAny<PersistedSecret>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        MockManagementAuditRecorder.Verify(
            x =>
                x.RecordClientSecretChangedAsync(
                    httpContext,
                    TenantId,
                    ClientId,
                    "secret-1",
                    ResourceChangeTypes.Updated,
                    It.IsAny<JsonElement?>()
                ),
            Times.Never
        );
    }

    [Theory]
    [InlineData(64, 256)]
    [InlineData(256, 256)]
    [InlineData(344, 256)]
    [InlineData(688, 512)]
    public void GetReplacementEntropyBits_ReturnsTheStoredEntropyButAtLeastTheMinimum(
        int storedKeySizeBits,
        int expected
    )
    {
        Assert.Equal(
            expected,
            ClientApiEndpointHandler.GetReplacementEntropyBits(storedKeySizeBits)
        );
    }

    // Rotates "secret-1" (expiring a year after the epoch) with the given grace expiry for the rotated secret.
    private async ValueTask<HttpContext> RotateWithGraceAsync(
        DateTimeOffset rotatedExpiresWhen,
        CancellationToken cancellationToken
    )
    {
        SetupStore();
        var rotated = CreatePersistedSecret("secret-1", "rotated-ct");
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", EmptyObject(), rotated))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId("secret-2");
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var protector = SetupGenerateSecretProtector();
        var expiresWhen = DateTimeOffset.UnixEpoch.AddYears(3);
        var replacement = CreatePersistedSecret("secret-2", "replacement-ct");
        MockClientSecretIssuer
            .Setup(x =>
                x.GenerateClientSecret(
                    protector,
                    OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
                    It.Is<SharedSecretRequest>(generate => generate.SecretId == "secret-2")
                )
            )
            .Returns(
                new GeneratedSecret
                {
                    Secret = replacement,
                    SecretMaterial = Secret.Create<char>("revealed-material"),
                }
            )
            .Verifiable();
        MockClientStore
            .Setup(x => x.AddSecretAsync(ClientId, replacement, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        if (rotatedExpiresWhen < rotated.ExpiresWhen)
        {
            MockClientStore
                .Setup(x =>
                    x.UpdateSecretAsync(
                        ClientId,
                        It.IsAny<PersistedSecret>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(ValueTask.CompletedTask)
                .Verifiable();
        }
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest
            {
                ExpiresWhen = expiresWhen,
                RotatedExpiresWhen = rotatedExpiresWhen,
            },
            "rotated-ct",
            cancellationToken
        );

        Assert.IsType<Created<CreatedSecretResource>>(result);
        return httpContext;
    }

    [Fact]
    public async Task RotateSecretAsync_WhenSecretNotFound_ReturnsNotFound()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(3) },
            null,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task RotateSecretAsync_WhenForbidden_ReturnsForbiddenWithoutReadingTheClient()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no store setup, so opening the store or reading the client would fail the test.
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(3) },
            null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task RotateSecretAsync_WhenUpdateOfTheRotatedSecretIsDenied_ReturnsForbidden()
    {
        SetupRotateAuthorization(Operations.Create, AuthorizationResult.Success());
        SetupRotateAuthorization(Operations.Update, AuthorizationResult.Failed());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(3) },
            null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task RotateSecretAsync_WhenCreateIsDenied_ReturnsForbidden()
    {
        SetupRotateAuthorization(Operations.Create, AuthorizationResult.Failed());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(3) },
            null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    // Rotation is authorized as the create and the update it performs, so each requirement is set up on its own, and
    // only by the tests that reach it.
    private void SetupRotateAuthorization(
        IAuthorizationRequirement requirement,
        AuthorizationResult result
    ) =>
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<object?>(),
                    It.Is<IEnumerable<IAuthorizationRequirement>>(r => r.Contains(requirement))
                )
            )
            .ReturnsAsync(result)
            .Verifiable();

    [Fact]
    public async Task RotateSecretAsync_WhenIfMatchDiffers_ReturnsPreconditionFailed()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct", EmptyObject(), CreatePersistedSecret()))
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(3) },
            "stale-ct",
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status412PreconditionFailed, problem.StatusCode);
    }

    [Fact]
    public async Task RotateSecretAsync_WhenSecretIsAKey_ReturnsBadRequest()
    {
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                CreateClient("client-ct", EmptyObject(), CreatePublicKeySecret("secret-1", "kid-1"))
            )
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.RotateSecretAsync(
            httpContext,
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(3) },
            null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
    }

    [Fact]
    public async Task RotateSecretAsync_WhenTheReplacementIdIsTaken_ReturnsConflictWithoutGenerating()
    {
        SetupSecretCreateValidation();
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                CreateClient(
                    "client-ct",
                    EmptyObject(),
                    CreatePersistedSecret("secret-1", "rotated-ct"),
                    CreatePersistedSecret("generated-id")
                )
            )
            .Verifiable();
        SetupAuthorization(AuthorizationResult.Success());
        SetupResourceId();
        SetupRegisteredAuthenticationMethod(usesClientSecretAsKey: false);

        var result = await Handler.RotateSecretAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            "secret-1",
            new RotateSecretRequest { ExpiresWhen = DateTimeOffset.UnixEpoch.AddYears(3) },
            "rotated-ct",
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
        Assert.Equal(
            "A secret with the specified identifier already exists.",
            problem.ProblemDetails.Detail
        );
    }

    #endregion

    #region ListOwnersAsync Tests

    [Fact]
    public async Task ListOwnersAsync_WhenTheCallerMayChangeTheClient_ReportsItMayChangeTheOwners()
    {
        PrincipalDirectoryMocks.SetupDescribingEveryPrincipal(MockPrincipalDirectory);
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupStore();
        SetupClientLookup();
        SetupOwners();

        var result = await Handler.ListOwnersAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<RoleListResource>>(result);
        var value = json.Value;
        Assert.NotNull(value);
        Assert.Equal("principal-1", Assert.Single(value.Items).PrincipalId);
        Assert.True(value.CanChange);
    }

    [Fact]
    public async Task ListOwnersAsync_WhenTheCallerCannotCreateAtTheMachineClientsOwningNode_ReportsItMayNotChangeTheOwners()
    {
        PrincipalDirectoryMocks.SetupDescribingEveryPrincipal(MockPrincipalDirectory);
        SetupStore();
        SetupMachineClientLookup();
        SetupOwners();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupOwningNodeAuthorization(AuthorizationResult.Failed());

        var result = await Handler.ListOwnersAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<RoleListResource>>(result);
        var value = json.Value;
        Assert.NotNull(value);
        Assert.Equal("principal-1", Assert.Single(value.Items).PrincipalId);
        Assert.False(value.CanChange);
    }

    [Fact]
    public async Task ListOwnersAsync_WhenTheClientIsHostManaged_ReportsItMayNotChangeTheOwners()
    {
        PrincipalDirectoryMocks.SetupDescribingEveryPrincipal(MockPrincipalDirectory);
        SetupAuthorization(AuthorizationResult.Success());
        SetupStore();
        SetupClientLookup();
        SetupOwners();
        var handler = CreateHostManagedHandler();

        var result = await handler.ListOwnersAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<RoleListResource>>(result);
        var value = json.Value;
        Assert.NotNull(value);
        Assert.Equal("principal-1", Assert.Single(value.Items).PrincipalId);
        Assert.False(value.CanChange);
    }

    [Fact]
    public async Task ListOwnersAsync_WhenTheCallerMayOnlyReadTheClient_ReportsItMayNotChangeTheOwners()
    {
        PrincipalDirectoryMocks.SetupDescribingEveryPrincipal(MockPrincipalDirectory);
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupClientNodeAuthorization(Operations.Update, AuthorizationResult.Failed());
        SetupStore();
        SetupClientLookup();
        SetupOwners();

        var result = await Handler.ListOwnersAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<RoleListResource>>(result);
        var value = json.Value;
        Assert.NotNull(value);
        Assert.Equal("principal-1", Assert.Single(value.Items).PrincipalId);
        Assert.False(value.CanChange);
    }

    [Fact]
    public async Task ListOwnersAsync_WhenTheCallerMayNotReadTheClient_ReturnsForbiddenBeforeReadingTheClient()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no store manager factory setup, so reading the client would fail the test.
        var result = await Handler.ListOwnersAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region AddOwnerAsync Tests

    [Fact]
    public async Task AddOwnerAsync_WhenTheCallerCannotCreateAtTheMachineClientsOwningNode_ReturnsForbiddenWithoutAddingTheOwner()
    {
        SetupStore();
        SetupMachineClientLookup();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupOwningNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no ResourceOwnershipService setup, so an owner change would fail the test.
        var result = await Handler.AddOwnerAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            new AddRoleHolderRequest { PrincipalId = "principal-1" },
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task AddOwnerAsync_WhenTheCallerIsNotAuthorizedAtTheClient_ReturnsForbiddenBeforeReadingTheClient()
    {
        SetupClientNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no store manager factory setup, so reading the client would fail the test.
        var result = await Handler.AddOwnerAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            new AddRoleHolderRequest { PrincipalId = "principal-1" },
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task AddOwnerAsync_WhenTheClientIsHostManaged_ReturnsConflictWithoutWriting()
    {
        SetupAuthorization(AuthorizationResult.Success());
        SetupStore();
        SetupClientLookup();
        var handler = CreateHostManagedHandler();

        // Strict mocks: no ownership setup, so continuing past the refusal would fail the test.
        var result = await handler.AddOwnerAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            new AddRoleHolderRequest { PrincipalId = "principal-1" },
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    [Fact]
    public async Task AddOwnerAsync_WhenTheCallerMayChangeTheClient_GrantsTheOwnerRoleAndReturnsCreated()
    {
        PrincipalDirectoryMocks.SetupDescribingEveryPrincipal(MockPrincipalDirectory);
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupStore();
        SetupClientLookup();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockResourceOwnershipService
            .Setup(x =>
                x.AddAssignmentAsync(
                    MockStoreManager.Object,
                    TenantId,
                    ResourceNodeTypes.Client,
                    ClientId,
                    "principal-2",
                    BuiltInRoles.Owner,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new RoleAssignmentGrant
                {
                    Assignment = new PersistedRoleAssignment
                    {
                        TenantId = TenantId,
                        AssignmentId = "assignment-2",
                        PrincipalId = "principal-2",
                        RoleName = BuiltInRoles.Owner,
                        ResourceType = ResourceNodeTypes.Client,
                        ResourceId = ClientId,
                        ConcurrencyToken = "assignment-ct",
                    },
                    IsAdded = true,
                }
            )
            .Verifiable();
        var recorded = new List<RoleAssignmentChangedAuditEvent>();
        SetupRoleAssignmentChangedAuditCapture(recorded.Add);

        var result = await Handler.AddOwnerAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            new AddRoleHolderRequest { PrincipalId = "principal-2" },
            CancellationToken.None
        );

        var created = Assert.IsType<Created<RoleHolderResource>>(result);
        Assert.Equal(
            $"/tenants/{TenantId}/clients/{ClientId}/owners/principal-2",
            created.Location
        );
        var auditEvent = Assert.Single(recorded);
        Assert.Equal(ResourceChangeTypes.Created, auditEvent.ChangeType);
    }

    [Fact]
    public async Task AddOwnerAsync_WhenThePrincipalCannotHoldTheRole_ReturnsConflictWithoutSavingOrRecording()
    {
        PrincipalDirectoryMocks.SetupDescribingEveryPrincipal(MockPrincipalDirectory);
        // Strict mocks: no SaveChangesAsync and no audit setup, so saving or recording would fail the test.
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupStore();
        SetupClientLookup();
        MockResourceOwnershipService
            .Setup(x =>
                x.AddAssignmentAsync(
                    MockStoreManager.Object,
                    TenantId,
                    ResourceNodeTypes.Client,
                    ClientId,
                    "principal-2",
                    BuiltInRoles.Owner,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new RoleAssignmentGrant { Assignment = null, IsAdded = false })
            .Verifiable();

        var result = await Handler.AddOwnerAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            new AddRoleHolderRequest { PrincipalId = "principal-2" },
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    #endregion

    #region RemoveOwnerAsync Tests

    [Fact]
    public async Task RemoveOwnerAsync_WhenTheCallerCannotCreateAtTheMachineClientsOwningNode_ReturnsForbiddenWithoutRemovingTheOwner()
    {
        SetupStore();
        SetupMachineClientLookup();
        SetupClientNodeAuthorization(AuthorizationResult.Success());
        SetupOwningNodeAuthorization(AuthorizationResult.Failed());

        // Strict mocks: no ResourceOwnershipService setup, so an owner change would fail the test.
        var result = await Handler.RemoveOwnerAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            "principal-1",
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    #endregion

    #region DeleteClientAsync Tests

    [Fact]
    public async Task DeleteClientAsync_WhenPreconditionsPass_RemovesThePrincipalsRolesAndSavesUnscoped()
    {
        SetupAuthorizeDelete(error: null);
        SetupClientChangedAudit();
        SetupStore();
        var client = CreateClient("client-ct");
        client.PrincipalId = "principal-1";
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(client)
            .Verifiable();
        MockClientValidator
            .Setup(x =>
                x.ValidateDeleteAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();
        MockClientStore
            .Setup(x => x.RemoveAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true)
            .Verifiable();

        // The principal's assignments are stored under every tenant it holds a role in, so they are removed and the
        // removal is saved in an unscoped scope.
        var isUnscoped = false;
        var unscoped = MockRepository.Create<IDisposable>();
        unscoped.Setup(x => x.Dispose()).Callback(() => isUnscoped = false).Verifiable();
        MockAmbientTenantAccessor
            .Setup(x => x.BeginUnscoped(ClientApiEndpointHandler.PrincipalRoleRemovalReason))
            .Callback(() => isUnscoped = true)
            .Returns(unscoped.Object)
            .Verifiable();
        var roleAssignmentStore = MockRepository.Create<IRoleAssignmentStore>();
        MockStoreManager
            .Setup(x => x.GetStore<IRoleAssignmentStore>())
            .Returns(roleAssignmentStore.Object)
            .Verifiable();
        roleAssignmentStore
            .Setup(x => x.RemoveByPrincipalAsync("principal-1", It.IsAny<CancellationToken>()))
            .Callback(() => Assert.True(isUnscoped))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        MockStoreManager
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => Assert.True(isUnscoped))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.DeleteClientAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        Assert.IsType<NoContent>(result);
    }

    [Fact]
    public async Task DeleteClientAsync_WhenUnauthorized_ReturnsTheErrorWithoutReadingTheClient()
    {
        SetupAuthorizeDelete(Forbidden());

        // Strict mocks: no IStoreManagerFactory.CreateAsync setup, so reading the client would fail the test.
        var result = await Handler.DeleteClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task DeleteClientAsync_WhenValidatorReportsConflict_ReturnsProblem()
    {
        SetupAuthorizeDelete(error: null);
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        MockClientValidator
            .Setup(x =>
                x.ValidateDeleteAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new ManagementError
                {
                    StatusCode = StatusCodes.Status409Conflict,
                    Detail = "conflict",
                }
            )
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.DeleteClientAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    [Fact]
    public async Task DeleteClientAsync_WhenNotFound_ReturnsNotFound()
    {
        SetupAuthorizeDelete(error: null);
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();

        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.DeleteClientAsync(
            httpContext,
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var notFound = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task DeleteClientAsync_WhenTheClientIsHostManaged_ReturnsConflictWithoutWriting()
    {
        SetupAuthorizeDelete(error: null);
        SetupStore();
        MockClientStore
            .Setup(x => x.GetOrDefaultAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClient("client-ct"))
            .Verifiable();
        MockClientValidator
            .Setup(x =>
                x.ValidateDeleteAsync(
                    It.IsAny<PersistedClient>(),
                    It.IsAny<IStoreManager>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((ManagementError?)null)
            .Verifiable();
        var handler = CreateHostManagedHandler();

        // Strict mocks: no store-write or audit setup, so continuing past the refusal would fail the test.
        var result = await handler.DeleteClientAsync(
            CreateHttpContext(authenticated: true),
            TenantId,
            ClientId,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
    }

    #endregion

    #region Map Tests

    [Theory]
    [InlineData("POST", "/clients", new[] { 400, 401, 403, 404, 409, 412, 415 })]
    [InlineData("GET", "/clients", new[] { 400, 401, 403 })]
    [InlineData("GET", "/clients/{clientId}", new[] { 401, 403, 404 })]
    [InlineData("PATCH", "/clients/{clientId}", new[] { 400, 401, 403, 404, 409, 412, 415 })]
    [InlineData("DELETE", "/clients/{clientId}", new[] { 401, 403, 404, 409, 412 })]
    [InlineData("GET", "/clients/{clientId}/settings", new[] { 401, 403, 404 })]
    [InlineData("GET", "/clients/{clientId}/settings/limits", new[] { 401, 403, 404 })]
    [InlineData(
        "PATCH",
        "/clients/{clientId}/settings",
        new[] { 400, 401, 403, 404, 409, 412, 415 }
    )]
    [InlineData("GET", "/clients/{clientId}/effective-settings", new[] { 401, 403, 404 })]
    [InlineData("GET", "/clients/{clientId}/secrets", new[] { 401, 403, 404 })]
    [InlineData("POST", "/clients/{clientId}/secrets", new[] { 400, 401, 403, 404, 409, 412, 415 })]
    [InlineData(
        "POST",
        "/clients/{clientId}/secrets/import",
        new[] { 400, 401, 403, 404, 409, 412, 415 }
    )]
    [InlineData("GET", "/clients/{clientId}/secrets/{secretId}", new[] { 401, 403, 404 })]
    [InlineData(
        "GET",
        "/clients/{clientId}/secrets/{secretId}/public-key",
        new[] { 401, 403, 404 }
    )]
    [InlineData(
        "PUT",
        "/clients/{clientId}/secrets/{secretId}",
        new[] { 400, 401, 403, 404, 409, 412, 415 }
    )]
    [InlineData(
        "DELETE",
        "/clients/{clientId}/secrets/{secretId}",
        new[] { 401, 403, 404, 409, 412 }
    )]
    [InlineData(
        "POST",
        "/clients/{clientId}/secrets/{secretId}/rotate",
        new[] { 400, 401, 403, 404, 409, 412, 415 }
    )]
    [InlineData("GET", "/clients/{clientId}/owners", new[] { 401, 403, 404 })]
    [InlineData("POST", "/clients/{clientId}/owners", new[] { 400, 401, 403, 404, 409, 412, 415 })]
    [InlineData(
        "DELETE",
        "/clients/{clientId}/owners/{principalId}",
        new[] { 401, 403, 404, 409, 412 }
    )]
    [InlineData("GET", "/incoherent-clients", new[] { 400, 401, 403 })]
    public async Task Map_Always_DeclaresAndDescribesEveryProblemARouteAnswers(
        string httpMethod,
        string routePattern,
        int[] statusCodes
    )
    {
        Assert.Equal(
            statusCodes,
            await EndpointProblemMetadata.ReadStatusCodesAsync(
                Handler,
                httpMethod,
                routePattern,
                CancellationToken.None
            )
        );
        Assert.Empty(
            await EndpointProblemMetadata.ReadUndescribedStatusCodesAsync(
                Handler,
                httpMethod,
                routePattern,
                CancellationToken.None
            )
        );
    }

    #endregion

    #region MachineClientEndpointProvider Map Tests

    [Theory]
    [InlineData("POST", "/platform/clients", new[] { 400, 401, 403, 409, 412, 415 })]
    [InlineData("GET", "/platform/clients", new[] { 400, 401, 403 })]
    [InlineData("POST", "/teams/{teamId}/clients", new[] { 400, 401, 403, 404, 409, 412, 415 })]
    [InlineData("GET", "/teams/{teamId}/clients", new[] { 400, 401, 403 })]
    public async Task MachineClientEndpointProviderMap_Always_DeclaresAndDescribesEveryProblemARouteAnswers(
        string httpMethod,
        string routePattern,
        int[] statusCodes
    )
    {
        var provider = new MachineClientEndpointProvider(
            Handler,
            Options.Create(new CellOptions { IsControlPlane = true })
        );
        Assert.Equal(
            statusCodes,
            await EndpointProblemMetadata.ReadStatusCodesAsync(
                provider,
                httpMethod,
                routePattern,
                CancellationToken.None
            )
        );
        Assert.Empty(
            await EndpointProblemMetadata.ReadUndescribedStatusCodesAsync(
                provider,
                httpMethod,
                routePattern,
                CancellationToken.None
            )
        );
    }

    #endregion
}
