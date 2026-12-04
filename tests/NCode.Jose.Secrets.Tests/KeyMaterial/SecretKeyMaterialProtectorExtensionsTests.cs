// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using NCode.Buffers;

namespace NCode.Identity.Secrets.KeyMaterial;

// See ADR-1540.
public class SecretKeyMaterialProtectorExtensionsTests : BaseTests
{
    private const int PlaintextLength = 48;
    private const int OverheadBytes = 28;

    private static byte[] CreatePlaintext() => RandomNumberGenerator.GetBytes(PlaintextLength);

    private byte[] ProtectToArray(byte[] plaintext)
    {
        var protectedData = SecretKeyMaterialProtector.Protect(plaintext);
        return protectedData.ToArray();
    }

    #region Protect Tests

    [Fact]
    public void Protect_Always_ReturnsTheProtectedFormThatRoundTrips()
    {
        var plaintext = CreatePlaintext();

        var protectedData = ProtectToArray(plaintext);

        Assert.Equal(plaintext.Length + OverheadBytes, protectedData.Length);
        Assert.Equal(-1, protectedData.AsSpan().IndexOf(plaintext));

        var actual = new byte[SecretKeyMaterialProtector.GetPlaintextLength(protectedData.Length)];
        var bytesWritten = SecretKeyMaterialProtector.Unprotect(protectedData, actual);
        Assert.Equal(plaintext.Length, bytesWritten);
        Assert.Equal(plaintext, actual);
    }

    [Fact]
    public void Protect_WhenTheProtectorIsNull_Throws()
    {
        ISecretKeyMaterialProtector? protector = null;

        var exception = Assert.Throws<ArgumentNullException>(() =>
            protector!.Protect(CreatePlaintext())
        );

        Assert.Equal("protector", exception.ParamName);
    }

    #endregion

    #region RentUnprotected Tests

    [Fact]
    public void RentUnprotected_Always_RentsThePlaintext()
    {
        var plaintext = CreatePlaintext();
        var protectedData = ProtectToArray(plaintext);

        using var lease = SecretKeyMaterialProtector.RentUnprotected(
            protectedData,
            out var rentedPlaintext
        );

        var actual = rentedPlaintext.ToArray();
        Assert.Equal(plaintext, actual);
    }

    [Fact]
    public void RentUnprotected_WhenTheProtectedDataIsTampered_ThrowsCryptographicException()
    {
        var plaintext = CreatePlaintext();
        var protectedData = ProtectToArray(plaintext);
        protectedData[20] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() =>
        {
            using var lease = SecretKeyMaterialProtector.RentUnprotected(protectedData, out _);
        });
    }

    [Fact]
    public void RentUnprotected_WhenTheProtectedDataIsTruncated_ThrowsCryptographicException()
    {
        var protectedData = new byte[10];

        Assert.ThrowsAny<CryptographicException>(() =>
        {
            using var lease = SecretKeyMaterialProtector.RentUnprotected(protectedData, out _);
        });
    }

    #endregion

    #region Unprotect Tests

    [Fact]
    public void Unprotect_Always_WritesThePlaintextToTheWriter()
    {
        var plaintext = CreatePlaintext();
        var protectedData = ProtectToArray(plaintext);
        var keyMaterial = BufferFactory.CreateArrayBufferWriter();

        SecretKeyMaterialProtector.Unprotect(protectedData, ref keyMaterial);

        var actual = keyMaterial.WrittenSpan.ToArray();
        Assert.Equal(plaintext, actual);
    }

    [Fact]
    public void Unprotect_WhenTheProtectedDataIsTampered_ThrowsCryptographicException()
    {
        var plaintext = CreatePlaintext();
        var protectedData = ProtectToArray(plaintext);
        protectedData[20] ^= 0x01;
        var keyMaterial = BufferFactory.CreateArrayBufferWriter();

        Assert.ThrowsAny<CryptographicException>(() =>
            SecretKeyMaterialProtector.Unprotect(protectedData, ref keyMaterial)
        );
    }

    [Fact]
    public void Unprotect_WhenTheProtectedDataIsTruncated_ThrowsCryptographicException()
    {
        var protectedData = new byte[10];
        var keyMaterial = BufferFactory.CreateArrayBufferWriter();

        Assert.ThrowsAny<CryptographicException>(() =>
            SecretKeyMaterialProtector.Unprotect(protectedData, ref keyMaterial)
        );
    }

    #endregion

    #region UnprotectPkcs8PrivateKey Tests

    [Fact]
    public void UnprotectPkcs8PrivateKey_Always_ImportsTheKey()
    {
        using var original = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pkcs8PrivateKey = original.ExportPkcs8PrivateKey();
        var protectedData = ProtectToArray(pkcs8PrivateKey);

        using var imported = SecretKeyMaterialProtector.UnprotectPkcs8PrivateKey(
            protectedData,
            ECDsa.Create
        );

        var actual = imported.ExportPkcs8PrivateKey();
        Assert.Equal(pkcs8PrivateKey, actual);
    }

    [Fact]
    public void UnprotectPkcs8PrivateKey_WhenTheImportFails_DisposesTheAlgorithm()
    {
        var plaintext = CreatePlaintext();
        var protectedData = ProtectToArray(plaintext);
        var instance = new FailingEcdsa();

        Assert.ThrowsAny<CryptographicException>(() =>
            SecretKeyMaterialProtector.UnprotectPkcs8PrivateKey(protectedData, () => instance)
        );

        Assert.True(instance.IsDisposed);
    }

    #endregion

    private sealed class FailingEcdsa : ECDsa
    {
        public bool IsDisposed { get; private set; }

        public override void ImportPkcs8PrivateKey(ReadOnlySpan<byte> source, out int bytesRead) =>
            throw new CryptographicException("The import failed.");

        public override byte[] SignHash(byte[] hash) => throw new NotSupportedException();

        public override bool VerifyHash(byte[] hash, byte[] signature) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
