// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.OpenId.Tenants;
using NCode.Identity.Persistence.Stores;
using NCode.PropertyBag;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Endpoints;

/// <summary>
/// Drives a host configured the way production runs it — no developer keys — from a fresh database. Every tenant is
/// provisioned with persisted keys when it is seeded, so the bootstrap administrator can obtain the first token and a
/// tenant created through the management API can sign before its first request.
/// </summary>
public class TenantKeyProvisioningTests
{
    private const string RootIssuer = "http://localhost";
    private const string IssuerTemplate = "https://{tenantId}.auth.test";
    private const string JwksPath = "/oauth2/jwks";

    // The signing lists of the platform's settings, each of which names the algorithms a tenant uses.
    private static string[] SigningListNames { get; } =
    [
        OpenIdSettingNames.IdTokenSigningAlgValuesSupported,
        OpenIdSettingNames.UserInfoSigningAlgValuesSupported,
        OpenIdSettingNames.IntrospectionSigningAlgValuesSupported,
        OpenIdSettingNames.AuthorizationSigningAlgValuesSupported,
        OpenIdSettingNames.AccessTokenSigningAlgValuesSupported,
    ];

    // Each test owns its factory: the keys are protected by the tenant's master key.
    private static BootstrapAdminApplicationFactory CreateStaticFactory() => new();

    private static BootstrapAdminApplicationFactory CreateDynamicFactory() =>
        CreateDynamicFactory(new Dictionary<string, string?>());

    // The platform settings are configuration keys beneath OpenId:Platform:Settings, merged into the dynamic configuration.
    private static BootstrapAdminApplicationFactory CreateDynamicFactory(
        IReadOnlyDictionary<string, string?> platformSettings
    )
    {
        var configuration = new Dictionary<string, string?>
        {
            ["OpenId:TenantResolution:StrategyCode"] = OpenIdConstants
                .TenantStrategyCodes
                .DynamicByHost,
            ["OpenId:TenantResolution:Root:Issuer"] = RootIssuer,
            ["OpenId:TenantResolution:DynamicByHost:IssuerTemplate"] = IssuerTemplate,
        };
        foreach (var (key, value) in platformSettings)
        {
            configuration[key] = value;
        }

        return new BootstrapAdminApplicationFactory(configuration, "root");
    }

    [Fact]
    public async Task GetJwks_WithoutDeveloperKeys_PublishesAKeyForEachDefaultAlgorithm()
    {
        using var factory = CreateStaticFactory();
        using var client = factory.CreateClient();

        var keys = await GetJwksAsync(client, host: null, CancellationToken.None);

        Assert.Equal(3, keys.Count);
        Assert.Equal(3, keys.Select(key => key.GetProperty("kid").GetString()).Distinct().Count());
        Assert.All(keys, key => Assert.Equal("sig", key.GetProperty("use").GetString()));

        var rs256 = Assert.Single(keys, key => key.GetProperty("alg").GetString() == "RS256");
        AssertRsaKey(rs256, modulusBits: 3072);

        var ps256 = Assert.Single(keys, key => key.GetProperty("alg").GetString() == "PS256");
        AssertRsaKey(ps256, modulusBits: 3072);

        var es256 = Assert.Single(keys, key => key.GetProperty("alg").GetString() == "ES256");
        Assert.Equal("EC", es256.GetProperty("kty").GetString());
        Assert.Equal("P-256", es256.GetProperty("crv").GetString());
    }

    [Fact]
    public async Task GetJwks_WhenProvisioningIsDisabled_PublishesOnlyTheKeysAnOperatorImports()
    {
        using var factory = new BootstrapAdminApplicationFactory(
            new Dictionary<string, string?> { ["OpenId:Tenant:KeyProvisioning:Enabled"] = "false" }
        );
        using var client = factory.CreateClient();

        var keys = await GetJwksAsync(client, host: null, CancellationToken.None);

        Assert.Empty(keys);
        var tenantSecretIds = await GetSecretIdsAsync(
            factory,
            HostApplicationFactory.TenantId,
            CancellationToken.None
        );
        Assert.Empty(tenantSecretIds);
    }

