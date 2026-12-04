// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NCode.Buffers;
using NCode.Identity.Cryptography;
using NCode.Identity.Jose;
using NCode.Identity.OpenId.Accounts.DataContracts;
using NCode.Identity.OpenId.Accounts.Stores;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Passwords;
using NCode.Identity.OpenId.Environments;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.OpenId.Tenants;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Identity.Secrets.Persistence.Protection;
using NCode.Identity.Server.ConformanceEnvironment;
using NCode.Identity.Settings;
using Xunit;

namespace NCode.Identity.Server.Tests;

public class ConformanceSeedHandlerTests : SecretProtectionTestBase
{
    private const string WorkloadTenantId = "default";
    private const string SecretText = "conformance-secret-value";
    private const string GeneratedSecretId = "generated-secret-id";

    // The option holds the Base64Url of the secret's UTF-8 bytes.
    private static string EncodedSecret { get; } =
        BinaryTextEncoding.EncodeToString(
            SecureEncoding.UTF8.GetBytes(SecretText),
            BinaryTextFormat.Base64UrlStrict
        );

    private ConformanceSeedHandler CreateHandler(ConformanceSeedOptions options) =>
        CreateHandler(
            options,
            CreateStrictMock<ISettingSerializer>().Object,
            CreateStrictMock<IOpenIdEnvironmentProvider>().Object
        );

    private ConformanceSeedHandler CreateHandler(
        ConformanceSeedOptions options,
        ISettingSerializer settingSerializer,
        IOpenIdEnvironmentProvider openIdEnvironmentProvider,
        IClientKeyImporter? clientKeyImporter = null,
        CoherencePolicy? coherencePolicy = null,
        SeededLocalAccountValidator? seededLocalAccountValidator = null,
        LocalAccountStoreCatalog? localAccountStoreCatalog = null
    )
    {
        // Strict mocks: on the guard paths under test the secret, protector, crypto, and time dependencies are
        // untouched, and a client without a secret never loads the tenant's protector or asks for a secret.
        var mockClientSecretIssuer = CreateStrictMock<IClientSecretIssuer>();
        var mockSecretProtectorProvider = CreateStrictMock<ISecretProtectorProvider>();
        var mockCryptoService = CreateStrictMock<ICryptoService>();

        coherencePolicy ??= new CoherencePolicy(
            CreateStrictMock<IEffectiveSettingsResolver>().Object,
            CreateStrictMock<IClientCoherenceValidator>().Object
        );
        seededLocalAccountValidator ??= new SeededLocalAccountValidator(
            CreateStrictMock<IEffectiveSettingsResolver>().Object,
            CreateStrictMock<IPasswordPolicy>().Object
        );

        return new ConformanceSeedHandler(
            options,
            mockClientSecretIssuer.Object,
            mockSecretProtectorProvider.Object,
            clientKeyImporter ?? CreateStrictMock<IClientKeyImporter>().Object,
            mockCryptoService.Object,
            TimeProvider.System,
            new SeededClientValidator(
                settingSerializer,
                openIdEnvironmentProvider,
                coherencePolicy.Resolver,
                coherencePolicy.Validator
            ),
            seededLocalAccountValidator,
            localAccountStoreCatalog ?? LocalConnectionTestData.CreateCatalog(),
            NullLogger<ConformanceSeedHandler>.Instance
        );
    }

    private ConformanceSeedHandler CreateHandler(
        ConformanceSeedOptions options,
        ISettingSerializer settingSerializer,
        IOpenIdEnvironmentProvider openIdEnvironmentProvider,
        CoherencePolicy coherencePolicy,
        ServiceProvider secretServices,
        IClientSecretIssuer clientSecretIssuer
    )
    {
        // The real protector provider, and an issuer over the real generator, because the generator's
        // ImportSharedSecretVerifier takes a span that a Moq mock cannot set up. The crypto service hands out the id of
        // the one secret that the seed path creates.
        var mockCryptoService = CreateStrictMock<ICryptoService>();
        mockCryptoService
            .Setup(x => x.GenerateKey(16, BinaryEncodings.Base64Url))
            .Returns(GeneratedSecretId)
            .Verifiable();

        return new ConformanceSeedHandler(
            options,
            clientSecretIssuer,
            secretServices.GetRequiredService<ISecretProtectorProvider>(),
            CreateStrictMock<IClientKeyImporter>().Object,
            mockCryptoService.Object,
            TimeProvider.System,
            new SeededClientValidator(
                settingSerializer,
                openIdEnvironmentProvider,
                coherencePolicy.Resolver,
                coherencePolicy.Validator
            ),
            new SeededLocalAccountValidator(
                CreateStrictMock<IEffectiveSettingsResolver>().Object,
                CreateStrictMock<IPasswordPolicy>().Object
            ),
            LocalConnectionTestData.CreateCatalog(),
            NullLogger<ConformanceSeedHandler>.Instance
        );
    }

