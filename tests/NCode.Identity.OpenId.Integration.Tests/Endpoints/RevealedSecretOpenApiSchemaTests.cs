// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Endpoints;

/// <summary>
/// Reads the OpenAPI document the host serves and asserts that a revealed secret is described as the string its JSON
/// converter writes.
/// </summary>
public class RevealedSecretOpenApiSchemaTests
{
    #region Helpers

    private static async ValueTask<JsonElement> GetDocumentAsync(
        HostApplicationFactory factory,
        CancellationToken cancellationToken
    )
    {
        var client = factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json", cancellationToken);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonElement.Parse(body);
    }

    private static string[] GetTypes(JsonElement property)
    {
        var types = property.GetProperty("type").EnumerateArray();
        return types.Select(type => type.GetString() ?? string.Empty).Order().ToArray();
    }

    #endregion

    [Theory]
    [InlineData("CreatedSecretResource", "secretMaterial", "managedBy")]
    [InlineData("RegisterClientResponse", "client_secret", "client_name")]
    public async Task RevealedSecret_Always_IsDescribedAsTheSameNullableStringAsItsNeighbour(
        string schemaName,
        string secretProperty,
        string stringProperty
    )
    {
        using var factory = new HostApplicationFactory();

        var document = await GetDocumentAsync(factory, CancellationToken.None);

        var schemas = document.GetProperty("components").GetProperty("schemas");
        var properties = schemas.GetProperty(schemaName).GetProperty("properties");
        var secret = properties.GetProperty(secretProperty);
        Assert.False(secret.TryGetProperty("$ref", out _));
        Assert.False(secret.TryGetProperty("oneOf", out _));
        Assert.False(secret.TryGetProperty("properties", out _));
        Assert.Equal(GetTypes(properties.GetProperty(stringProperty)), GetTypes(secret));
        Assert.False(schemas.TryGetProperty("SecretOfchar", out _));
    }
}
