// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using NCode.Buffers;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using NCode.Identity.Secrets.Persistence;
using NCode.Jose.Secrets;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Endpoints;

// A client secret the server only compares is stored as a one-way verifier; a client registered for client_secret_jwt,
// which keys an HMAC from its secret, is issued one the server can read back. The stored form always matches the method
// the client is registered for (ADR-1391).
public class ClientSecretStorageTests
{
    private const string TenantApiPath = $"/api/tenants/{HostApplicationFactory.TenantId}";

    [Fact]
    public async Task PostSecret_ForAClientThatComparesItsSecret_StoresOnlyAVerifierAndRevealsTheSecretOnce()
    {
        using var factory = new BootstrapAdminApplicationFactory();
        using var administrator = await factory.CreateAdministratorClientAsync(
            CancellationToken.None
        );
        var client = CreateHttpClient(factory);

        var clientId = await CreateClientAsync(
            administrator,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
            CancellationToken.None
        );
        var (secretId, secretMaterial) = await CreateSecretAsync(
            administrator,
            clientId,
            CancellationToken.None
        );

        var secrets = await factory.GetClientSecretsAsync(clientId, CancellationToken.None);
        var stored = Assert.Single(secrets);
        Assert.Equal(secretId, stored.SecretId);
        Assert.Equal(SecretEncodings.Verifier, stored.SecretEncoding);
        var revocationError = await ClientAuthenticationProbe.RevokeWithSecretAsync(
            client,
            clientId,
            secretMaterial,
            CancellationToken.None
        );
        Assert.Null(revocationError);
        var wrongSecretError = await ClientAuthenticationProbe.RevokeWithSecretAsync(
            client,
            clientId,
            secretMaterial + "x",
            CancellationToken.None
        );
        Assert.Equal("invalid_client", wrongSecretError);

        // No read returns the material again.
        using var getResponse = await administrator.GetAsync(
            $"{TenantApiPath}/clients/{clientId}/secrets/{secretId}"
        );
        var getBody = await getResponse.Content.ReadAsStringAsync();
        Assert.True(getResponse.StatusCode == HttpStatusCode.OK, getBody);
        Assert.DoesNotContain(secretMaterial, getBody, StringComparison.Ordinal);
        Assert.False(JsonElement.Parse(getBody).TryGetProperty("secretMaterial", out _));
    }

    [Fact]
    public async Task PostSecret_ForAClientSecretJwtClient_StoresASecretThatKeysTheClientAssertion()
    {
        using var factory = new BootstrapAdminApplicationFactory();
        using var administrator = await factory.CreateAdministratorClientAsync(
            CancellationToken.None
        );
        var client = CreateHttpClient(factory);
        var issuer = await ClientAuthenticationProbe.GetIssuerAsync(client, CancellationToken.None);

        var clientId = await CreateClientAsync(
            administrator,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
            CancellationToken.None
        );
        var (_, secretMaterial) = await CreateSecretAsync(
            administrator,
            clientId,
            CancellationToken.None
        );

        var secrets = await factory.GetClientSecretsAsync(clientId, CancellationToken.None);
        var stored = Assert.Single(secrets);
        Assert.Equal(SecretEncodings.SymmetricRaw, stored.SecretEncoding);
        var revocationError = await ClientAuthenticationProbe.RevokeWithAssertionAsync(
            client,
            clientId,
            secretMaterial,
            issuer,
            CancellationToken.None
        );
        Assert.Null(revocationError);
    }

    [Fact]
    public async Task PatchSettings_WhenSwitchedToClientSecretJwt_IssuesASecretThatKeysTheAssertionAndRevealsItOnce()
    {
        using var factory = new BootstrapAdminApplicationFactory();
        using var administrator = await factory.CreateAdministratorClientAsync(
            CancellationToken.None
        );
        var client = CreateHttpClient(factory);
        var issuer = await ClientAuthenticationProbe.GetIssuerAsync(client, CancellationToken.None);

        var clientId = await CreateClientAsync(
            administrator,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
            CancellationToken.None
        );
        var (verifiedSecretId, verifiedSecret) = await CreateSecretAsync(
            administrator,
            clientId,
            CancellationToken.None
        );

        // A verifier is no HMAC key, so the change issues a secret the server can read back, revealed only in its
        // response, and removes the verifier, which cannot authenticate the client with that method.
        var issued = await SetAuthenticationMethodAsync(
            administrator,
            clientId,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
            CancellationToken.None
        );

        Assert.NotNull(issued);
        var (issuedSecretId, issuedSecret) = issued.Value;
        Assert.NotEqual(verifiedSecretId, issuedSecretId);
        var secrets = await factory.GetClientSecretsAsync(clientId, CancellationToken.None);
        var stored = Assert.Single(secrets);
        Assert.Equal(issuedSecretId, stored.SecretId);
        Assert.Equal(SecretEncodings.SymmetricRaw, stored.SecretEncoding);
        var isVerifier = await IsVerifierAsync(
            administrator,
            clientId,
            issuedSecretId,
            CancellationToken.None
        );
        Assert.False(isVerifier);
        var revocationError = await ClientAuthenticationProbe.RevokeWithAssertionAsync(
            client,
            clientId,
            issuedSecret,
            issuer,
            CancellationToken.None
        );
        Assert.Null(revocationError);
        var verifiedSecretError = await ClientAuthenticationProbe.RevokeWithAssertionAsync(
            client,
            clientId,
            verifiedSecret,
            issuer,
            CancellationToken.None
        );
        Assert.Equal("invalid_client", verifiedSecretError);
    }