    private sealed record CoherencePolicy(
        IEffectiveSettingsResolver Resolver,
        IClientCoherenceValidator Validator
    );

    private CoherencePolicy CreateCoherencePolicy(params ClientCoherenceViolation[] violations)
    {
        var mockCollection = CreateLooseMock<ISettingCollection>();

        var mockResolver = CreateStrictMock<IEffectiveSettingsResolver>();
        mockResolver
            .Setup(x => x.ResolveTeamAsync("platform", It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCollection.Object)
            .Verifiable();
        mockResolver
            .Setup(x =>
                x.Resolve(
                    It.IsAny<IReadOnlySettingCollection>(),
                    It.IsAny<string>(),
                    It.IsAny<JsonElement>()
                )
            )
            .Returns(mockCollection.Object)
            .Verifiable();

        var mockValidator = CreateStrictMock<IClientCoherenceValidator>();
        mockValidator
            .Setup(x => x.Validate(mockCollection.Object, It.IsAny<JsonElement>()))
            .Returns(violations)
            .Verifiable();

        return new CoherencePolicy(mockResolver.Object, mockValidator.Object);
    }

    private SeededLocalAccountValidator CreateSeededLocalAccountValidator(
        PasswordPolicyResult result
    )
    {
        var mockCollection = CreateLooseMock<ISettingCollection>();

        var mockResolver = CreateStrictMock<IEffectiveSettingsResolver>();
        mockResolver
            .Setup(x => x.ResolveTeamAsync("platform", It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCollection.Object)
            .Verifiable();
        mockResolver
            .Setup(x =>
                x.Resolve(
                    It.IsAny<IReadOnlySettingCollection>(),
                    It.IsAny<string>(),
                    It.IsAny<JsonElement>()
                )
            )
            .Returns(mockCollection.Object)
            .Verifiable();
        mockResolver
            .Setup(x =>
                x.ResolveStored(
                    It.IsAny<IReadOnlySettingCollection>(),
                    OpenIdSettingScopes.Connection,
                    LocalConnectionTestData.ConnectionId,
                    It.IsAny<JsonElement>()
                )
            )
            .Returns(mockCollection.Object)
            .Verifiable();

        var mockPolicy = CreateStrictMock<IPasswordPolicy>();
        mockPolicy
            .Setup(x =>
                x.ValidateAsync(
                    It.IsAny<PasswordPolicyContext>(),
                    It.IsAny<ReadOnlyMemory<char>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(result)
            .Verifiable();

        return new SeededLocalAccountValidator(mockResolver.Object, mockPolicy.Object);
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

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_WhenNothingConfiguredToSeed_DoesNothing()
    {
        var handler = CreateHandler(new ConformanceSeedOptions { TestUserPassword = null });

        await handler.HandleAsync(
            CreateCommand(WorkloadTenantId, TenantPlane.Workload),
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_WhenNoTenantIsNamed_DoesNothing()
    {
        var handler = CreateHandler(
            new ConformanceSeedOptions { TestUserPassword = "conformance-password" }
        );

        await handler.HandleAsync(CreateCommand("root", TenantPlane.Root), CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WhenTenantDoesNotMatchConfiguredTarget_DoesNothing()
    {
        var handler = CreateHandler(
            new ConformanceSeedOptions
            {
                TestUserPassword = "conformance-password",
                TenantId = "tenant-a",
            }
        );

        await handler.HandleAsync(
            CreateCommand("tenant-b", TenantPlane.Workload),
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_WhenTestUserConfigured_SeedsAccountWithProfileClaims()
    {
        var options = new ConformanceSeedOptions
        {
            TenantId = WorkloadTenantId,
            TestUserName = "conformance-user",
            TestUserEmail = "conformance-user@localhost",
            TestUserGivenName = "Conformance",
            TestUserFamilyName = "User",
            TestUserPassword = "conformance-password",
        };
        var mockAccountStore = CreateStrictMock<ILocalAccountStore>();
        // The seeded identifiers are also looked up as another account's email address and user name.
        mockAccountStore
            .Setup(x =>
                x.GetByEmailOrDefaultAsync(
                    LocalConnectionTestData.ConnectionId,
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((PersistedLocalAccount?)null);
        mockAccountStore
            .Setup(x =>
                x.GetByUserNameOrDefaultAsync(
                    LocalConnectionTestData.ConnectionId,
                    It.Is<string>(value => value != "conformance-user"),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((PersistedLocalAccount?)null);
        var handler = CreateHandler(
            options,
            CreateStrictMock<ISettingSerializer>().Object,
            CreateStrictMock<IOpenIdEnvironmentProvider>().Object,
            seededLocalAccountValidator: CreateSeededLocalAccountValidator(
                PasswordPolicyResult.Accepted
            ),
            localAccountStoreCatalog: LocalConnectionTestData.CreateCatalog(mockAccountStore.Object)
        );

        var connection = LocalConnectionTestData.CreateConnection(WorkloadTenantId);
        var mockStoreManager = CreateStrictMock<IStoreManager>();
        mockStoreManager
            .Setup(x => x.GetStore<IConnectionStore>())
            .Returns(LocalConnectionTestData.CreateConnectionStore(connection))
            .Verifiable();
        mockAccountStore
            .Setup(x =>
                x.GetByUserNameOrDefaultAsync(
                    LocalConnectionTestData.ConnectionId,
                    "conformance-user",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((PersistedLocalAccount?)null)
            .Verifiable();

        PersistedLocalAccount? captured = null;
        mockAccountStore
            .Setup(x =>
                x.AddAsync(
                    It.IsAny<PersistedLocalAccount>(),
                    It.IsAny<ReadOnlyMemory<byte>?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(
                (PersistedLocalAccount account, ReadOnlyMemory<byte>? _, CancellationToken _) =>
                    captured = account
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        await handler.HandleAsync(
            CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
            CancellationToken.None
        );

        Assert.NotNull(captured);
        Assert.Equal(connection.ConnectionId, captured.ConnectionId);
        Assert.Equal("conformance-user@localhost", captured.Email);
        Assert.True(captured.EmailVerified);

        var claims = captured.Claims.ToDictionary(claim => claim.Type, claim => claim.Value);
        Assert.Equal("Conformance", claims[JoseClaimNames.Payload.GivenName]);
        Assert.Equal("User", claims[JoseClaimNames.Payload.FamilyName]);
        Assert.Equal("Conformance User", captured.DisplayName);
        Assert.DoesNotContain(JoseClaimNames.Payload.Name, claims.Keys);
    }

    [Fact]
    public async Task HandleAsync_WhenTheTestUserPasswordIsRefused_ThrowsNamingTheTestUser()
    {
        var options = new ConformanceSeedOptions
        {
            TenantId = WorkloadTenantId,
            TestUserName = "conformance-user",
            TestUserPassword = "short",
        };
        // No AddAsync setup: the strict store refuses an account that would be stored.
        var mockAccountStore = CreateStrictMock<ILocalAccountStore>();
        // The seeded identifiers are also looked up as another account's email address and user name.
        mockAccountStore
            .Setup(x =>
                x.GetByEmailOrDefaultAsync(
                    LocalConnectionTestData.ConnectionId,
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((PersistedLocalAccount?)null);
        mockAccountStore
            .Setup(x =>
                x.GetByUserNameOrDefaultAsync(
                    LocalConnectionTestData.ConnectionId,
                    It.Is<string>(value => value != "conformance-user"),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((PersistedLocalAccount?)null);
        var handler = CreateHandler(
            options,
            CreateStrictMock<ISettingSerializer>().Object,
            CreateStrictMock<IOpenIdEnvironmentProvider>().Object,
            seededLocalAccountValidator: CreateSeededLocalAccountValidator(
                PasswordPolicyResult.Rejected(
                    PasswordPolicyErrors.TooShort,
                    "The password must have at least 15 characters."
                )
            ),
            localAccountStoreCatalog: LocalConnectionTestData.CreateCatalog(mockAccountStore.Object)
        );

        var connection = LocalConnectionTestData.CreateConnection(WorkloadTenantId);
        var mockStoreManager = CreateStrictMock<IStoreManager>();
        mockStoreManager
            .Setup(x => x.GetStore<IConnectionStore>())
            .Returns(LocalConnectionTestData.CreateConnectionStore(connection))
            .Verifiable();
        mockAccountStore
            .Setup(x =>
                x.GetByUserNameOrDefaultAsync(
                    LocalConnectionTestData.ConnectionId,
                    "conformance-user",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((PersistedLocalAccount?)null)
            .Verifiable();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.HandleAsync(
                CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
                CancellationToken.None
            )
        );

        Assert.Contains("'conformance-user'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_WhenClientSettingsCannotBeHonored_ThrowsNamingTheClient()
    {
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var mockEnvironment = CreateLooseMock<OpenIdEnvironment>();
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(jsonOptions);
        var mockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        mockEnvironmentProvider.Setup(x => x.Get()).Returns(mockEnvironment.Object).Verifiable();

        var mockSettingSerializer = CreateStrictMock<ISettingSerializer>();
        mockSettingSerializer
            .Setup(x => x.ValidateSettings(It.IsAny<JsonElement>(), "client", jsonOptions))
            .Returns([
                new SettingError(
                    "grant_types_supported",
                    "The setting 'grant_types_supported' must list only grant types."
                ),
            ])
            .Verifiable();

        var options = new ConformanceSeedOptions
        {
            TenantId = WorkloadTenantId,
            Clients = new Dictionary<string, ConformanceClientSeed>(StringComparer.Ordinal)
            {
                ["client"] = new ConformanceClientSeed
                {
                    ClientSecret = "Y29uZm9ybWFuY2Utc2VjcmV0LWNsaWVudA",
                    RedirectUris = ["https://client.example/callback"],
                    GrantTypes = ["authorisation_code"],
                },
            },
            TestUserPassword = null,
        };
        var handler = CreateHandler(
            options,
            mockSettingSerializer.Object,
            mockEnvironmentProvider.Object
        );

        var mockStoreManager = CreateStrictMock<IStoreManager>();
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockStoreManager
            .Setup(x => x.GetStore<IClientStore>())
            .Returns(mockClientStore.Object)
            .Verifiable();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync("client", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.HandleAsync(
                CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
                CancellationToken.None
            )
        );

        Assert.Contains("'client'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'grant_types_supported'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_WhenClientConfigured_RegistersItsMethodAndAppliesDefaults()
    {
        // The registered token_endpoint_auth_method decides the client type, so a seeded client is confidential the
        // way a dynamically registered one is, and it is the only method the client may use — the registration alone
        // says so, without a per-client token_endpoint_auth_methods_supported. Unconfigured lists take their
        // defaults: the Basic OP grant types, and the server's PKCE methods (the setting is left out).
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var mockEnvironment = CreateLooseMock<OpenIdEnvironment>();
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(jsonOptions);
        var mockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        mockEnvironmentProvider.Setup(x => x.Get()).Returns(mockEnvironment.Object).Verifiable();

        // The validation result stops the seeding before the secret is stored, once the document is captured.
        JsonElement? capturedSettings = null;
        var mockSettingSerializer = CreateStrictMock<ISettingSerializer>();
        mockSettingSerializer
            .Setup(x => x.ValidateSettings(It.IsAny<JsonElement>(), "client", jsonOptions))
            .Callback(
                (JsonElement settings, string _, JsonSerializerOptions _) =>
                    capturedSettings = settings
            )
            .Returns([new SettingError("redirect_uris", "stop")])
            .Verifiable();

        var options = new ConformanceSeedOptions
        {
            TenantId = WorkloadTenantId,
            Clients = new Dictionary<string, ConformanceClientSeed>(StringComparer.Ordinal)
            {
                ["client"] = new ConformanceClientSeed
                {
                    ClientSecret = "Y29uZm9ybWFuY2Utc2VjcmV0LWNsaWVudA",
                    RedirectUris = ["https://client.example/callback"],
                    TokenEndpointAuthMethod = "client_secret_post",
                },
            },
            TestUserPassword = null,
        };
        var handler = CreateHandler(
            options,
            mockSettingSerializer.Object,
            mockEnvironmentProvider.Object
        );

        var mockStoreManager = CreateStrictMock<IStoreManager>();
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockStoreManager
            .Setup(x => x.GetStore<IClientStore>())
            .Returns(mockClientStore.Object)
            .Verifiable();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync("client", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.HandleAsync(
                CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
                CancellationToken.None
            )
        );

        Assert.NotNull(capturedSettings);
        var settingsDocument = capturedSettings.Value;
        Assert.Equal(
            "client_secret_post",
            settingsDocument.GetProperty("token_endpoint_auth_method").GetString()
        );
        Assert.False(
            settingsDocument.TryGetProperty("token_endpoint_auth_methods_supported", out _)
        );
        Assert.Equal(
            ["authorization_code", "refresh_token"],
            GetStrings(settingsDocument, "grant_types_supported")
        );
        Assert.False(settingsDocument.TryGetProperty("code_challenge_methods_supported", out _));
    }

    [Fact]
    public async Task HandleAsync_WhenClientHasOnlyKeySet_StoresImportedKeysAndProfiles()
    {
        // A FAPI client authenticates with its keys (private_key_jwt or self_signed_tls_client_auth), so it is seeded
        // without a secret: its credentials are exactly the keys the client-key policy imported from its key set.
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var mockEnvironment = CreateLooseMock<OpenIdEnvironment>();
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(jsonOptions);
        var mockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        mockEnvironmentProvider.Setup(x => x.Get()).Returns(mockEnvironment.Object).Verifiable();

        var mockSettingSerializer = CreateStrictMock<ISettingSerializer>();
        mockSettingSerializer
            .Setup(x => x.ValidateSettings(It.IsAny<JsonElement>(), "client", jsonOptions))
            .Returns([])
            .Verifiable();

        var importedKey = new PersistedSecretBuilder
        {
            SecretId = "key-1",
            KeyId = "key-1",
            Algorithm = "ES256",
            ExpiresWhen = DateTimeOffset.MaxValue,
            RetiresWhen = DateTimeOffset.MaxValue,
            SecretType = "ecc",
            SecretEncoding = "spki",
            EncodedValue = "public-key",
        }.Build();
        const string jwks = """{"keys":[{"kty":"EC","kid":"key-1"}]}""";
        var mockKeyImporter = CreateStrictMock<IClientKeyImporter>();
        IReadOnlyList<PersistedSecret>? importedKeys = [importedKey];
        string? importError = null;
        mockKeyImporter
            .Setup(x =>
                x.TryImportRegisteredKeySet(
                    It.Is<JsonElement>(keySet => keySet.GetRawText() == jwks),
                    It.IsAny<DateTimeOffset>(),
                    out importedKeys,
                    out importError
                )
            )
            .Returns(true)
            .Verifiable();

        var options = new ConformanceSeedOptions
        {
            TenantId = WorkloadTenantId,
            Clients = new Dictionary<string, ConformanceClientSeed>(StringComparer.Ordinal)
            {
                ["fapi1"] = new ConformanceClientSeed
                {
                    Jwks = jwks,
                    RedirectUris = ["https://client.example/callback"],
                    TokenEndpointAuthMethod = "private_key_jwt",
                    SecurityProfiles = ["fapi1-advanced"],
                },
            },
            TestUserPassword = null,
        };
        var handler = CreateHandler(
            options,
            mockSettingSerializer.Object,
            mockEnvironmentProvider.Object,
            mockKeyImporter.Object,
            CreateCoherencePolicy()
        );

        PersistedClient? storedClient = null;
        var mockStoreManager = CreateStrictMock<IStoreManager>();
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockStoreManager
            .Setup(x => x.GetStore<IClientStore>())
            .Returns(mockClientStore.Object)
            .Verifiable();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync("fapi1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();
        mockClientStore
            .Setup(x => x.AddAsync(It.IsAny<PersistedClient>(), It.IsAny<CancellationToken>()))
            .Callback((PersistedClient client, CancellationToken _) => storedClient = client)
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        await handler.HandleAsync(
            CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
            CancellationToken.None
        );

        Assert.NotNull(storedClient);
        Assert.Equal([importedKey], storedClient.Secrets.Value);
        var settingsDocument = storedClient.Settings.Value;
        Assert.Equal(
            "private_key_jwt",
            settingsDocument.GetProperty("token_endpoint_auth_method").GetString()
        );
        Assert.Equal(["fapi1-advanced"], GetStrings(settingsDocument, "security_profiles"));
    }

    [Fact]
    public async Task HandleAsync_WhenKeySetIsRefused_ThrowsNamingTheClient()
    {
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var mockEnvironment = CreateLooseMock<OpenIdEnvironment>();
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(jsonOptions);
        var mockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        mockEnvironmentProvider.Setup(x => x.Get()).Returns(mockEnvironment.Object).Verifiable();

        var mockSettingSerializer = CreateStrictMock<ISettingSerializer>();
        mockSettingSerializer
            .Setup(x => x.ValidateSettings(It.IsAny<JsonElement>(), "client", jsonOptions))
            .Returns([])
            .Verifiable();

        var mockKeyImporter = CreateStrictMock<IClientKeyImporter>();
        IReadOnlyList<PersistedSecret>? importedKeys = null;
        string? importError = "The key 'key-1' is a private key.";
        mockKeyImporter
            .Setup(x =>
                x.TryImportRegisteredKeySet(
                    It.IsAny<JsonElement>(),
                    It.IsAny<DateTimeOffset>(),
                    out importedKeys,
                    out importError
                )
            )
            .Returns(false)
            .Verifiable();

        var options = new ConformanceSeedOptions
        {
            TenantId = WorkloadTenantId,
            Clients = new Dictionary<string, ConformanceClientSeed>(StringComparer.Ordinal)
            {
                ["fapi1"] = new ConformanceClientSeed
                {
                    Jwks = """{"keys":[{"kty":"EC","kid":"key-1","d":"private"}]}""",
                    RedirectUris = ["https://client.example/callback"],
                    TokenEndpointAuthMethod = "private_key_jwt",
                },
            },
            TestUserPassword = null,
        };
        var handler = CreateHandler(
            options,
            mockSettingSerializer.Object,
            mockEnvironmentProvider.Object,
            mockKeyImporter.Object,
            CreateCoherencePolicy()
        );

        var mockStoreManager = CreateStrictMock<IStoreManager>();
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockStoreManager
            .Setup(x => x.GetStore<IClientStore>())
            .Returns(mockClientStore.Object)
            .Verifiable();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync("fapi1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.HandleAsync(
                CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
                CancellationToken.None
            )
        );

        Assert.Contains("'fapi1'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("is a private key", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_WhenTheClientSettingsAreIncoherent_ThrowsNamingTheClient()
    {
        const string redirectUri = "http://client.example/callback";

        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var mockEnvironment = CreateLooseMock<OpenIdEnvironment>();
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(jsonOptions);
        var mockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        mockEnvironmentProvider.Setup(x => x.Get()).Returns(mockEnvironment.Object).Verifiable();

        var mockSettingSerializer = CreateStrictMock<ISettingSerializer>();
        mockSettingSerializer
            .Setup(x => x.ValidateSettings(It.IsAny<JsonElement>(), "client", jsonOptions))
            .Returns([])
            .Verifiable();

        var options = new ConformanceSeedOptions
        {
            TenantId = WorkloadTenantId,
            Clients = new Dictionary<string, ConformanceClientSeed>(StringComparer.Ordinal)
            {
                ["client"] = new ConformanceClientSeed
                {
                    ClientSecret = "Y29uZm9ybWFuY2Utc2VjcmV0LWNsaWVudA",
                    RedirectUris = [redirectUri],
                },
            },
            TestUserPassword = null,
        };
        var handler = CreateHandler(
            options,
            mockSettingSerializer.Object,
            mockEnvironmentProvider.Object,
            coherencePolicy: CreateCoherencePolicy(
                new ClientCoherenceViolation(
                    OpenIdSettingNames.RedirectUris,
                    redirectUri,
                    OpenIdSettingNames.RedirectUriKindsSupported
                )
            )
        );

        var mockStoreManager = CreateStrictMock<IStoreManager>();
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockStoreManager
            .Setup(x => x.GetStore<IClientStore>())
            .Returns(mockClientStore.Object)
            .Verifiable();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync("client", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.HandleAsync(
                CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
                CancellationToken.None
            )
        );

        Assert.Contains("'client'", exception.Message, StringComparison.Ordinal);
        Assert.Contains(redirectUri, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("client_secret_basic", false)]
    [InlineData("client_secret_post", false)]
    [InlineData("client_secret_jwt", true)]
    public async Task HandleAsync_WhenClientHasASecret_StoresItProtectedUnderTheTenantsMasterKey(
        string tokenEndpointAuthMethod,
        bool usesClientSecretAsKey
    )
    {
        // The settings pass the validation and the coherence rules, so the seeding reaches the secret: it is imported
        // through the real generator and protected with the master key of the tenant that the client is seeded into.
        var owner = SecretOwner.ForTenant(WorkloadTenantId);
        var secretServices = CreateSecretServices(owner);
        var issuer = new TestClientSecretIssuer(
            secretServices.GetRequiredService<ISecretGenerator>(),
            usesClientSecretAsKey ? [tokenEndpointAuthMethod] : []
        );

        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var mockEnvironment = CreateLooseMock<OpenIdEnvironment>();
        mockEnvironment.Setup(x => x.JsonSerializerOptions).Returns(jsonOptions);
        var mockEnvironmentProvider = CreateStrictMock<IOpenIdEnvironmentProvider>();
        mockEnvironmentProvider.Setup(x => x.Get()).Returns(mockEnvironment.Object).Verifiable();

        var mockSettingSerializer = CreateStrictMock<ISettingSerializer>();
        mockSettingSerializer
            .Setup(x => x.ValidateSettings(It.IsAny<JsonElement>(), "client", jsonOptions))
            .Returns([])
            .Verifiable();

        var options = new ConformanceSeedOptions
        {
            TenantId = WorkloadTenantId,
            Clients = new Dictionary<string, ConformanceClientSeed>(StringComparer.Ordinal)
            {
                ["client"] = new ConformanceClientSeed
                {
                    ClientSecret = EncodedSecret,
                    RedirectUris = ["https://client.example/callback"],
                    TokenEndpointAuthMethod = tokenEndpointAuthMethod,
                },
            },
            TestUserPassword = null,
        };
        var handler = CreateHandler(
            options,
            mockSettingSerializer.Object,
            mockEnvironmentProvider.Object,
            CreateCoherencePolicy(),
            secretServices,
            issuer
        );

        PersistedClient? storedClient = null;
        var mockStoreManager = CreateStrictMock<IStoreManager>();
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockStoreManager
            .Setup(x => x.GetStore<IClientStore>())
            .Returns(mockClientStore.Object)
            .Verifiable();
        mockClientStore
            .Setup(x => x.GetOrDefaultAsync("client", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PersistedClient?)null)
            .Verifiable();
        mockClientStore
            .Setup(x => x.AddAsync(It.IsAny<PersistedClient>(), It.IsAny<CancellationToken>()))
            .Callback((PersistedClient client, CancellationToken _) => storedClient = client)
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        await handler.HandleAsync(
            CreateCommand(WorkloadTenantId, TenantPlane.Workload, mockStoreManager.Object),
            CancellationToken.None
        );

        Assert.NotNull(storedClient);
        Assert.Equal(WorkloadTenantId, storedClient.TenantId);
        Assert.Equal("client", storedClient.ClientId);
        Assert.Equal([tokenEndpointAuthMethod], issuer.IssuedMethods);
        // A secret client_secret_jwt keys an HMAC from is kept reversible; any other is stored as a verifier.
        var secret = Assert.Single(storedClient.Secrets.Value);
        if (usesClientSecretAsKey)
        {
            await AssertSecretIsProtectedUnderTenantAsync(
                secretServices,
                owner,
                secret,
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
                secret,
                GeneratedSecretId,
                SecretText,
                CancellationToken.None
            );
        }
    }

    private static IEnumerable<string?> GetStrings(JsonElement jsonElement, string propertyName) =>
        jsonElement
            .GetProperty(propertyName)
            .EnumerateArray()
            .Select(element => element.GetString());

    #endregion
}
