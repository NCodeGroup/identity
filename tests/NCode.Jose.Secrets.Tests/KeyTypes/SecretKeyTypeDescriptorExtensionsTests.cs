// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Secrets.KeyTypes;

// See ADR-1104.
public class SecretKeyTypeDescriptorExtensionsTests : BaseTests
{
    private static ISecretKeyTypeDescriptor GetEccDescriptor(ServiceProvider serviceProvider)
    {
        var catalog = serviceProvider.GetRequiredService<ISecretKeyTypeCatalog>();
        Assert.True(catalog.TryGet(SecretKeyTypes.Ecc, out var descriptor));
        return descriptor;
    }

    private static ServiceProvider CreateServiceProvider()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSecretsLibrary();
        return serviceCollection.BuildServiceProvider();
    }

    #region ImportPublicKey Tests

    [Fact]
    public async Task ImportPublicKey_WhenTheMaterialIsAnEcJwk_ReturnsAPublicKey()
    {
        await using var serviceProvider = CreateServiceProvider();
        var descriptor = GetEccDescriptor(serviceProvider);
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = ecdsa.ExportParameters(includePrivateParameters: false);
        var x = BinaryTextEncoding.EncodeToString(
            parameters.Q.X!,
            BinaryTextFormat.Base64UrlStrict
        );
        var y = BinaryTextEncoding.EncodeToString(
            parameters.Q.Y!,
            BinaryTextFormat.Base64UrlStrict
        );
        var importParameters = new SecretKeyImportParameters
        {
            Format = SecretKeyImportFormats.Jwk,
            KeyMaterial = $$"""{"kty":"EC","crv":"P-256","x":"{{x}}","y":"{{y}}"}""",
        };
        var metadata = new KeyMetadata { KeyId = "ec-public" };

        var secretKey = descriptor.ImportPublicKey(metadata, importParameters);

        var eccKey = Assert.IsAssignableFrom<EccSecretKey>(secretKey);
        Assert.Equal("ec-public", eccKey.KeyId);
        using var exported = eccKey.ExportECDsa();
        var exportedPublicParameters = exported.ExportParameters(includePrivateParameters: false);

        Assert.ThrowsAny<CryptographicException>(() =>
            exported.ExportParameters(includePrivateParameters: true)
        );
        Assert.Equal(parameters.Q.X, exportedPublicParameters.Q.X);
    }

    [Fact]
    public async Task ImportPublicKey_WhenTheMaterialIsMalformed_Throws()
    {
        await using var serviceProvider = CreateServiceProvider();
        var descriptor = GetEccDescriptor(serviceProvider);
        var importParameters = new SecretKeyImportParameters
        {
            Format = SecretKeyImportFormats.Jwk,
            KeyMaterial = "not a jwk",
        };

        var metadata = new KeyMetadata { KeyId = "bad" };

        var exception = Assert.Throws<ArgumentException>(() =>
            descriptor.ImportPublicKey(metadata, importParameters)
        );

        Assert.NotEmpty(exception.Message);
    }

    [Fact]
    public void ImportPublicKey_WhenTheDescriptorIsNull_Throws()
    {
        ISecretKeyTypeDescriptor? descriptor = null;
        var importParameters = new SecretKeyImportParameters
        {
            Format = SecretKeyImportFormats.Jwk,
            KeyMaterial = "{}",
        };

        var metadata = new KeyMetadata { KeyId = "null" };

        var exception = Assert.Throws<ArgumentNullException>(() =>
            descriptor!.ImportPublicKey(metadata, importParameters)
        );

        Assert.Equal("descriptor", exception.ParamName);
    }

    #endregion
}