    [Fact]
    public async Task PostToken_OnAColdStartWithoutDeveloperKeys_IssuesATokenSignedByAProvisionedKey()
    {
        using var factory = CreateStaticFactory();
        using var client = factory.CreateClient();

        // Nothing is seeded: this one request provisions the tenant, its keys, and the bootstrap administrator.
        var accessToken = await BootstrapAdminApplicationFactory.TokenRequest.GetAccessTokenAsync(
            client,
            CancellationToken.None
        );

        var header = DecodeJwtHeader(accessToken);
        var kid = header.GetProperty("kid").GetString();
        var alg = header.GetProperty("alg").GetString();

        var keys = await GetJwksAsync(client, host: null, CancellationToken.None);
        var signingKey = Assert.Single(keys, key => key.GetProperty("kid").GetString() == kid);
        Assert.Equal(alg, signingKey.GetProperty("alg").GetString());
    }

    [Fact]
    public async Task SeedAsync_WhenTheTenantAlreadyHoldsItsKeys_ProvisionsNoMore()
    {
        using var factory = CreateStaticFactory();
        using var client = factory.CreateClient();
        await GetJwksAsync(client, host: null, CancellationToken.None);
        var provisioned = await GetSecretIdsAsync(
            factory,
            HostApplicationFactory.TenantId,
            CancellationToken.None
        );

        using var serviceScope = factory.CreateTenantScope();
        await serviceScope
            .ServiceProvider.GetRequiredService<ITenantProvisioner>()
            .SeedAsync(HostApplicationFactory.TenantId, CancellationToken.None);

        var reseeded = await GetSecretIdsAsync(
            factory,
            HostApplicationFactory.TenantId,
            CancellationToken.None
        );
        Assert.Equal(3, provisioned.Count);
        Assert.Equal(provisioned, reseeded);
    }

    [Fact]
    public async Task GetJwks_OnAColdStart_CachesTheTenantWithTheRowTokenItsSeedCommitted()
    {
        using var factory = CreateStaticFactory();
        using var client = factory.CreateClient();

        // This materialization seeds the tenant's keys.
        await GetJwksAsync(client, host: null, CancellationToken.None);

        var tenantCache = factory.Services.GetRequiredService<IOpenIdTenantCache>();
        var propertyBag = new PropertyBagDictionary();
        var revisions = await tenantCache.GetRevisionsAsync(propertyBag, CancellationToken.None);
        var served = Assert.Single(
            revisions,
            revision => revision.TenantId == HostApplicationFactory.TenantId
        );

        using var serviceScope = factory.CreateTenantScope();
        await using var storeManager = await serviceScope
            .ServiceProvider.GetRequiredService<IStoreManagerFactory>()
            .CreateAsync(CancellationToken.None);
        var stored = await storeManager
            .GetStore<ITenantStore>()
            .GetConcurrencyTokensAsync([HostApplicationFactory.TenantId], CancellationToken.None);

        Assert.Equal(stored[HostApplicationFactory.TenantId], served.ConcurrencyToken);
    }

