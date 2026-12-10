// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Moq;
using NCode.Buffers;
using NCode.Identity.Cryptography;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Endpoints.Registration;
using NCode.Identity.OpenId.Authentication.Endpoints.Registration.Grants;
using NCode.Identity.OpenId.Authentication.Endpoints.Registration.Messages;
using NCode.Identity.OpenId.Authentication.Persistence;
using NCode.Identity.OpenId.Authentication.ResourceServers;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Management.Endpoints;
using NCode.Identity.OpenId.Messages;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Identity.Secrets.Persistence.Protection;
using NCode.Identity.Settings;
using NCode.Jose.JsonWebKeys;
using NCode.Jwk;
using NCode.Secrets;
using NCode.Secrets.Keys;
using NCode.Secrets.KeyTypes;
using Xunit;

namespace NCode.Identity.OpenId.Core.Tests.Endpoints.Registration;

public class DefaultClientRegistrationEndpointHandlerTests : BaseTests
{
    #region Scaffold

    private DefaultClientRegistrationEndpointHandler CreateHandler() =>
        CreateHandler(CreateStrictMock<IClientScopeService>().Object);

    private DefaultClientRegistrationEndpointHandler CreateHandler(
        IClientScopeService clientScopeService
    ) =>
        CreateHandler(
            clientScopeService,
            CreateStrictMock<ISecretSerializer>().Object,
            CreateStrictMock<ISecretKeyTypeCatalog>().Object
        );

    private DefaultClientRegistrationEndpointHandler CreateHandler(
        IClientScopeService clientScopeService,
        ISecretSerializer secretSerializer,
        ISecretKeyTypeCatalog secretKeyTypeCatalog,
        IClientCoherenceValidator? clientCoherenceValidator = null,
        IClientSecretIssuer? clientSecretIssuer = null,
        ICryptoService? cryptoService = null,
        ISecretProtectorProvider? secretProtectorProvider = null,
        IPersistedGrantService? persistedGrantService = null,
        IJsonWebKeyProjectionCatalog? jsonWebKeyProjectionCatalog = null
    ) =>
        new(
            TimeProvider.System,
            CreateStrictMock<LinkGenerator>().Object,
            cryptoService ?? CreateStrictMock<ICryptoService>().Object,
            clientSecretIssuer ?? CreateStrictMock<IClientSecretIssuer>().Object,
            CreateStrictMock<IClientKeyImporter>().Object,
            secretSerializer,
            secretProtectorProvider ?? CreateStrictMock<ISecretProtectorProvider>().Object,
            secretKeyTypeCatalog,
            jsonWebKeyProjectionCatalog ?? CreateStrictMock<IJsonWebKeyProjectionCatalog>().Object,
            CreateStrictMock<IStoreManagerFactory>().Object,
            persistedGrantService ?? CreateStrictMock<IPersistedGrantService>().Object,
            CreateStrictMock<IInitialAccessTokenValidator>().Object,
            CreateStrictMock<ISectorIdentifierValidator>().Object,
            clientScopeService,
            CreateStrictMock<ISettingSerializer>().Object,
            clientCoherenceValidator ?? CreateStrictMock<IClientCoherenceValidator>().Object
        );

    private IJsonWebKeyProjectionCatalog CreateProjectionCatalog(
        string secretType,
        SecretKey secretKey,
        JsonWebKey exportedJwk
    )
    {
        var mockProjection = CreateStrictMock<IJsonWebKeyProjection>();
        mockProjection.Setup(x => x.ExportPublicKey(secretKey)).Returns(exportedJwk).Verifiable();
        IJsonWebKeyProjection? projection = mockProjection.Object;
        var mockCatalog = CreateStrictMock<IJsonWebKeyProjectionCatalog>();
        mockCatalog.Setup(x => x.TryGet(secretType, out projection)).Returns(true).Verifiable();
        return mockCatalog.Object;
    }

    private (IOpenIdErrorFactory factory, Func<string?> capturedCode) CreateErrorFactory()
    {
        string? capturedCode = null;
        var mockErrorFactory = CreateLooseMock<IOpenIdErrorFactory>();
        var mockError = CreateLooseMock<IOpenIdError>();
        mockErrorFactory
            .Setup(x => x.Create(It.IsAny<string>()))
            .Callback<string>(code => capturedCode = code)
            .Returns(mockError.Object);
        return (mockErrorFactory.Object, () => capturedCode);
    }

    #endregion

    #region ValidateMetadata

