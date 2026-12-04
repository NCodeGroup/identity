// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using NCode.Buffers;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Identity.Secrets.Persistence.Options;

namespace NCode.Identity.Secrets.Persistence.Protection;

public class LocalKeyWrapperTests : IDisposable
{
    private string TempDirectory { get; } =
        Path.Combine(Path.GetTempPath(), $"{nameof(LocalKeyWrapperTests)}-{Guid.NewGuid():N}");

    public LocalKeyWrapperTests()
    {
        Directory.CreateDirectory(TempDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(TempDirectory))
        {
            Directory.Delete(TempDirectory, recursive: true);
        }
    }

    private static byte[] CreateKey() =>
        RandomNumberGenerator.GetBytes(SecretProtectionFormat.MasterKeySizeBytes);

    private static byte[] CreateContext() => "root-context"u8.ToArray();

    private static LocalKeyWrapper CreateProvider(LocalKeyWrapperOptions options) =>
        new(Microsoft.Extensions.Options.Options.Create(options));

    private string WriteKeyFile(string content)
    {
        var path = Path.Combine(TempDirectory, $"{Guid.NewGuid():N}.key");
        File.WriteAllText(path, content, SecureEncoding.UTF8);
        return path;
    }

    #region GetConfigurationFailures Tests

    [Fact]
    public void GetConfigurationFailures_ReturnsNone()
    {
        using var provider = CreateProvider(new LocalKeyWrapperOptions());

        var failures = provider.GetConfigurationFailures();

        Assert.Empty(failures);
    }

    #endregion

    #region WrapAsync and UnwrapAsync Tests

