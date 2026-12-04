// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.Jose.EdDsa.Keys;
using NCode.Identity.Jose.EdDsa.KeyTypes;
using NCode.Identity.Secrets;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using NCode.Identity.Secrets.KeyTypes;
using Xunit;

namespace NCode.Identity.Jose.EdDsa.Tests.Keys;

// See ADR-1540: an OKP key protects its private material through the registered ISecretKeyMaterialProtector and
// unprotects it through the same protector for each use.
public sealed class DefaultOkpSecretKeyTests : IAsyncDisposable
{
    private const int ProtectionOverheadBytes = 28;

    private ServiceProvider DefaultServiceProvider { get; }
    private RecordingSecretKeyMaterialProtector Protector { get; }
    private ServiceProvider ServiceProvider { get; }

    // The default protector is internal to NCode.Jose.Secrets, so a first provider resolves it for the recorder to wrap.
    public DefaultOkpSecretKeyTests()
    {
        var defaultServiceCollection = new ServiceCollection();
        defaultServiceCollection.AddSecretsLibrary();
        DefaultServiceProvider = defaultServiceCollection.BuildServiceProvider();
        var inner = DefaultServiceProvider.GetRequiredService<ISecretKeyMaterialProtector>();
        Protector = new RecordingSecretKeyMaterialProtector(inner);

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddSingleton<ISecretKeyMaterialProtector>(Protector);
        serviceCollection.AddSecretsLibrary().AddJoseLibrary().AddEdDsa();
        ServiceProvider = serviceCollection.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await ServiceProvider.DisposeAsync();
        await DefaultServiceProvider.DisposeAsync();
    }

    #region ExportPrivateKey Tests

    [Theory]
    [InlineData(OkpCurves.Ed25519Name)]
    [InlineData(OkpCurves.Ed448Name)]
    [InlineData(OkpCurves.X25519Name)]
    [InlineData(OkpCurves.X448Name)]
    public void ExportPrivateKey_Always_UnprotectsThroughTheRegisteredProtector(string curveName)
    {
        Assert.True(OkpCurves.TryGetByName(curveName, out OkpCurve? curve));
        var seed = RandomNumberGenerator.GetBytes(curve.PrivateKeySize);
        var pkcs8 = OkpKeyEncoder.BuildPkcs8(curve, seed);
        var catalog = ServiceProvider.GetRequiredService<ISecretKeyTypeCatalog>();
        Assert.True(catalog.TryGet(OkpSecretKey.TypeName, out var descriptor));
        var secretKey = Assert.IsAssignableFrom<OkpSecretKey>(
            descriptor.DeserializeKeyMaterial(
                new KeyMetadata { KeyId = "okp" },
                SecretEncodings.Pkcs8,
                pkcs8
            )
        );

        var exported = BufferFactory.CreateArrayBufferWriter();
        secretKey.ExportPrivateKey(ref exported);

        var recordedPlaintext = Assert.Single(Protector.Plaintexts);
        Assert.Equal(seed, recordedPlaintext);
        var recordedProtected = Assert.Single(Protector.Protected);
        Assert.Equal(seed.Length + ProtectionOverheadBytes, recordedProtected.Length);
        Assert.Equal(-1, recordedProtected.AsSpan().IndexOf(seed));
        Assert.Equal(seed, exported.WrittenSpan.ToArray());
        Assert.Equal(1, Protector.UnprotectCount);
    }

    #endregion

    // Wraps the protector a host would use and records what it protects and unprotects, to show the key uses the
    // protector a host registers.
    private sealed class RecordingSecretKeyMaterialProtector(ISecretKeyMaterialProtector inner)
        : ISecretKeyMaterialProtector
    {
        public List<byte[]> Plaintexts { get; } = [];
        public List<byte[]> Protected { get; } = [];
        public int UnprotectCount { get; private set; }

        public int GetProtectedLength(int plaintextLength) =>
            inner.GetProtectedLength(plaintextLength);

        public int Protect(ReadOnlySpan<byte> plaintext, Span<byte> destination)
        {
            Plaintexts.Add(plaintext.ToArray());
            var bytesWritten = inner.Protect(plaintext, destination);
            Protected.Add(destination[..bytesWritten].ToArray());
            return bytesWritten;
        }

        public int GetPlaintextLength(int protectedLength) =>
            inner.GetPlaintextLength(protectedLength);

        public int Unprotect(ReadOnlySpan<byte> protectedData, Span<byte> destination)
        {
            UnprotectCount++;
            return inner.Unprotect(protectedData, destination);
        }
    }
}
