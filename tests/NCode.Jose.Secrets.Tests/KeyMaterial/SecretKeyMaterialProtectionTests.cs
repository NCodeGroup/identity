// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.Secrets.Keys;
using NCode.Identity.Secrets.KeyTypes;

namespace NCode.Identity.Secrets.KeyMaterial;

#pragma warning disable SYSLIB5006

// See ADR-1540: every key type protects its private material through the registered
// ISecretKeyMaterialProtector and unprotects it through the same protector for each use.
public sealed class SecretKeyMaterialProtectionTests : IAsyncDisposable
{
    private const int ProtectionOverheadBytes = 28;

    private RecordingSecretKeyMaterialProtector Protector { get; } = new();
    private ServiceProvider ServiceProvider { get; }

    public SecretKeyMaterialProtectionTests()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton<ISecretKeyMaterialProtector>(Protector);
        serviceCollection.AddSecretsLibrary();
        ServiceProvider = serviceCollection.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await ServiceProvider.DisposeAsync();
        Protector.Dispose();
    }

    private void AssertProtected(byte[] plaintext)
    {
        var recordedPlaintext = Assert.Single(Protector.Plaintexts);
        Assert.Equal(plaintext, recordedPlaintext);

        var recordedProtected = Assert.Single(Protector.Protected);
        var plaintextIndex = recordedProtected.AsSpan().IndexOf(plaintext);
        Assert.Equal(plaintext.Length + ProtectionOverheadBytes, recordedProtected.Length);
        Assert.Equal(-1, plaintextIndex);
    }

    #region CreateRsaPkcs8 Tests

    [Fact]
    public void CreateRsaPkcs8_Always_ProtectsAndUnprotectsThroughTheRegisteredProtector()
    {
        using var rsa = RSA.Create(2048);
        var pkcs8 = rsa.ExportPkcs8PrivateKey();
        var factory = ServiceProvider.GetRequiredService<ISecretKeyFactory>();
        var metadata = new KeyMetadata { KeyId = "rsa" };

        var secretKey = factory.CreateRsaPkcs8(metadata, pkcs8);
        using var exported = secretKey.ExportRSA();
        var exportedPkcs8 = exported.ExportPkcs8PrivateKey();

        AssertProtected(pkcs8);
        Assert.Equal(pkcs8, exportedPkcs8);
        Assert.Equal(1, Protector.UnprotectCount);
    }

    #endregion

    #region CreateEccPkcs8 Tests

    [Fact]
    public void CreateEccPkcs8_Always_ProtectsAndUnprotectsThroughTheRegisteredProtector()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pkcs8 = ecdsa.ExportPkcs8PrivateKey();
        var factory = ServiceProvider.GetRequiredService<ISecretKeyFactory>();
        var metadata = new KeyMetadata { KeyId = "ecc" };

        var secretKey = factory.CreateEccPkcs8(metadata, pkcs8);
        using var exported = secretKey.ExportECDsa();
        var exportedPkcs8 = exported.ExportPkcs8PrivateKey();

        AssertProtected(pkcs8);
        Assert.Equal(pkcs8, exportedPkcs8);
        Assert.Equal(1, Protector.UnprotectCount);
    }

    #endregion

    #region CreateSymmetric Tests

    [Fact]
    public void CreateSymmetric_Always_ProtectsAndUnprotectsThroughTheRegisteredProtector()
    {
        var privateKey = RandomNumberGenerator.GetBytes(32);
        var factory = ServiceProvider.GetRequiredService<ISecretKeyFactory>();
        var metadata = new KeyMetadata { KeyId = "symmetric" };
        var privateKeySpan = privateKey.AsSpan();

        var secretKey = factory.CreateSymmetric(metadata, privateKeySpan);
        var exported = BufferFactory.CreateArrayBufferWriter();
        secretKey.ExportPrivateKey(ref exported);
        var exportedPrivateKey = exported.WrittenSpan.ToArray();

        AssertProtected(privateKey);
        Assert.Equal(privateKey, exportedPrivateKey);
        Assert.Equal(1, Protector.UnprotectCount);
    }

    #endregion

    #region DeserializeKeyMaterial Tests

    [Fact]
    public void DeserializeKeyMaterial_AkpPkcs8_ProtectsAndUnprotectsThroughTheRegisteredProtector()
    {
        if (!MLDsa.IsSupported)
            return;

        using var mlDsa = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa44);
        var pkcs8 = mlDsa.ExportPkcs8PrivateKey();
        var catalog = ServiceProvider.GetRequiredService<ISecretKeyTypeCatalog>();
        Assert.True(catalog.TryGet(SecretKeyTypes.Akp, out var descriptor));
        var metadata = new KeyMetadata { KeyId = "akp" };

        var deserialized = descriptor.DeserializeKeyMaterial(
            metadata,
            SecretEncodings.Pkcs8,
            pkcs8
        );
        var secretKey = Assert.IsAssignableFrom<AkpSecretKey>(deserialized);
        using var exported = secretKey.ExportMLDsa();
        var exportedPkcs8 = exported.ExportPkcs8PrivateKey();

        AssertProtected(pkcs8);
        Assert.Equal(pkcs8, exportedPkcs8);
        Assert.Equal(1, Protector.UnprotectCount);
    }

    #endregion

    // Wraps the default protector and records what it protects and unprotects, to show the key types use the protector
    // a host registers.
    private sealed class RecordingSecretKeyMaterialProtector
        : ISecretKeyMaterialProtector,
            IDisposable
    {
        private DefaultSecretKeyMaterialProtector Inner { get; } = new();

        public List<byte[]> Plaintexts { get; } = [];
        public List<byte[]> Protected { get; } = [];
        public int UnprotectCount { get; private set; }

        public void Dispose() => Inner.Dispose();

        public int GetProtectedLength(int plaintextLength) =>
            Inner.GetProtectedLength(plaintextLength);

        public int Protect(ReadOnlySpan<byte> plaintext, Span<byte> destination)
        {
            Plaintexts.Add(plaintext.ToArray());
            var bytesWritten = Inner.Protect(plaintext, destination);
            Protected.Add(destination[..bytesWritten].ToArray());
            return bytesWritten;
        }

        public int GetPlaintextLength(int protectedLength) =>
            Inner.GetPlaintextLength(protectedLength);

        public int Unprotect(ReadOnlySpan<byte> protectedData, Span<byte> destination)
        {
            UnprotectCount++;
            return Inner.Unprotect(protectedData, destination);
        }
    }
}