    [Fact]
    public async Task WrapThenUnwrap_InlineKey_RoundTrips()
    {
        using var provider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(
                    CreateKey(),
                    BinaryTextFormat.Base64UrlStrict
                ),
            }
        );
        var key = CreateKey();
        var context = CreateContext();
        var destination = new ArrayBufferWriter<byte>();

        var wrappedKey = await provider.WrapAsync(key, context, CancellationToken.None);
        await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None);

        Assert.Equal(KeyWrapperNames.Local, wrappedKey.WrapperName);
        Assert.Equal(key.Length, destination.WrittenCount);
        Assert.Equal(key, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task Wrap_InlineKey_StoresNonceCiphertextTagUnderFingerprint()
    {
        var rootKey = CreateKey();
        using var provider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(rootKey, BinaryTextFormat.Base64UrlStrict),
            }
        );
        var key = CreateKey();
        var context = CreateContext();

        var wrappedKey = await provider.WrapAsync(key, context, CancellationToken.None);

        Assert.Equal(
            BinaryTextEncoding.EncodeToString(
                SHA256.HashData(rootKey),
                BinaryTextFormat.Base64UrlStrict
            ),
            wrappedKey.KeyId
        );
        var wrapped = BinaryTextEncoding.DecodeToArray(
            wrappedKey.Ciphertext,
            BinaryTextFormat.Base64UrlStrict
        );
        Assert.Equal(12 + key.Length + 16, wrapped.Length);
        var nonce = wrapped[..12];
        var ciphertext = wrapped[12..^16];
        var tag = wrapped[^16..];
        var plaintext = new byte[key.Length];
        using var aes = new AesGcm(rootKey, 16);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, context);
        Assert.Equal(key, plaintext);
    }

    [Fact]
    public async Task WrapThenUnwrap_KeyPath_RoundTrips()
    {
        var path = WriteKeyFile(
            BinaryTextEncoding.EncodeToString(CreateKey(), BinaryTextFormat.Base64UrlStrict)
                + Environment.NewLine
        );
        using var provider = CreateProvider(new LocalKeyWrapperOptions { KeyPath = path });
        var key = CreateKey();
        var context = CreateContext();
        var destination = new ArrayBufferWriter<byte>();

        var wrappedKey = await provider.WrapAsync(key, context, CancellationToken.None);
        await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None);

        Assert.Equal(key.Length, destination.WrittenCount);
        Assert.Equal(key, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task WrapThenUnwrap_KeyFileWithTrailingNewline_RoundTrips()
    {
        var path = WriteKeyFile(
            BinaryTextEncoding.EncodeToString(CreateKey(), BinaryTextFormat.Base64UrlStrict)
                + "\r\n"
        );
        using var provider = CreateProvider(new LocalKeyWrapperOptions { KeyPath = path });
        var key = CreateKey();
        var context = CreateContext();
        var destination = new ArrayBufferWriter<byte>();

        var wrappedKey = await provider.WrapAsync(key, context, CancellationToken.None);
        await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None);

        Assert.Equal(key.Length, destination.WrittenCount);
        Assert.Equal(key, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task WrapThenUnwrap_KeyFileWithUtf8Bom_RoundTrips()
    {
        var path = Path.Combine(TempDirectory, $"{Guid.NewGuid():N}.key");
        File.WriteAllText(
            path,
            BinaryTextEncoding.EncodeToString(CreateKey(), BinaryTextFormat.Base64UrlStrict)
                + Environment.NewLine,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true)
        );
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(path)[..3]);
        using var provider = CreateProvider(new LocalKeyWrapperOptions { KeyPath = path });
        var key = CreateKey();
        var context = CreateContext();
        var destination = new ArrayBufferWriter<byte>();

        var wrappedKey = await provider.WrapAsync(key, context, CancellationToken.None);
        await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None);

        Assert.Equal(key.Length, destination.WrittenCount);
        Assert.Equal(key, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task Wrap_CiphertextLength_EqualsGetWrappedLength()
    {
        using var provider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(
                    CreateKey(),
                    BinaryTextFormat.Base64UrlStrict
                ),
            }
        );
        var key = CreateKey();

        var wrappedKey = await provider.WrapAsync(key, CreateContext(), CancellationToken.None);

        Assert.Equal(AesGcmKeyWrap.FingerprintLength, wrappedKey.KeyId.Length);
        Assert.Equal(AesGcmKeyWrap.GetWrappedLength(key.Length), wrappedKey.Ciphertext.Length);
    }

    [Fact]
    public async Task Unwrap_WrappedByPreviousKey_RoundTrips()
    {
        var previousRootKey = CreateKey();
        var key = CreateKey();
        var context = CreateContext();
        using var previousProvider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(
                    previousRootKey,
                    BinaryTextFormat.Base64UrlStrict
                ),
            }
        );
        var wrappedKey = await previousProvider.WrapAsync(key, context, CancellationToken.None);
        var previousPath = WriteKeyFile(
            BinaryTextEncoding.EncodeToString(previousRootKey, BinaryTextFormat.Base64UrlStrict)
        );
        using var provider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(
                    CreateKey(),
                    BinaryTextFormat.Base64UrlStrict
                ),
                PreviousKeyPaths = [previousPath],
            }
        );
        var destination = new ArrayBufferWriter<byte>();

        await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None);

        Assert.Equal(key.Length, destination.WrittenCount);
        Assert.Equal(key, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task Unwrap_UnknownFingerprint_Throws()
    {
        var context = CreateContext();
        using var previousProvider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(
                    CreateKey(),
                    BinaryTextFormat.Base64UrlStrict
                ),
            }
        );
        var wrappedKey = await previousProvider.WrapAsync(
            CreateKey(),
            context,
            CancellationToken.None
        );
        using var provider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(
                    CreateKey(),
                    BinaryTextFormat.Base64UrlStrict
                ),
            }
        );
        var destination = new ArrayBufferWriter<byte>();

        var exception = await Assert.ThrowsAsync<CryptographicException>(async () =>
            await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None)
        );

        Assert.Contains(nameof(LocalKeyWrapperOptions.PreviousKeyPaths), exception.Message);
    }

    #endregion

    #region WrapAsync Tests

    [Fact]
    public async Task Wrap_NotConfigured_Throws()
    {
        using var provider = CreateProvider(new LocalKeyWrapperOptions());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await provider.WrapAsync(CreateKey(), CreateContext(), CancellationToken.None)
        );

        Assert.Contains(LocalKeyWrapperOptions.DefaultSectionName, exception.Message);
    }

    [Fact]
    public async Task Wrap_BothKeyAndKeyPath_Throws()
    {
        var path = WriteKeyFile(
            BinaryTextEncoding.EncodeToString(CreateKey(), BinaryTextFormat.Base64UrlStrict)
        );
        using var provider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(
                    CreateKey(),
                    BinaryTextFormat.Base64UrlStrict
                ),
                KeyPath = path,
            }
        );

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await provider.WrapAsync(CreateKey(), CreateContext(), CancellationToken.None)
        );

        Assert.Contains(LocalKeyWrapperOptions.DefaultSectionName, exception.Message);
    }

    [Fact]
    public async Task Wrap_KeyOfWrongLength_Throws()
    {
        using var provider = CreateProvider(
            new LocalKeyWrapperOptions
            {
                Key = BinaryTextEncoding.EncodeToString(
                    RandomNumberGenerator.GetBytes(16),
                    BinaryTextFormat.Base64UrlStrict
                ),
            }
        );

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await provider.WrapAsync(CreateKey(), CreateContext(), CancellationToken.None)
        );

        Assert.Contains(LocalKeyWrapperOptions.DefaultSectionName, exception.Message);
    }

    [Fact]
    public async Task Wrap_KeyNotBase64Url_Throws()
    {
        using var provider = CreateProvider(new LocalKeyWrapperOptions { Key = "not base64url!" });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await provider.WrapAsync(CreateKey(), CreateContext(), CancellationToken.None)
        );

        Assert.Contains(LocalKeyWrapperOptions.DefaultSectionName, exception.Message);
    }

    [Fact]
    public async Task Wrap_KeyFileTooLarge_Throws()
    {
        var path = WriteKeyFile(new string('A', 1025));
        using var provider = CreateProvider(new LocalKeyWrapperOptions { KeyPath = path });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await provider.WrapAsync(CreateKey(), CreateContext(), CancellationToken.None)
        );

        Assert.Contains(LocalKeyWrapperOptions.DefaultSectionName, exception.Message);
        Assert.Contains(path, exception.Message);
    }

    [Fact]
    public async Task Wrap_KeyFileUtf16_Throws()
    {
        var path = Path.Combine(TempDirectory, $"{Guid.NewGuid():N}.key");
        File.WriteAllText(
            path,
            BinaryTextEncoding.EncodeToString(CreateKey(), BinaryTextFormat.Base64UrlStrict),
            new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true)
        );
        using var provider = CreateProvider(new LocalKeyWrapperOptions { KeyPath = path });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await provider.WrapAsync(CreateKey(), CreateContext(), CancellationToken.None)
        );

        Assert.Contains(LocalKeyWrapperOptions.DefaultSectionName, exception.Message);
        Assert.Contains(path, exception.Message);
        Assert.Contains("UTF-8", exception.Message);
    }

    [Fact]
    public async Task Wrap_KeyPathOfMissingFile_Throws()
    {
        var path = Path.Combine(TempDirectory, "missing.key");
        using var provider = CreateProvider(new LocalKeyWrapperOptions { KeyPath = path });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await provider.WrapAsync(CreateKey(), CreateContext(), CancellationToken.None)
        );

        Assert.Contains(LocalKeyWrapperOptions.DefaultSectionName, exception.Message);
        Assert.Contains(path, exception.Message);
    }

    #endregion
}