    [Fact]
    public async Task PatchSettings_WhenSwitchedAwayFromClientSecretJwt_StoresTheSecretAsAVerifier()
    {
        using var factory = new BootstrapAdminApplicationFactory();
        using var administrator = await factory.CreateAdministratorClientAsync(
            CancellationToken.None
        );
        var client = CreateHttpClient(factory);

        var clientId = await CreateClientAsync(
            administrator,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
            CancellationToken.None
        );
        var (secretId, secretMaterial) = await CreateSecretAsync(
            administrator,
            clientId,
            CancellationToken.None
        );

        var issued = await SetAuthenticationMethodAsync(
            administrator,
            clientId,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
            CancellationToken.None
        );

        // The client keeps its secret, which the server cannot read back: its octets are replaced by the
        // verifier that fits a generated secret, and a presented copy of it authenticates the client.
        Assert.Null(issued);
        var secrets = await factory.GetClientSecretsAsync(clientId, CancellationToken.None);
        var stored = Assert.Single(secrets);
        Assert.NotEqual(secretId, stored.SecretId);
        Assert.Equal(SecretEncodings.Verifier, stored.SecretEncoding);
        Assert.Equal(SecretOrigins.Generated, stored.Origin);
        var isVerifier = await IsVerifierAsync(
            administrator,
            clientId,
            stored.SecretId,
            CancellationToken.None
        );
        Assert.True(isVerifier);
        var revocationError = await ClientAuthenticationProbe.RevokeWithSecretAsync(
            client,
            clientId,
            secretMaterial,
            CancellationToken.None
        );
        Assert.Null(revocationError);
        var wrongSecretError = await ClientAuthenticationProbe.RevokeWithSecretAsync(
            client,
            clientId,
            secretMaterial + "x",
            CancellationToken.None
        );
        Assert.Equal("invalid_client", wrongSecretError);
    }

    [Fact]
    public async Task PatchSettings_WhenTheMethodIsUnchanged_IssuesNoSecret()
    {
        using var factory = new BootstrapAdminApplicationFactory();
        using var administrator = await factory.CreateAdministratorClientAsync(
            CancellationToken.None
        );

        // A client created without a secret keeps none when other settings change, so an edit never issues one.
        var clientId = await CreateClientAsync(
            administrator,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
            CancellationToken.None
        );

        var (statusCode, body) = await PatchSettingsAsync(
            administrator,
            $"{TenantApiPath}/clients/{clientId}/settings",
            "client_name",
            "renamed client",
            CancellationToken.None
        );

        Assert.True(statusCode == HttpStatusCode.NoContent, body);
        var secrets = await factory.GetClientSecretsAsync(clientId, CancellationToken.None);
        Assert.Empty(secrets);
    }

    [Fact]
    public async Task PatchTenantSettings_WhenTheTenantsMethodChanges_KeepsEveryStoredClientsMethod()
    {
        using var factory = new BootstrapAdminApplicationFactory();
        using var administrator = await factory.CreateAdministratorClientAsync(
            CancellationToken.None
        );
        var client = CreateHttpClient(factory);

        var (tenantStatusCode, tenantBody) = await PatchSettingsAsync(
            administrator,
            $"{TenantApiPath}/settings",
            "token_endpoint_auth_method",
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretPost,
            CancellationToken.None
        );
        Assert.True(tenantStatusCode == HttpStatusCode.NoContent, tenantBody);

        // The client names no method, so it is registered for the tenant's, and its secret is stored as a verifier.
        using var createResponse = await administrator.PostAsJsonAsync(
            $"{TenantApiPath}/clients",
            new { isDisabled = false, settings = new Dictionary<string, object>() }
        );
        var createBody = await createResponse.Content.ReadAsStringAsync();
        Assert.True(createResponse.StatusCode == HttpStatusCode.Created, createBody);
        var clientId = GetRequiredString(JsonElement.Parse(createBody), "clientId");
        var (secretId, secretMaterial) = await CreateSecretAsync(
            administrator,
            clientId,
            CancellationToken.None
        );
        var isVerifier = await IsVerifierAsync(
            administrator,
            clientId,
            secretId,
            CancellationToken.None
        );
        Assert.True(isVerifier);

        (tenantStatusCode, tenantBody) = await PatchSettingsAsync(
            administrator,
            $"{TenantApiPath}/settings",
            "token_endpoint_auth_method",
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt,
            CancellationToken.None
        );
        Assert.True(tenantStatusCode == HttpStatusCode.NoContent, tenantBody);

        // The tenant's new method moves no stored client's method, so the client still authenticates with its verifier.
        var revocationError = await ClientAuthenticationProbe.RevokeWithSecretAsync(
            client,
            clientId,
            secretMaterial,
            CancellationToken.None
        );
        Assert.Null(revocationError);
    }