    [Fact]
    public async Task CreateTenant_WithoutDeveloperKeys_ProvisionsItsKeysBeforeItIsServed()
    {
        using var factory = CreateDynamicFactory();
        using var client = factory.CreateClient();

        // The root tenant's provisioned keys sign the bootstrap administrator's first management token.
        await BootstrapAdminApplicationFactory.TokenRequest.AuthorizeAsync(
            client,
            CancellationToken.None
        );

        using var createResponse = await client.PostAsJsonAsync(
            $"/api/teams/{HostApplicationFactory.TeamId}/tenants",
            new
            {
                tenantId = "acme",
                displayName = "Acme",
                isDisabled = false,
                settings = new { },
            }
        );
        var createBody = await createResponse.Content.ReadAsStringAsync();
        Assert.True(createResponse.StatusCode == HttpStatusCode.Created, createBody);

        // Provisioned when the tenant is created, before anything requests it (ADR-1166, ADR-1169).
        var provisioned = await GetSecretIdsAsync(factory, "acme", CancellationToken.None);
        Assert.Equal(3, provisioned.Count);

        var keys = await GetJwksAsync(client, host: "acme.auth.test", CancellationToken.None);
        var published = keys.Select(key => key.GetProperty("kid").GetString() ?? string.Empty);
        Assert.Equal(provisioned, published.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task CreateTenant_WhenItsProfileExcludesAnAlgorithm_ProvisionsNoKeyForIt()
    {
        using var factory = CreateDynamicFactory();
        using var client = factory.CreateClient();

        await BootstrapAdminApplicationFactory.TokenRequest.AuthorizeAsync(
            client,
            CancellationToken.None
        );

        using var createResponse = await client.PostAsJsonAsync(
            $"/api/teams/{HostApplicationFactory.TeamId}/tenants",
            new
            {
                tenantId = "acme",
                displayName = "Acme",
                isDisabled = false,
                settings = new Dictionary<string, object>
                {
                    ["security_profiles"] = (string[])[OpenIdConstants.SecurityProfiles.Fapi2],
                },
            }
        );
        var createBody = await createResponse.Content.ReadAsStringAsync();
        Assert.True(createResponse.StatusCode == HttpStatusCode.Created, createBody);

        // FAPI 2.0 permits PS256 and ES256 only, so the tenant holds and publishes no RS256 key (ADR-1169 decision 9).
        var keys = await GetJwksAsync(client, host: "acme.auth.test", CancellationToken.None);
        Assert.Equal(
            ["ES256", "PS256"],
            keys.Select(key => key.GetProperty("alg").GetString()).Order(StringComparer.Ordinal)
        );
        var acmeSecretIds = await GetSecretIdsAsync(factory, "acme", CancellationToken.None);
        Assert.Equal(2, acmeSecretIds.Count);
    }

    [Fact]
    public async Task UpdatePlatformSettings_WhenTheChangePermitsAConfiguredAlgorithm_ProvisionsItsKeyForEveryTenant()
    {
        using var factory = CreateDynamicFactory();
        using var client = factory.CreateClient();

        await BootstrapAdminApplicationFactory.TokenRequest.AuthorizeAsync(
            client,
            CancellationToken.None
        );

        // The platform stops permitting ES256, so a tenant created now is provisioned without its key.
        await PatchPlatformSettingsAsync(
            client,
            operation: "add",
            value: ["RS256", "PS256"],
            CancellationToken.None
        );

        using var createResponse = await client.PostAsJsonAsync(
            $"/api/teams/{HostApplicationFactory.TeamId}/tenants",
            new
            {
                tenantId = "acme",
                displayName = "Acme",
                isDisabled = false,
                settings = new { },
            }
        );
        var createBody = await createResponse.Content.ReadAsStringAsync();
        Assert.True(createResponse.StatusCode == HttpStatusCode.Created, createBody);
        var initialSecretIds = await GetSecretIdsAsync(factory, "acme", CancellationToken.None);
        Assert.Equal(2, initialSecretIds.Count);

        // Restoring the default lists permits ES256 again; the reconciliation of the platform's own team, which holds
        // the tenant, seeds it for the tenant (ADR-1412), so the key arrives after the PATCH returns.
        await PatchPlatformSettingsAsync(
            client,
            operation: "remove",
            value: null,
            CancellationToken.None
        );

        var secretIds = await WaitForSecretIdsAsync(
            factory,
            "acme",
            count: 3,
            CancellationToken.None
        );
        Assert.Equal(3, secretIds.Count);
    }

    [Fact]
    public async Task ReloadPlatformConfiguration_WhenItPermitsAConfiguredAlgorithm_ProvisionsItsKeyForEveryTenant()
    {
        // The platform's configuration lists RS256 and PS256 only, so a tenant created now is provisioned without ES256.
        var platformSettings = new Dictionary<string, string?>();
        foreach (var name in SigningListNames)
        {
            platformSettings[$"OpenId:Platform:Settings:{name}:0"] = "RS256";
            platformSettings[$"OpenId:Platform:Settings:{name}:1"] = "PS256";
        }

        using var factory = CreateDynamicFactory(platformSettings);
        using var client = factory.CreateClient();

        await BootstrapAdminApplicationFactory.TokenRequest.AuthorizeAsync(
            client,
            CancellationToken.None
        );

        using var createResponse = await client.PostAsJsonAsync(
            $"/api/teams/{HostApplicationFactory.TeamId}/tenants",
            new
            {
                tenantId = "acme",
                displayName = "Acme",
                isDisabled = false,
                settings = new { },
            }
        );
        var createBody = await createResponse.Content.ReadAsStringAsync();
        Assert.True(createResponse.StatusCode == HttpStatusCode.Created, createBody);
        var initialSecretIds = await GetSecretIdsAsync(factory, "acme", CancellationToken.None);
        Assert.Equal(2, initialSecretIds.Count);

        // A configuration reload that adds ES256 to every list permits it; the reconciliation of the platform's own
        // team, which holds the tenant, seeds the key (ADR-1412), though nothing was written through the management
        // API.
        var configuration = (IConfigurationRoot)
            factory.Services.GetRequiredService<IConfiguration>();
        foreach (var name in SigningListNames)
        {
            configuration[$"OpenId:Platform:Settings:{name}:2"] = "ES256";
        }

        configuration.Reload();

        var secretIds = await WaitForSecretIdsAsync(
            factory,
            "acme",
            count: 3,
            CancellationToken.None
        );
        Assert.Equal(3, secretIds.Count);
    }

    [Fact]
    public async Task DeleteTenant_WithProvisionedKeys_DeletesItWithItsKeys()
    {
        using var factory = CreateDynamicFactory();
        using var client = factory.CreateClient();

        await BootstrapAdminApplicationFactory.TokenRequest.AuthorizeAsync(
            client,
            CancellationToken.None
        );

        using var createResponse = await client.PostAsJsonAsync(
            $"/api/teams/{HostApplicationFactory.TeamId}/tenants",
            new
            {
                tenantId = "acme",
                displayName = "Acme",
                isDisabled = false,
                settings = new { },
            }
        );
        var createBody = await createResponse.Content.ReadAsStringAsync();
        Assert.True(createResponse.StatusCode == HttpStatusCode.Created, createBody);
        var acmeSecretIds = await GetSecretIdsAsync(factory, "acme", CancellationToken.None);
        Assert.Equal(3, acmeSecretIds.Count);

        // The tenant's keys are part of it, so they do not block its deletion (ADR-1169).
        using var deleteResponse = await client.DeleteAsync("/api/tenants/acme");
        var deleteBody = await deleteResponse.Content.ReadAsStringAsync();
        Assert.True(deleteResponse.StatusCode == HttpStatusCode.NoContent, deleteBody);

        using var getResponse = await client.GetAsync("/api/tenants/acme");
        var getBody = await getResponse.Content.ReadAsStringAsync();
        Assert.True(getResponse.StatusCode == HttpStatusCode.NotFound, getBody);
    }

    private static void AssertRsaKey(JsonElement key, int modulusBits)
    {
        Assert.Equal("RSA", key.GetProperty("kty").GetString());
        var modulus = BinaryTextEncoding.DecodeToArray(
            key.GetProperty("n").GetString(),
            BinaryTextFormat.Base64UrlStrict
        );
        Assert.Equal(modulusBits / 8, modulus.Length);
    }

    private static async ValueTask<List<JsonElement>> GetJwksAsync(
        HttpClient client,
        string? host,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, JwksPath);
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);

        var jsonElement = JsonElement.Parse(body);
        return [.. jsonElement.GetProperty("keys").EnumerateArray().Select(key => key.Clone())];
    }