    [Fact]
    public void ValidateMetadata_EmptyAuthMethod_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest { TokenEndpointAuthMethod = string.Empty };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_PrivateKeyJwtWithoutKeys_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.PrivateKeyJwt,
        };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_AuthorizationCodeWithoutRedirectUris_ReturnsInvalidRedirectUri()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest();

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidRedirectUri, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_InvalidRedirectUri_ReturnsInvalidRedirectUri()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest { RedirectUris = ["not-an-absolute-uri"] };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidRedirectUri, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_RedirectUriWithFragment_ReturnsInvalidRedirectUri()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback#fragment"],
        };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidRedirectUri, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_ValidMinimal_AppliesDefaults()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest { RedirectUris = ["https://example.com/callback"] };

        var error = handler.ValidateMetadata(factory, request, out var resolved);

        Assert.Null(error);
        Assert.Equal(
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            resolved.TokenEndpointAuthMethod
        );
        Assert.Equal([OpenIdProtocol.GrantTypes.AuthorizationCode], resolved.GrantTypes);
        Assert.Equal([OpenIdProtocol.ResponseTypes.Code], resolved.ResponseTypes);
    }

    [Fact]
    public void ValidateMetadata_ClientCredentials_NoRedirectRequired()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
        };

        var error = handler.ValidateMetadata(factory, request, out var resolved);

        Assert.Null(error);
        Assert.Empty(resolved.RedirectUris);
        Assert.Empty(resolved.ResponseTypes);
    }

    [Fact]
    public void ValidateMetadata_HttpBackChannelLogoutUri_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            BackchannelLogoutUri = "http://client.example/logout",
        };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_ResponseTypeNamesInAnyOrder_ResolvesTheCanonicalForm()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            GrantTypes =
            [
                OpenIdProtocol.GrantTypes.AuthorizationCode,
                OpenIdProtocol.GrantTypes.Implicit,
            ],
            ResponseTypes = ["id_token code", OpenIdProtocol.ResponseTypes.CodeIdToken],
        };

        var error = handler.ValidateMetadata(factory, request, out var resolved);

        Assert.Null(error);
        Assert.Equal([OpenIdProtocol.ResponseTypes.CodeIdToken], resolved.ResponseTypes);
    }

    [Fact]
    public void ValidateMetadata_ResponseTypesWithoutGrantTypes_DefaultsToTheGrantTypesTheyUse()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            ResponseTypes = [OpenIdProtocol.ResponseTypes.CodeIdToken],
        };

        var error = handler.ValidateMetadata(factory, request, out var resolved);

        Assert.Null(error);
        Assert.Equal(
            [OpenIdProtocol.GrantTypes.AuthorizationCode, OpenIdProtocol.GrantTypes.Implicit],
            resolved.GrantTypes
        );
    }

    [Fact]
    public void ValidateMetadata_GrantTypeOfAResponseTypeNotRegistered_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            GrantTypes = [OpenIdProtocol.GrantTypes.AuthorizationCode],
            ResponseTypes = [OpenIdProtocol.ResponseTypes.CodeIdToken],
        };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_ImplicitGrantWithoutResponseTypes_ReturnsInvalidClientMetadata()
    {
        // The default response type is 'code', which uses the authorization_code grant the client did not register.
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            GrantTypes = [OpenIdProtocol.GrantTypes.Implicit],
        };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_EmptyResponseTypeValue_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            ResponseTypes = [string.Empty],
        };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_UnsupportedSubjectType_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            SubjectType = "bogus",
        };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_PairwiseMultipleHostsWithoutSectorUri_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://a.example.com/callback", "https://b.example.com/callback"],
            SubjectType = OpenIdProtocol.SubjectTypes.Pairwise,
        };

        var error = handler.ValidateMetadata(factory, request, out _);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateMetadata_PairwiseSingleHostWithoutSectorUri_IsValid()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/one", "https://example.com/two"],
            SubjectType = OpenIdProtocol.SubjectTypes.Pairwise,
        };

        var error = handler.ValidateMetadata(factory, request, out var resolved);

        Assert.Null(error);
        Assert.Equal(OpenIdProtocol.SubjectTypes.Pairwise, resolved.SubjectType);
    }

    [Fact]
    public void ValidateMetadata_PairwiseWithSectorUri_ResolvesSectorUri()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://a.example.com/callback", "https://b.example.com/callback"],
            SubjectType = OpenIdProtocol.SubjectTypes.Pairwise,
            SectorIdentifierUri = "https://sector.example.com/uris.json",
        };

        var error = handler.ValidateMetadata(factory, request, out var resolved);

        Assert.Null(error);
        Assert.Equal("https://sector.example.com/uris.json", resolved.SectorIdentifierUri);
    }

    #endregion

    #region ValidateCoherence

    private static JsonElement CoherenceSettingsJson { get; } =
        JsonSerializer.SerializeToElement(new Dictionary<string, object>());

    private (
        DefaultClientRegistrationEndpointHandler handler,
        IReadOnlySettingCollection tenantSettings
    ) CreateCoherenceHandler(params ClientCoherenceViolation[] violations)
    {
        var tenantSettings = CreateLooseMock<IReadOnlySettingCollection>().Object;
        var mockValidator = CreateStrictMock<IClientCoherenceValidator>();
        mockValidator
            .Setup(x => x.Validate(tenantSettings, It.IsAny<JsonElement>()))
            .Returns(violations)
            .Verifiable();
        var handler = CreateHandler(
            CreateStrictMock<IClientScopeService>().Object,
            CreateStrictMock<ISecretSerializer>().Object,
            CreateStrictMock<ISecretKeyTypeCatalog>().Object,
            clientCoherenceValidator: mockValidator.Object
        );
        return (handler, tenantSettings);
    }

    [Fact]
    public void ValidateCoherence_WhenCoherent_ReturnsNull()
    {
        var (handler, tenantSettings) = CreateCoherenceHandler();
        var (factory, _) = CreateErrorFactory();

        var error = handler.ValidateCoherence(factory, tenantSettings, CoherenceSettingsJson);

        Assert.Null(error);
    }

    [Fact]
    public void ValidateCoherence_WhenARedirectUriIsRefused_ReturnsInvalidRedirectUri()
    {
        var (handler, tenantSettings) = CreateCoherenceHandler(
            new ClientCoherenceViolation(
                OpenIdSettingNames.RedirectUris,
                "https://example.com/callback",
                OpenIdSettingNames.RedirectUriKindsSupported
            )
        );
        var (factory, capturedCode) = CreateErrorFactory();

        var error = handler.ValidateCoherence(factory, tenantSettings, CoherenceSettingsJson);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidRedirectUri, capturedCode());
    }

    [Fact]
    public void ValidateCoherence_WhenAnAlgorithmIsRefused_ReturnsInvalidClientMetadata()
    {
        var (handler, tenantSettings) = CreateCoherenceHandler(
            new ClientCoherenceViolation(
                OpenIdSettingNames.IdTokenSignedResponseAlg,
                "ES256",
                OpenIdSettingNames.IdTokenSigningAlgValuesSupported
            )
        );
        var (factory, capturedCode) = CreateErrorFactory();

        var error = handler.ValidateCoherence(factory, tenantSettings, CoherenceSettingsJson);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    #endregion

    #region ValidateAuthenticationMetadata

    private const string KeySetWithoutCertificate = """
        {"keys":[{"kty":"EC","crv":"P-256","kid":"k1","x":"x","y":"y"}]}
        """;

    private const string KeySetWithCertificate = """
        {"keys":[{"kty":"EC","crv":"P-256","kid":"k1","x":"x","y":"y","x5c":["MIIB"]}]}
        """;

    private static JsonElement ParseKeySet(string json) =>
        JsonSerializer.Deserialize<JsonElement>(json);

    [Fact]
    public void ValidateAuthenticationMetadata_PrivateKeyJwtWithJwksUri_ReturnsNull()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest { JwksUri = "https://client.example.com/jwks" };

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.PrivateKeyJwt
        );

        Assert.Null(error);
    }

    [Fact]
    public void ValidateAuthenticationMetadata_PrivateKeyJwtWithoutKeys_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest();

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.PrivateKeyJwt
        );

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateAuthenticationMetadata_SelfSignedWithoutKeys_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest();

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.SelfSignedTlsClientAuth
        );

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateAuthenticationMetadata_SelfSignedWithJwksWithoutCertificate_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest { Jwks = ParseKeySet(KeySetWithoutCertificate) };

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.SelfSignedTlsClientAuth
        );

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateAuthenticationMetadata_SelfSignedWithJwksCertificate_ReturnsNull()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest { Jwks = ParseKeySet(KeySetWithCertificate) };

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.SelfSignedTlsClientAuth
        );

        Assert.Null(error);
    }

    [Fact]
    public void ValidateAuthenticationMetadata_TlsClientAuthWithOneIdentity_ReturnsNull()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest { TlsClientAuthSanDns = "client.example.com" };

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.TlsClientAuth
        );

        Assert.Null(error);
    }

    [Fact]
    public void ValidateAuthenticationMetadata_TlsClientAuthWithoutIdentity_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest();

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.TlsClientAuth
        );

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateAuthenticationMetadata_TlsClientAuthWithTwoIdentities_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            TlsClientAuthSubjectDn = "CN=client",
            TlsClientAuthSanDns = "client.example.com",
        };

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.TlsClientAuth
        );

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateAuthenticationMetadata_IdentityForAnotherMethod_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest { TlsClientAuthSanDns = "client.example.com" };

        var error = handler.ValidateAuthenticationMetadata(
            factory,
            request,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic
        );

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    #endregion

    #region BuildSettingsObject

    [Fact]
    public void BuildSettingsObject_MapsTlsClientAuthIdentity()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            TlsClientAuthSubjectDn = "CN=client",
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.TlsClientAuth,
            GrantTypes = [OpenIdProtocol.GrantTypes.AuthorizationCode],
            ResponseTypes = [OpenIdProtocol.ResponseTypes.Code],
            RedirectUris = ["https://example.com/callback"],
        };

        var settings = handler.BuildSettingsObject(request, resolved);

        Assert.Equal(
            "CN=client",
            settings[OpenIdSettingNames.TlsClientAuthSubjectDn]!.GetValue<string>()
        );
        Assert.False(settings.ContainsKey(OpenIdSettingNames.TlsClientAuthSanDns));
    }

    [Fact]
    public void BuildSettingsObject_MapsFunctionalAndInformationalFields()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            Scope = "openid profile email",
            ClientName = "My Client",
            Contacts = ["admin@example.com"],
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.AuthorizationCode],
            ResponseTypes = [OpenIdProtocol.ResponseTypes.Code],
            RedirectUris = ["https://example.com/callback"],
        };

        var settings = handler.BuildSettingsObject(request, resolved);

        Assert.Equal(
            "client_secret_basic",
            settings[OpenIdSettingNames.TokenEndpointAuthMethod]!.GetValue<string>()
        );
        Assert.Equal("My Client", settings[OpenIdSettingNames.ClientName]!.GetValue<string>());
        Assert.NotNull(settings[OpenIdSettingNames.RedirectUris]);
        Assert.NotNull(settings[OpenIdSettingNames.Contacts]);
    }

    [Fact]
    public void BuildSettingsObject_WhenScopeRequested_DoesNotStoreIt()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            Scope = "openid profile email",
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.AuthorizationCode],
            ResponseTypes = [OpenIdProtocol.ResponseTypes.Code],
            RedirectUris = ["https://example.com/callback"],
        };

        var settings = handler.BuildSettingsObject(request, resolved);

        // The scopes a client may request come from resource servers and grants, never from a stored setting.
        Assert.DoesNotContain(
            settings,
            pair => pair.Key.Contains("scope", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void BuildSettingsObject_MapsSubjectTypeAndSectorIdentifierUri()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            SubjectType = OpenIdProtocol.SubjectTypes.Pairwise,
            SectorIdentifierUri = "https://sector.example.com/uris.json",
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.AuthorizationCode],
            ResponseTypes = [OpenIdProtocol.ResponseTypes.Code],
            RedirectUris = ["https://example.com/callback"],
            SubjectType = OpenIdProtocol.SubjectTypes.Pairwise,
            SectorIdentifierUri = "https://sector.example.com/uris.json",
        };

        var settings = handler.BuildSettingsObject(request, resolved);

        Assert.Equal(
            OpenIdProtocol.SubjectTypes.Pairwise,
            settings[OpenIdSettingNames.SubjectType]!.GetValue<string>()
        );
        Assert.Equal(
            "https://sector.example.com/uris.json",
            settings[OpenIdSettingNames.SectorIdentifierUri]!.GetValue<string>()
        );
    }

    [Fact]
    public void BuildSettingsObject_WhenCertificateBoundTokensAreRequested_StoresTheRequirement()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest { TlsClientCertificateBoundAccessTokens = true };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.TlsClientAuth,
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            ResponseTypes = [],
            RedirectUris = [],
        };

        var settings = handler.BuildSettingsObject(request, resolved);
        var response = handler.ToResponse(
            CreateClient(JsonSerializer.SerializeToElement(settings))
        );

        // The RFC 8705 §3.4 member is the client's requirement, never the server's support.
        Assert.True(
            settings[
                OpenIdSettingNames.RequireTlsClientCertificateBoundAccessTokens
            ]!.GetValue<bool>()
        );
        Assert.False(
            settings.ContainsKey(OpenIdSettingNames.TlsClientCertificateBoundAccessTokens)
        );
        Assert.True(response.TlsClientCertificateBoundAccessTokens);
    }

    [Fact]
    public void BuildSettingsObject_WhenDPoPBoundTokensAreRequested_StoresTheRequirement()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest { DPoPBoundAccessTokens = true };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            ResponseTypes = [],
            RedirectUris = [],
        };

        var settings = handler.BuildSettingsObject(request, resolved);
        var response = handler.ToResponse(
            CreateClient(JsonSerializer.SerializeToElement(settings))
        );

        // The RFC 9449 §5.2 member is the client's requirement, never the server's support.
        Assert.True(settings[OpenIdSettingNames.RequireDPoPBoundAccessTokens]!.GetValue<bool>());
        Assert.False(settings.ContainsKey(OpenIdSettingNames.DPoPSigningAlgValuesSupported));
        Assert.True(response.DPoPBoundAccessTokens);
    }

    #endregion

    #region ToResponse

    [Fact]
    public void ToResponse_ReconstructsMetadataFromSettings()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://example.com/callback"],
            Scope = "openid profile",
            ClientName = "My Client",
            LogoUri = "https://example.com/logo.png",
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.AuthorizationCode],
            ResponseTypes = [OpenIdProtocol.ResponseTypes.Code],
            RedirectUris = ["https://example.com/callback"],
        };
        var settings = handler.BuildSettingsObject(request, resolved);

        var settingsElement = JsonSerializer.SerializeToElement(settings);
        var client = CreateClient(settingsElement);

        var response = handler.ToResponse(client);

        Assert.Equal("client-1", response.ClientId);
        Assert.Equal("client_secret_basic", response.TokenEndpointAuthMethod);
        Assert.Equal("My Client", response.ClientName);
        Assert.Equal("https://example.com/logo.png", response.LogoUri);
        Assert.Null(response.Scope);
        Assert.Equal(["https://example.com/callback"], response.RedirectUris);
        Assert.Equal([OpenIdProtocol.GrantTypes.AuthorizationCode], response.GrantTypes);
        Assert.Equal([OpenIdProtocol.ResponseTypes.Code], response.ResponseTypes);
    }

    [Fact]
    public void ToResponse_WhenNoResponseTypeIsRegistered_ReportsAnEmptyList()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest();
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            ResponseTypes = [],
            RedirectUris = [],
        };
        var settings = handler.BuildSettingsObject(request, resolved);
        var client = CreateClient(JsonSerializer.SerializeToElement(settings));

        var response = handler.ToResponse(client);

        // An omitted response_types would read as the RFC 7591 default ('code').
        Assert.NotNull(response.ResponseTypes);
        Assert.Empty(response.ResponseTypes);
    }

    [Fact]
    public void BuildSettingsObject_WhenJwksIsRegistered_DoesNotStoreIt()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest { Jwks = CreateJwks() };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            ResponseTypes = [],
            RedirectUris = [],
        };

        var settings = handler.BuildSettingsObject(request, resolved);

        // The registered keys are the client's stored secrets, which the response projects back.
        Assert.False(settings.ContainsKey("jwks"));
    }

    [Fact]
    public void ToResponse_WhenPublicKeysAreStored_ProjectsThemAsJwks()
    {
        var publicKey = CreateSecret("public-key", SecretTypes.Rsa);
        var sharedSecret = CreateSecret("shared-secret", SecretTypes.Symmetric);
        var secretKey = CreateLooseMock<SecretKey>().Object;
        var exportedJwk = JsonWebKey.Parse(
            """{"kty":"RSA","kid":"client-kid","n":"AQAB","e":"AQAB"}"""
        );

        var mockRsaDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockRsaDescriptor.Setup(x => x.SupportsPublicKeyExport).Returns(true).Verifiable();

        var mockSymmetricDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockSymmetricDescriptor.Setup(x => x.SupportsPublicKeyExport).Returns(false).Verifiable();

        ISecretKeyTypeDescriptor? rsaDescriptor = mockRsaDescriptor.Object;
        ISecretKeyTypeDescriptor? symmetricDescriptor = mockSymmetricDescriptor.Object;
        var mockCatalog = CreateStrictMock<ISecretKeyTypeCatalog>();
        mockCatalog
            .Setup(x => x.TryGet(SecretTypes.Rsa, out rsaDescriptor))
            .Returns(true)
            .Verifiable();
        mockCatalog
            .Setup(x => x.TryGet(SecretTypes.Symmetric, out symmetricDescriptor))
            .Returns(true)
            .Verifiable();
        var projectionCatalog = CreateProjectionCatalog(SecretTypes.Rsa, secretKey, exportedJwk);

        // The shared secret has no public key, so it is never deserialized.
        var mockSerializer = CreateStrictMock<ISecretSerializer>();
        mockSerializer
            .Setup(x => x.DeserializePublicSecret(publicKey))
            .Returns(secretKey)
            .Verifiable();

        var handler = CreateHandler(
            CreateStrictMock<IClientScopeService>().Object,
            mockSerializer.Object,
            mockCatalog.Object,
            jsonWebKeyProjectionCatalog: projectionCatalog
        );
        var client = CreateClient(
            JsonSerializer.SerializeToElement(new Dictionary<string, object>()),
            sharedSecret,
            publicKey
        );

        var response = handler.ToResponse(client);

        Assert.NotNull(response.Jwks);
        var keySet = new JsonWebKeySet(response.Jwks.Value);
        var key = Assert.Single(keySet.Keys);
        Assert.Equal("client-kid", key.KeyId);
    }

    [Fact]
    public void ToResponse_WhenAPrivateKeyStoresItsPublicKey_ProjectsIt()
    {
        var privateKey = CreateSecret(
            "private-key",
            SecretTypes.Rsa,
            SecretEncodings.Pkcs8,
            publicKey: "spki"
        );
        var secretKey = CreateLooseMock<SecretKey>().Object;
        var exportedJwk = JsonWebKey.Parse(
            """{"kty":"RSA","kid":"client-kid","n":"AQAB","e":"AQAB"}"""
        );

        var mockRsaDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockRsaDescriptor.Setup(x => x.SupportsPublicKeyExport).Returns(true).Verifiable();

        ISecretKeyTypeDescriptor? rsaDescriptor = mockRsaDescriptor.Object;
        var mockCatalog = CreateStrictMock<ISecretKeyTypeCatalog>();
        mockCatalog
            .Setup(x => x.TryGet(SecretTypes.Rsa, out rsaDescriptor))
            .Returns(true)
            .Verifiable();
        var projectionCatalog = CreateProjectionCatalog(SecretTypes.Rsa, secretKey, exportedJwk);

        var mockSerializer = CreateStrictMock<ISecretSerializer>();
        mockSerializer
            .Setup(x => x.DeserializePublicSecret(privateKey))
            .Returns(secretKey)
            .Verifiable();

        var handler = CreateHandler(
            CreateStrictMock<IClientScopeService>().Object,
            mockSerializer.Object,
            mockCatalog.Object,
            jsonWebKeyProjectionCatalog: projectionCatalog
        );
        var client = CreateClient(
            JsonSerializer.SerializeToElement(new Dictionary<string, object>()),
            privateKey
        );

        var response = handler.ToResponse(client);

        Assert.NotNull(response.Jwks);
        var keySet = new JsonWebKeySet(response.Jwks.Value);
        var key = Assert.Single(keySet.Keys);
        Assert.Equal("client-kid", key.KeyId);
    }

    [Fact]
    public void ToResponse_WhenAPrivateKeyHasNoStoredPublicKey_OmitsJwks()
    {
        var privateKey = CreateSecret(
            "private-key",
            SecretTypes.Rsa,
            SecretEncodings.Pkcs8,
            publicKey: null
        );

        var mockRsaDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockRsaDescriptor.Setup(x => x.SupportsPublicKeyExport).Returns(true).Verifiable();

        ISecretKeyTypeDescriptor? rsaDescriptor = mockRsaDescriptor.Object;
        var mockCatalog = CreateStrictMock<ISecretKeyTypeCatalog>();
        mockCatalog
            .Setup(x => x.TryGet(SecretTypes.Rsa, out rsaDescriptor))
            .Returns(true)
            .Verifiable();

        var handler = CreateHandler(
            CreateStrictMock<IClientScopeService>().Object,
            CreateStrictMock<ISecretSerializer>().Object,
            mockCatalog.Object
        );
        var client = CreateClient(
            JsonSerializer.SerializeToElement(new Dictionary<string, object>()),
            privateKey
        );

        var response = handler.ToResponse(client);

        Assert.Null(response.Jwks);
    }

    [Fact]
    public void ToResponse_WhenNoPublicKeyIsStored_OmitsJwks()
    {
        var sharedSecret = CreateSecret("shared-secret", SecretTypes.Symmetric);

        var mockSymmetricDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockSymmetricDescriptor.Setup(x => x.SupportsPublicKeyExport).Returns(false).Verifiable();

        ISecretKeyTypeDescriptor? symmetricDescriptor = mockSymmetricDescriptor.Object;
        var mockCatalog = CreateStrictMock<ISecretKeyTypeCatalog>();
        mockCatalog
            .Setup(x => x.TryGet(SecretTypes.Symmetric, out symmetricDescriptor))
            .Returns(true)
            .Verifiable();

        var handler = CreateHandler(
            CreateStrictMock<IClientScopeService>().Object,
            CreateStrictMock<ISecretSerializer>().Object,
            mockCatalog.Object
        );
        var client = CreateClient(
            JsonSerializer.SerializeToElement(new Dictionary<string, object>()),
            sharedSecret
        );

        var response = handler.ToResponse(client);

        Assert.Null(response.Jwks);
    }

    private static PersistedSecret CreateSecret(
        string secretId,
        string secretType,
        string secretEncoding = SecretEncodings.Spki,
        string? publicKey = null
    ) =>
        new PersistedSecretBuilder
        {
            SecretId = secretId,
            ExpiresWhen = DateTimeOffset.MaxValue,
            RetiresWhen = DateTimeOffset.MaxValue,
            SecretType = secretType,
            SecretEncoding = secretEncoding,
            KeySizeBits = 2048,
            EncodedValue = "encoded",
            PublicKey = publicKey,
        }.Build();

    #endregion

    #region ValidateKeyMetadata

    private static JsonElement CreateJwks() =>
        JsonElement.Parse(
            """{"keys":[{"kty":"RSA","kid":"k","use":"enc","n":"AQAB","e":"AQAB"}]}"""
        );

    [Fact]
    public void ValidateKeyMetadata_WhenJwksAndJwksUriBothPresent_ReturnsInvalidClientMetadata()
    {
        // OpenID Connect Dynamic Client Registration 1.0 §2: 'jwks_uri' and 'jwks' must not both be present.
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            Jwks = CreateJwks(),
            JwksUri = "https://client.example/jwks",
        };

        var error = handler.ValidateKeyMetadata(factory, request);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Theory]
    [InlineData("id_token")]
    [InlineData("userinfo")]
    [InlineData("introspection")]
    [InlineData("request_object")]
    public void ValidateKeyMetadata_WhenEncRegisteredWithoutAlg_ReturnsInvalidClientMetadata(
        string kind
    )
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = kind switch
        {
            "id_token" => new RegisterClientRequest { IdTokenEncryptedResponseEnc = "A256GCM" },
            "userinfo" => new RegisterClientRequest { UserInfoEncryptedResponseEnc = "A256GCM" },
            "introspection" => new RegisterClientRequest
            {
                IntrospectionEncryptedResponseEnc = "A256GCM",
            },
            _ => new RegisterClientRequest { RequestObjectEncryptionEnc = "A256GCM" },
        };

        var error = handler.ValidateKeyMetadata(factory, request);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateKeyMetadata_WhenEncryptedResponseWithoutClientKeys_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest { IdTokenEncryptedResponseAlg = "RSA-OAEP-256" };

        var error = handler.ValidateKeyMetadata(factory, request);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateKeyMetadata_WhenEncryptedIntrospectionWithoutClientKeys_ReturnsInvalidClientMetadata()
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            IntrospectionEncryptedResponseAlg = "RSA-OAEP-256",
        };

        var error = handler.ValidateKeyMetadata(factory, request);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateKeyMetadata_WhenEncryptedResponseWithClientKeys_ReturnsNull()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            Jwks = CreateJwks(),
            UserInfoEncryptedResponseAlg = "RSA-OAEP-256",
            UserInfoEncryptedResponseEnc = "A256GCM",
        };

        var error = handler.ValidateKeyMetadata(factory, request);

        Assert.Null(error);
    }

    #endregion

    #region ValidateLogoutMetadata

    [Theory]
    [InlineData("http://client.example/logout")]
    [InlineData("https://client.example/logout#fragment")]
    [InlineData("/logout")]
    [InlineData("not a uri")]
    public void ValidateLogoutMetadata_WhenTheUriIsNotAnHttpsUri_ReturnsInvalidClientMetadata(
        string uri
    )
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest { BackchannelLogoutUri = uri };

        var error = handler.ValidateLogoutMetadata(factory, request);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateLogoutMetadata_WhenTheUriIsAnHttpsUri_ReturnsNull()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            BackchannelLogoutUri = "https://client.example/logout?tenant=a",
        };

        var error = handler.ValidateLogoutMetadata(factory, request);

        Assert.Null(error);
    }

    [Fact]
    public void ValidateLogoutMetadata_WhenNoUriIsRegistered_ReturnsNull()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest { BackchannelLogoutSessionRequired = true };

        var error = handler.ValidateLogoutMetadata(factory, request);

        Assert.Null(error);
    }

    [Theory]
    [InlineData("https://client.example/signed-out#fragment")]
    [InlineData("/signed-out")]
    public void ValidateLogoutMetadata_WhenAPostLogoutRedirectUriIsInvalid_ReturnsInvalidClientMetadata(
        string uri
    )
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest { PostLogoutRedirectUris = [uri] };

        var error = handler.ValidateLogoutMetadata(factory, request);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    [Fact]
    public void ValidateLogoutMetadata_WhenFrontChannelUriSharesARedirectOrigin_ReturnsNull()
    {
        var handler = CreateHandler();
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://client.example/callback"],
            PostLogoutRedirectUris = ["https://client.example/signed-out"],
            FrontchannelLogoutUri = "https://client.example/frontchannel-logout?app=1",
        };

        var error = handler.ValidateLogoutMetadata(factory, request);

        Assert.Null(error);
    }

    [Theory]
    [InlineData("https://other.example/frontchannel-logout")]
    [InlineData("http://client.example/frontchannel-logout")]
    [InlineData("https://client.example:8443/frontchannel-logout")]
    [InlineData("https://client.example/frontchannel-logout#fragment")]
    public void ValidateLogoutMetadata_WhenFrontChannelUriDoesNotShareARedirectOrigin_ReturnsInvalidClientMetadata(
        string uri
    )
    {
        var handler = CreateHandler();
        var (factory, capturedCode) = CreateErrorFactory();
        var request = new RegisterClientRequest
        {
            RedirectUris = ["https://client.example/callback"],
            FrontchannelLogoutUri = uri,
        };

        var error = handler.ValidateLogoutMetadata(factory, request);

        Assert.NotNull(error);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidClientMetadata, capturedCode());
    }

    #endregion

    #region Response Protection Metadata

    [Fact]
    public void BuildSettingsObject_WhenTokenEndpointAndBackchannelMetadata_RoundTripsThem()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            TokenEndpointAuthSigningAlg = "ES256",
            BackchannelTokenDeliveryMode = OpenIdProtocol.BackchannelTokenDeliveryModes.Push,
            BackchannelClientNotificationEndpoint = "https://client.example/cb",
            BackchannelAuthenticationRequestSigningAlg = "PS256",
            BackchannelUserCodeParameter = false,
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            ResponseTypes = [],
            RedirectUris = [],
        };

        var settings = handler.BuildSettingsObject(request, resolved);
        var response = handler.ToResponse(
            CreateClient(JsonSerializer.SerializeToElement(settings))
        );

        // Each metadata member is stored as the client setting the endpoints already enforce.
        Assert.Equal(
            ["ES256"],
            settings[OpenIdSettingNames.TokenEndpointAuthSigningAlgValuesSupported]!
                .AsArray()
                .Select(node => node!.GetValue<string>())
        );
        Assert.Equal(
            "https://client.example/cb",
            settings[OpenIdSettingNames.ClientNotificationEndpoint]!.GetValue<string>()
        );
        Assert.Equal("ES256", response.TokenEndpointAuthSigningAlg);
        Assert.Equal(
            OpenIdProtocol.BackchannelTokenDeliveryModes.Push,
            response.BackchannelTokenDeliveryMode
        );
        Assert.Equal("https://client.example/cb", response.BackchannelClientNotificationEndpoint);
        Assert.Equal("PS256", response.BackchannelAuthenticationRequestSigningAlg);
        Assert.False(response.BackchannelUserCodeParameter);
    }

    [Fact]
    public void ToResponse_WhenNoBackchannelMetadataIsStored_OmitsIt()
    {
        var handler = CreateHandler();
        var client = CreateClient(
            JsonSerializer.SerializeToElement(new Dictionary<string, object>())
        );

        var response = handler.ToResponse(client);

        Assert.Null(response.TokenEndpointAuthSigningAlg);
        Assert.Null(response.BackchannelTokenDeliveryMode);
        Assert.Null(response.BackchannelClientNotificationEndpoint);
        Assert.Null(response.BackchannelAuthenticationRequestSigningAlg);
        Assert.Null(response.BackchannelUserCodeParameter);
    }

    [Fact]
    public void BuildSettingsObject_WhenResponseProtectionAndRequestObjectMetadata_RoundTripsThem()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            IdTokenSignedResponseAlg = "PS256",
            IdTokenEncryptedResponseAlg = "RSA-OAEP-256",
            IdTokenEncryptedResponseEnc = "A256GCM",
            UserInfoSignedResponseAlg = "ES256",
            UserInfoEncryptedResponseAlg = "ECDH-ES",
            UserInfoEncryptedResponseEnc = "A128GCM",
            IntrospectionSignedResponseAlg = "ES384",
            IntrospectionEncryptedResponseAlg = "RSA-OAEP-256",
            IntrospectionEncryptedResponseEnc = "A192GCM",
            RequestObjectSigningAlg = "PS256",
            RequestObjectEncryptionAlg = "RSA-OAEP-256",
            RequestObjectEncryptionEnc = "A256GCM",
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            ResponseTypes = [],
            RedirectUris = [],
        };

        var settings = handler.BuildSettingsObject(request, resolved);
        var response = handler.ToResponse(
            CreateClient(JsonSerializer.SerializeToElement(settings))
        );

        // A registered request-object algorithm narrows the client's own list to it, which the endpoint enforces.
        Assert.Equal(
            ["PS256"],
            settings[OpenIdSettingNames.RequestObjectSigningAlgValuesSupported]!
                .AsArray()
                .Select(node => node!.GetValue<string>())
        );
        Assert.Equal("PS256", response.IdTokenSignedResponseAlg);
        Assert.Equal("RSA-OAEP-256", response.IdTokenEncryptedResponseAlg);
        Assert.Equal("A256GCM", response.IdTokenEncryptedResponseEnc);
        Assert.Equal("ES256", response.UserInfoSignedResponseAlg);
        Assert.Equal("ECDH-ES", response.UserInfoEncryptedResponseAlg);
        Assert.Equal("A128GCM", response.UserInfoEncryptedResponseEnc);
        Assert.Equal("ES384", response.IntrospectionSignedResponseAlg);
        Assert.Equal("RSA-OAEP-256", response.IntrospectionEncryptedResponseAlg);
        Assert.Equal("A192GCM", response.IntrospectionEncryptedResponseEnc);
        Assert.Equal("PS256", response.RequestObjectSigningAlg);
        Assert.Equal("RSA-OAEP-256", response.RequestObjectEncryptionAlg);
        Assert.Equal("A256GCM", response.RequestObjectEncryptionEnc);
    }

    [Fact]
    public void ToResponse_WhenRequestObjectListNamesSeveralAlgorithms_ReportsNoRegistration()
    {
        var handler = CreateHandler();
        var client = CreateClient(
            JsonSerializer.SerializeToElement(
                new Dictionary<string, object>
                {
                    [OpenIdSettingNames.RequestObjectSigningAlgValuesSupported] = new[]
                    {
                        "PS256",
                        "ES256",
                    },
                }
            )
        );

        var response = handler.ToResponse(client);

        Assert.Null(response.RequestObjectSigningAlg);
    }

    #endregion

    #region Back-Channel Logout Metadata

    [Fact]
    public void BuildSettingsObject_WhenBackChannelLogoutMetadata_RoundTripsIt()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            BackchannelLogoutUri = "https://client.example/logout",
            BackchannelLogoutSessionRequired = true,
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.ClientCredentials],
            ResponseTypes = [],
            RedirectUris = [],
        };

        var settings = handler.BuildSettingsObject(request, resolved);
        var response = handler.ToResponse(
            CreateClient(JsonSerializer.SerializeToElement(settings))
        );

        Assert.Equal(
            "https://client.example/logout",
            settings[OpenIdSettingNames.BackChannelLogoutUri]!.GetValue<string>()
        );
        Assert.True(
            settings[OpenIdSettingNames.BackChannelLogoutSessionRequired]!.GetValue<bool>()
        );
        Assert.Equal("https://client.example/logout", response.BackchannelLogoutUri);
        Assert.True(response.BackchannelLogoutSessionRequired);
    }

    [Fact]
    public void BuildSettingsObject_WhenRpInitiatedAndFrontChannelLogoutMetadata_RoundTripsIt()
    {
        var handler = CreateHandler();
        var request = new RegisterClientRequest
        {
            PostLogoutRedirectUris = ["https://client.example/signed-out"],
            FrontchannelLogoutUri = "https://client.example/frontchannel-logout",
            FrontchannelLogoutSessionRequired = true,
        };
        var resolved = new ResolvedMetadata
        {
            TokenEndpointAuthMethod = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            GrantTypes = [OpenIdProtocol.GrantTypes.AuthorizationCode],
            ResponseTypes = [OpenIdProtocol.ResponseTypes.Code],
            RedirectUris = ["https://client.example/callback"],
        };

        var settings = handler.BuildSettingsObject(request, resolved);
        var response = handler.ToResponse(
            CreateClient(JsonSerializer.SerializeToElement(settings))
        );

        Assert.Equal(
            "https://client.example/signed-out",
            Assert
                .Single(settings[OpenIdSettingNames.PostLogoutRedirectUris]!.AsArray())!
                .GetValue<string>()
        );
        Assert.Equal(
            "https://client.example/frontchannel-logout",
            settings[OpenIdSettingNames.FrontChannelLogoutUri]!.GetValue<string>()
        );
        Assert.True(
            settings[OpenIdSettingNames.FrontChannelLogoutSessionRequired]!.GetValue<bool>()
        );
        Assert.Equal(["https://client.example/signed-out"], response.PostLogoutRedirectUris);
        Assert.Equal("https://client.example/frontchannel-logout", response.FrontchannelLogoutUri);
        Assert.True(response.FrontchannelLogoutSessionRequired);
    }

    [Fact]
    public void ToResponse_WhenNoBackChannelLogoutMetadataIsStored_OmitsIt()
    {
        var handler = CreateHandler();
        var client = CreateClient(
            JsonSerializer.SerializeToElement(new Dictionary<string, object>())
        );

        var response = handler.ToResponse(client);

        Assert.Null(response.BackchannelLogoutUri);
        Assert.Null(response.BackchannelLogoutSessionRequired);
        Assert.Null(response.PostLogoutRedirectUris);
        Assert.Null(response.FrontchannelLogoutUri);
        Assert.Null(response.FrontchannelLogoutSessionRequired);
    }

    #endregion

    #region BuildClientSecrets

    [Fact]
    public async Task BuildClientSecrets_WhenASecretIsIssued_DisposesItOnceTheResponseCompletes()
    {
        const string method = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost;
        var protector = CreateStrictMock<ISecretProtector>().Object;
        var generated = new GeneratedSecret
        {
            Secret = CreateSecret("secret-1", SecretTypes.Symmetric, SecretEncodings.Verifier),
            SecretMaterial = Secret.Create<char>("issued-secret"),
        };
        var mockClientSecretIssuer = CreateStrictMock<IClientSecretIssuer>();
        mockClientSecretIssuer
            .Setup(x => x.RequiresClientSecret(method))
            .Returns(true)
            .Verifiable();
        mockClientSecretIssuer
            .Setup(x => x.GenerateClientSecret(protector, method, It.IsAny<SharedSecretRequest>()))
            .Returns(generated)
            .Verifiable();
        var mockCryptoService = CreateStrictMock<ICryptoService>();
        mockCryptoService
            .Setup(x => x.GenerateKey(It.IsAny<int>(), BinaryEncodings.Base64Url))
            .Returns("secret-1")
            .Verifiable();
        var clientScopeService = CreateStrictMock<IClientScopeService>().Object;
        var secretSerializer = CreateStrictMock<ISecretSerializer>().Object;
        var secretKeyTypeCatalog = CreateStrictMock<ISecretKeyTypeCatalog>().Object;
        var handler = CreateHandler(
            clientScopeService,
            secretSerializer,
            secretKeyTypeCatalog,
            clientSecretIssuer: mockClientSecretIssuer.Object,
            cryptoService: mockCryptoService.Object
        );
        var feature = new CompletableResponseFeature();
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<IHttpResponseFeature>(feature);
        var (factory, _) = CreateErrorFactory();
        var request = new RegisterClientRequest { TokenEndpointAuthMethod = method };

        var result = handler.BuildClientSecrets(
            httpContext.Response,
            protector,
            request,
            method,
            DateTimeOffset.UnixEpoch,
            factory,
            out var secrets,
            out var clientSecret
        );

        Assert.Null(result);
        Assert.Single(secrets);
        Assert.NotNull(clientSecret);
        var revealed = clientSecret.Reveal().ToString();
        Assert.Equal("issued-secret", revealed);

        await feature.CompleteAsync(CancellationToken.None);

        Assert.Throws<ObjectDisposedException>(() => clientSecret.Reveal().ToString());
    }

    #endregion

    #region ReconcileClientSecretsAsync

    [Fact]
    public async Task ReconcileClientSecretsAsync_WhenASecretIsIssued_DisposesItOnceTheResponseCompletes()
    {
        const string method = OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost;
        var protector = CreateStrictMock<ISecretProtector>().Object;
        var mockSecretProtectorProvider = CreateStrictMock<ISecretProtectorProvider>();
        mockSecretProtectorProvider
            .Setup(x =>
                x.GetProtectorAsync(
                    It.IsAny<SecretOwner>(),
                    It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(protector)
            .Verifiable();
        var issued = CreateSecret("secret-1", SecretTypes.Symmetric, SecretEncodings.Verifier);
        var material = Secret.Create<char>("issued-secret");
        var reconciliation = new ClientSecretReconciliation
        {
            Secrets = [issued],
            RemovedSecrets = [],
            AddedSecrets = [issued],
            IssuedSecret = new GeneratedSecret { Secret = issued, SecretMaterial = material },
        };
        var mockClientSecretIssuer = CreateStrictMock<IClientSecretIssuer>();
        mockClientSecretIssuer
            .Setup(x =>
                x.ReconcileClientSecrets(
                    protector,
                    method,
                    It.IsAny<IReadOnlyCollection<PersistedSecret>>()
                )
            )
            .Returns(reconciliation)
            .Verifiable();
        var mockClientStore = CreateStrictMock<IClientStore>();
        mockClientStore
            .Setup(x => x.AddSecretAsync("client-1", issued, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        var clientScopeService = CreateStrictMock<IClientScopeService>().Object;
        var secretSerializer = CreateStrictMock<ISecretSerializer>().Object;
        var secretKeyTypeCatalog = CreateStrictMock<ISecretKeyTypeCatalog>().Object;
        var handler = CreateHandler(
            clientScopeService,
            secretSerializer,
            secretKeyTypeCatalog,
            clientSecretIssuer: mockClientSecretIssuer.Object,
            secretProtectorProvider: mockSecretProtectorProvider.Object
        );
        var settingsValues = new Dictionary<string, object>();
        var settings = JsonSerializer.SerializeToElement(settingsValues);
        var client = CreateClient(settings);
        var feature = new CompletableResponseFeature();
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<IHttpResponseFeature>(feature);

        var clientSecret = await handler.ReconcileClientSecretsAsync(
            httpContext.Response,
            mockClientStore.Object,
            client,
            method,
            CancellationToken.None
        );

        Assert.Same(material, clientSecret);

        await feature.CompleteAsync(CancellationToken.None);

        Assert.Throws<ObjectDisposedException>(() => material.Reveal().ToString());
    }

    #endregion

    #region AddRegistrationAccessTokenAsync

    [Fact]
    public async Task AddRegistrationAccessTokenAsync_WhenTheGrantIsStored_DisposesTheTokenOnceTheResponseCompletes()
    {
        var token = Secret.Create<char>("registration-token");
        var openIdContext = CreateStrictMock<OpenIdContext>().Object;
        var grantId = new PersistedGrantId
        {
            TenantId = "tenant-1",
            GrantType = OpenIdConstants.PersistedGrantTypes.RegistrationAccessToken,
            GrantKey = "registration-token",
        };
        var mockCryptoService = CreateStrictMock<ICryptoService>();
        mockCryptoService.Setup(x => x.GenerateUrlSafeSecret(32)).Returns(token).Verifiable();
        var mockPersistedGrantService = CreateStrictMock<IPersistedGrantService>();
        mockPersistedGrantService
            .Setup(x =>
                x.CreateGrantId(
                    "tenant-1",
                    OpenIdConstants.PersistedGrantTypes.RegistrationAccessToken,
                    "registration-token"
                )
            )
            .Returns(grantId)
            .Verifiable();
        mockPersistedGrantService
            .Setup(x =>
                x.AddAsync(
                    openIdContext,
                    grantId,
                    It.IsAny<PersistedGrant<RegistrationAccessTokenGrant>>(),
                    DateTimeOffset.UnixEpoch,
                    null,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync("grant-1")
            .Verifiable();
        var handler = CreateHandler(
            CreateStrictMock<IClientScopeService>().Object,
            CreateStrictMock<ISecretSerializer>().Object,
            CreateStrictMock<ISecretKeyTypeCatalog>().Object,
            cryptoService: mockCryptoService.Object,
            persistedGrantService: mockPersistedGrantService.Object
        );
        var feature = new CompletableResponseFeature();
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<IHttpResponseFeature>(feature);

        var result = await handler.AddRegistrationAccessTokenAsync(
            httpContext.Response,
            openIdContext,
            "tenant-1",
            "client-1",
            DateTimeOffset.UnixEpoch,
            CancellationToken.None
        );

        Assert.Same(token, result);
        var revealed = result.Reveal().ToString();
        Assert.Equal("registration-token", revealed);

        await feature.CompleteAsync(CancellationToken.None);

        Assert.Throws<ObjectDisposedException>(() => token.Reveal().ToString());
    }

    [Fact]
    public async Task AddRegistrationAccessTokenAsync_WhenStoringTheGrantFails_DisposesTheTokenOnceTheResponseCompletes()
    {
        var token = Secret.Create<char>("registration-token");
        var openIdContext = CreateStrictMock<OpenIdContext>().Object;
        var grantId = new PersistedGrantId
        {
            TenantId = "tenant-1",
            GrantType = OpenIdConstants.PersistedGrantTypes.RegistrationAccessToken,
            GrantKey = "registration-token",
        };
        var mockCryptoService = CreateStrictMock<ICryptoService>();
        mockCryptoService.Setup(x => x.GenerateUrlSafeSecret(32)).Returns(token).Verifiable();
        var mockPersistedGrantService = CreateStrictMock<IPersistedGrantService>();
        mockPersistedGrantService
            .Setup(x =>
                x.CreateGrantId(
                    "tenant-1",
                    OpenIdConstants.PersistedGrantTypes.RegistrationAccessToken,
                    "registration-token"
                )
            )
            .Returns(grantId)
            .Verifiable();
        mockPersistedGrantService
            .Setup(x =>
                x.AddAsync(
                    openIdContext,
                    grantId,
                    It.IsAny<PersistedGrant<RegistrationAccessTokenGrant>>(),
                    DateTimeOffset.UnixEpoch,
                    null,
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("store failed"))
            .Verifiable();
        var handler = CreateHandler(
            CreateStrictMock<IClientScopeService>().Object,
            CreateStrictMock<ISecretSerializer>().Object,
            CreateStrictMock<ISecretKeyTypeCatalog>().Object,
            cryptoService: mockCryptoService.Object,
            persistedGrantService: mockPersistedGrantService.Object
        );
        var feature = new CompletableResponseFeature();
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<IHttpResponseFeature>(feature);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.AddRegistrationAccessTokenAsync(
                httpContext.Response,
                openIdContext,
                "tenant-1",
                "client-1",
                DateTimeOffset.UnixEpoch,
                CancellationToken.None
            )
        );

        await feature.CompleteAsync(CancellationToken.None);

        Assert.Throws<ObjectDisposedException>(() => token.Reveal().ToString());
    }

    #endregion

    #region ToResponseAsync

    [Fact]
    public async Task ToResponseAsync_ReportsTheScopesTheClientMayRequest()
    {
        var mockClientScopeService = CreateStrictMock<IClientScopeService>();
        mockClientScopeService
            .Setup(x =>
                x.GetAllowedScopesAsync("tenant-1", "client-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(["profile", "openid", "api:read"])
            .Verifiable();
        var handler = CreateHandler(
            mockClientScopeService.Object,
            CreateStrictMock<ISecretSerializer>().Object,
            CreateStrictMock<ISecretKeyTypeCatalog>().Object
        );
        var client = CreateClient(
            JsonSerializer.SerializeToElement(new Dictionary<string, object>())
        );

        var response = await handler.ToResponseAsync(client, CancellationToken.None);

        Assert.Equal("api:read openid profile", response.Scope);
        Assert.Equal("client-1", response.ClientId);
    }

    [Fact]
    public async Task ToResponseAsync_WhenNoScopeIsAllowed_OmitsScope()
    {
        var mockClientScopeService = CreateStrictMock<IClientScopeService>();
        mockClientScopeService
            .Setup(x =>
                x.GetAllowedScopesAsync("tenant-1", "client-1", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync([])
            .Verifiable();
        var handler = CreateHandler(
            mockClientScopeService.Object,
            CreateStrictMock<ISecretSerializer>().Object,
            CreateStrictMock<ISecretKeyTypeCatalog>().Object
        );
        var client = CreateClient(
            JsonSerializer.SerializeToElement(new Dictionary<string, object>())
        );

        var response = await handler.ToResponseAsync(client, CancellationToken.None);

        Assert.Null(response.Scope);
    }

    private static PersistedClient CreateClient(
        JsonElement settings,
        params PersistedSecret[] secrets
    ) => new PersistedClientBuilder { Settings = settings, Secrets = secrets }.Build();

    #endregion
}
