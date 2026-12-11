// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using NCode.Identity.OpenId.Settings;
using NCode.Secrets.RemoteKeys;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Endpoints;

/// <summary>
/// Drives a host whose tenants keep their keys in a key management service: every key the host creates is tagged
/// with the deployment and listed under it.
/// </summary>
// See ADR-1478.
// See NCodeGroup/Secrets ADR-1577: https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1577-a-remote-key-provider-lists-only-its-configured-locations-keys-retags-a-key-by-its-identifier-and-destroys-keys-recoverably.md
public class RemoteKeyDeploymentTests
{
    private const string JwksPath = "/oauth2/jwks";
    private const string ProviderSettingConfigKey =
        $"OpenId:Platform:Settings:{OpenIdSettingNames.TenantKeyProvider}";

    private static Dictionary<string, string?> CreateStaticConfiguration() =>
        new() { [ProviderSettingConfigKey] = TestRemoteKeyProvider.ProviderName };

    #region ListKeysAsync Tests

    [Fact]
    public async Task ListKeysAsync_AfterProvisioning_ListsEveryCreatedKeyOfTheDeployment()
    {
        using var provider = new TestRemoteKeyProvider();
        using var factory = new RemoteKeyApplicationFactory(provider, CreateStaticConfiguration());
        using var client = factory.CreateClient();

        // The first request serves the tenant, which provisions its keys.
        await GetJwksAsync(client, CancellationToken.None);

        var listed = await ListAsync(provider, "integration", CancellationToken.None);
        Assert.NotEmpty(provider.CreatedKeyIds);
        Assert.Equal(
            provider.CreatedKeyIds.Order(StringComparer.Ordinal),
            listed.Select(listing => listing.KeyId).Order(StringComparer.Ordinal)
        );
        Assert.All(
            listed,
            listing => Assert.StartsWith("ncid-", listing.GroupName, StringComparison.Ordinal)
        );

        var other = await ListAsync(provider, "other", CancellationToken.None);
        Assert.Empty(other);
    }

    #endregion

    #region Helpers

    private static async ValueTask<List<RemoteKeyListing>> ListAsync(
        TestRemoteKeyProvider provider,
        string deployment,
        CancellationToken cancellationToken
    )
    {
        var listed = new List<RemoteKeyListing>();
        await foreach (
            var listing in provider.ListKeysAsync(
                new RemoteKeyListRequest { Deployment = deployment },
                cancellationToken
            )
        )
        {
            listed.Add(listing);
        }

        return listed;
    }

    private static async ValueTask GetJwksAsync(
        HttpClient client,
        CancellationToken cancellationToken
    )
    {
        using var response = await client.GetAsync(JwksPath, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.NotEmpty(JsonElement.Parse(body).GetProperty("keys").EnumerateArray());
    }

    #endregion
}
