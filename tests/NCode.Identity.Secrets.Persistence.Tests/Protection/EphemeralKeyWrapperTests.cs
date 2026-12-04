// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using NCode.Buffers;
using NCode.Identity.Secrets.KeyWrapping;

namespace NCode.Identity.Secrets.Persistence.Protection;

public class EphemeralKeyWrapperTests
{
    private static byte[] CreateKey() =>
        RandomNumberGenerator.GetBytes(SecretProtectionFormat.MasterKeySizeBytes);

    private static byte[] CreateContext() => "root-context"u8.ToArray();

    #region GetConfigurationFailures Tests

    [Fact]
    public void GetConfigurationFailures_ReturnsNone()
    {
        using var provider = new EphemeralKeyWrapper();

        var failures = provider.GetConfigurationFailures();

        Assert.Empty(failures);
    }

    #endregion

    #region WrapAsync and UnwrapAsync Tests

    [Fact]
    public async Task WrapThenUnwrap_RoundTrips()
    {
        using var provider = new EphemeralKeyWrapper();
        var key = CreateKey();
        var context = CreateContext();
        var destination = new ArrayBufferWriter<byte>();

        var wrappedKey = await provider.WrapAsync(key, context, CancellationToken.None);
        await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None);

        Assert.Equal(key.Length, destination.WrittenCount);
        Assert.Equal(key, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task Unwrap_WritesExactlyTheKey()
    {
        using var provider = new EphemeralKeyWrapper();
        var key = CreateKey();
        var context = CreateContext();
        var destination = new ArrayBufferWriter<byte>();
        var wrappedKey = await provider.WrapAsync(key, context, CancellationToken.None);

        await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None);

        Assert.Equal(key.Length, destination.WrittenCount);
        Assert.Equal(key, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task Unwrap_DifferentContext_Throws()
    {
        using var provider = new EphemeralKeyWrapper();
        var wrappedKey = await provider.WrapAsync(
            CreateKey(),
            CreateContext(),
            CancellationToken.None
        );
        var otherContext = "other-context"u8.ToArray();
        var destination = new ArrayBufferWriter<byte>();

        await Assert.ThrowsAnyAsync<CryptographicException>(async () =>
            await provider.UnwrapAsync(
                wrappedKey,
                otherContext,
                destination,
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task Unwrap_OtherInstance_Throws()
    {
        using var provider = new EphemeralKeyWrapper();
        using var otherProvider = new EphemeralKeyWrapper();
        var context = CreateContext();
        var wrappedKey = await provider.WrapAsync(CreateKey(), context, CancellationToken.None);
        var destination = new ArrayBufferWriter<byte>();

        var exception = await Assert.ThrowsAsync<CryptographicException>(async () =>
            await otherProvider.UnwrapAsync(
                wrappedKey,
                context,
                destination,
                CancellationToken.None
            )
        );

        Assert.Contains("another process", exception.Message);
    }

    [Fact]
    public async Task Wrap_SetsProviderNameAndFingerprint()
    {
        using var provider = new EphemeralKeyWrapper();

        var wrappedKey = await provider.WrapAsync(
            CreateKey(),
            CreateContext(),
            CancellationToken.None
        );

        Assert.Equal(KeyWrapperNames.Ephemeral, provider.Name);
        Assert.Equal(KeyWrapperNames.Ephemeral, wrappedKey.WrapperName);
        Assert.Equal(AesGcmKeyWrap.FingerprintLength, wrappedKey.KeyId.Length);
        Assert.Equal(
            SHA256.HashSizeInBytes,
            BinaryTextEncoding
                .DecodeToArray(wrappedKey.KeyId, BinaryTextFormat.Base64UrlStrict)
                .Length
        );
    }

    [Fact]
    public async Task Wrap_CiphertextLength_EqualsGetWrappedLength()
    {
        using var provider = new EphemeralKeyWrapper();
        var key = CreateKey();

        var wrappedKey = await provider.WrapAsync(key, CreateContext(), CancellationToken.None);

        Assert.Equal(AesGcmKeyWrap.GetWrappedLength(key.Length), wrappedKey.Ciphertext.Length);
    }

    [Fact]
    public async Task Unwrap_TamperedCiphertext_ThrowsAndZeroesDestination()
    {
        using var provider = new EphemeralKeyWrapper();
        var context = CreateContext();
        var wrappedKey = await provider.WrapAsync(CreateKey(), context, CancellationToken.None);
        var destination = new ArrayBufferWriter<byte>();

        var bytes = BinaryTextEncoding.DecodeToArray(
            wrappedKey.Ciphertext,
            BinaryTextFormat.Base64UrlStrict
        );
        bytes[SecretProtectionFormat.NonceSizeBytes] ^= 0x01;
        var tamperedKey = new WrappedKey
        {
            WrapperName = wrappedKey.WrapperName,
            KeyId = wrappedKey.KeyId,
            Ciphertext = BinaryTextEncoding.EncodeToString(bytes, BinaryTextFormat.Base64UrlStrict),
        };

        await Assert.ThrowsAnyAsync<CryptographicException>(async () =>
            await provider.UnwrapAsync(tamperedKey, context, destination, CancellationToken.None)
        );

        Assert.Equal(0, destination.WrittenCount);
        var spare = destination.GetSpan(SecretProtectionFormat.MasterKeySizeBytes)[
            ..SecretProtectionFormat.MasterKeySizeBytes
        ];
        Assert.All(spare.ToArray(), x => Assert.Equal(0, x));
    }

    [Theory]
    [InlineData("")]
    [InlineData("AAAAA")]
    [InlineData("AAAA")]
    public async Task Unwrap_MalformedCiphertext_Throws(string ciphertext)
    {
        using var provider = new EphemeralKeyWrapper();
        var context = CreateContext();
        var wrappedKey = await provider.WrapAsync(CreateKey(), context, CancellationToken.None);
        var malformedKey = new WrappedKey
        {
            WrapperName = wrappedKey.WrapperName,
            KeyId = wrappedKey.KeyId,
            Ciphertext = ciphertext,
        };
        var destination = new ArrayBufferWriter<byte>();

        await Assert.ThrowsAnyAsync<CryptographicException>(async () =>
            await provider.UnwrapAsync(malformedKey, context, destination, CancellationToken.None)
        );
    }

    [Fact]
    public async Task Unwrap_IllegalCharacters_Throws()
    {
        using var provider = new EphemeralKeyWrapper();
        var context = CreateContext();
        var wrappedKey = await provider.WrapAsync(CreateKey(), context, CancellationToken.None);
        var malformedKey = new WrappedKey
        {
            WrapperName = wrappedKey.WrapperName,
            KeyId = wrappedKey.KeyId,
            Ciphertext = new string('!', wrappedKey.Ciphertext.Length),
        };
        var destination = new ArrayBufferWriter<byte>();

        await Assert.ThrowsAnyAsync<CryptographicException>(async () =>
            await provider.UnwrapAsync(malformedKey, context, destination, CancellationToken.None)
        );
    }

    #endregion
}