    [Fact]
    public async Task PostClient_WhenAComparedSecretWouldSignRequestObjects_RefusesTheSettings()
    {
        // A secret stored as a one-way verifier keys no HS256 request object. See ADR-1391.
        using var factory = new BootstrapAdminApplicationFactory();
        using var administrator = await factory.CreateAdministratorClientAsync(
            CancellationToken.None
        );

        using var response = await administrator.PostAsJsonAsync(
            $"{TenantApiPath}/clients",
            new
            {
                isDisabled = false,
                settings = new Dictionary<string, object>
                {
                    ["token_endpoint_auth_method"] = OpenIdProtocol
                        .ClientAuthenticationMethods
                        .ClientSecretBasic,
                    ["request_object_signing_alg_values_supported"] = new[] { "HS256" },
                },
            }
        );

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        Assert.Contains(
            "request_object_signing_alg_values_supported",
            body,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task BootstrapAdministrator_IsStoredAsAVerifierOfItsConfiguredSecret()
    {
        using var factory = new BootstrapAdminApplicationFactory();
        using var administrator = await factory.CreateAdministratorClientAsync(
            CancellationToken.None
        );

        var secrets = await factory.GetClientSecretsAsync(
            BootstrapAdminApplicationFactory.ClientId,
            CancellationToken.None
        );
        var stored = Assert.Single(secrets);
        Assert.Equal(SecretEncodings.Verifier, stored.SecretEncoding);
    }

    #region Scaffolding

    private static HttpClient CreateHttpClient(HostApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async ValueTask<string> CreateClientAsync(
        HttpClient administrator,
        string tokenEndpointAuthMethod,
        CancellationToken cancellationToken
    )
    {
        using var response = await administrator.PostAsJsonAsync(
            $"{TenantApiPath}/clients",
            new
            {
                isDisabled = false,
                settings = new Dictionary<string, object>
                {
                    ["token_endpoint_auth_method"] = tokenEndpointAuthMethod,
                },
            },
            cancellationToken
        );
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, body);
        return GetRequiredString(JsonElement.Parse(body), "clientId");
    }

    // Returns the secret the change issued, which its response reveals once, or null when the client keeps its secret.
    private static async ValueTask<(
        string SecretId,
        string SecretMaterial
    )?> SetAuthenticationMethodAsync(
        HttpClient administrator,
        string clientId,
        string tokenEndpointAuthMethod,
        CancellationToken cancellationToken
    )
    {
        var operations = new[]
        {
            new
            {
                op = "replace",
                path = "/token_endpoint_auth_method",
                value = tokenEndpointAuthMethod,
            },
        };
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"{TenantApiPath}/clients/{clientId}/settings"
        )
        {
            Content = new StringContent(
                JsonSerializer.Serialize(operations),
                SecureEncoding.UTF8,
                "application/json-patch+json"
            ),
        };

        using var response = await administrator.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }

        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.True(response.Headers.CacheControl?.NoStore, body);
        var jsonElement = JsonElement.Parse(body);
        return (
            GetRequiredString(jsonElement, "secretId"),
            GetRequiredString(jsonElement, "secretMaterial")
        );
    }

    private static async ValueTask<(HttpStatusCode StatusCode, string Body)> PatchSettingsAsync(
        HttpClient administrator,
        string path,
        string settingName,
        string value,
        CancellationToken cancellationToken
    )
    {
        var operations = new[]
        {
            new
            {
                op = "add",
                path = $"/{settingName}",
                value,
            },
        };
        using var request = new HttpRequestMessage(HttpMethod.Patch, path)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(operations),
                SecureEncoding.UTF8,
                "application/json-patch+json"
            ),
        };

        using var response = await administrator.SendAsync(request, cancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private static async ValueTask<(string SecretId, string SecretMaterial)> CreateSecretAsync(
        HttpClient administrator,
        string clientId,
        CancellationToken cancellationToken
    )
    {
        using var response = await administrator.PostAsJsonAsync(
            $"{TenantApiPath}/clients/{clientId}/secrets",
            new
            {
                secretType = "symmetric",
                keySizeBits = 256,
                expiresWhen = DateTimeOffset.UtcNow.AddYears(1),
            },
            cancellationToken
        );
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, body);
        var jsonElement = JsonElement.Parse(body);
        return (
            GetRequiredString(jsonElement, "secretId"),
            GetRequiredString(jsonElement, "secretMaterial")
        );
    }

    private static async ValueTask<bool> IsVerifierAsync(
        HttpClient administrator,
        string clientId,
        string secretId,
        CancellationToken cancellationToken
    )
    {
        using var response = await administrator.GetAsync(
            $"{TenantApiPath}/clients/{clientId}/secrets/{secretId}",
            cancellationToken
        );
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        return JsonElement.Parse(body).GetProperty("isVerifier").GetBoolean();
    }

    private static string GetRequiredString(JsonElement jsonElement, string propertyName)
    {
        var value = jsonElement.GetProperty(propertyName).GetString();
        Assert.NotNull(value);
        return value;
    }

    #endregion
}