    private static JsonElement DecodeJwtHeader(string jwt) =>
        JsonElement.Parse(
            BinaryTextEncoding.DecodeToArray(jwt.Split('.')[0], BinaryTextFormat.Base64UrlStrict)
        );

    // One operation per signing list of the platform's settings: an "add" replaces the list with the value, a "remove"
    // drops it so the default applies again.
    private static async ValueTask PatchPlatformSettingsAsync(
        HttpClient client,
        string operation,
        string[]? value,
        CancellationToken cancellationToken
    )
    {
        var operations = SigningListNames.Select(name =>
            value is null
                ? (object)new { op = operation, path = $"/{name}" }
                : new
                {
                    op = operation,
                    path = $"/{name}",
                    value,
                }
        );

        using var request = new HttpRequestMessage(HttpMethod.Patch, "/api/platform/settings")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(operations),
                SecureEncoding.UTF8,
                "application/json-patch+json"
            ),
        };

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.NoContent, body);
    }

    // A change of the platform's settings reconciles every team in the background, so the keys of the other
    // tenants arrive after the change that permits them returns.
    private static async ValueTask<List<string>> WaitForSecretIdsAsync(
        HostApplicationFactory factory,
        string tenantId,
        int count,
        CancellationToken cancellationToken
    )
    {
        var stopwatch = Stopwatch.StartNew();
        var secretIds = await GetSecretIdsAsync(factory, tenantId, cancellationToken);
        while (secretIds.Count < count && stopwatch.Elapsed < TimeSpan.FromSeconds(15))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            secretIds = await GetSecretIdsAsync(factory, tenantId, cancellationToken);
        }

        return secretIds;
    }

    private static async ValueTask<List<string>> GetSecretIdsAsync(
        HostApplicationFactory factory,
        string tenantId,
        CancellationToken cancellationToken
    )
    {
        using var serviceScope = factory.CreateTenantScope(tenantId);
        await using var storeManager = await serviceScope
            .ServiceProvider.GetRequiredService<IStoreManagerFactory>()
            .CreateAsync(cancellationToken);
        var secrets = await storeManager
            .GetStore<ITenantStore>()
            .GetSecretsAsync(tenantId, cancellationToken);
        return [.. secrets.Value.Select(secret => secret.SecretId).Order(StringComparer.Ordinal)];
    }
}
