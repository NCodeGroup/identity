// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using Moq;
using NCode.Buffers;
using NCode.Identity.Secrets.AwsKms.Facades;
using NCode.Identity.Secrets.AwsKms.Options;
using NCode.Identity.Secrets.KeyWrapping;
using Xunit;

namespace NCode.Identity.Secrets.AwsKms.Tests;

public class AwsKmsKeyWrapperTests : BaseTests
{
    private const string KeyArn =
        "arn:aws:kms:us-west-2:111122223333:key/1234abcd-12ab-34cd-56ef-1234567890ab";

    private const string AliasArn = "arn:aws:kms:us-west-2:111122223333:alias/ncode-identity-root";

    private const string AliasOtherRegion =
        "arn:aws:kms:eu-central-1:111122223333:alias/tenant-root";

    private const string OtherRegionKeyArn =
        "arn:aws:kms:eu-central-1:111122223333:key/abcd1234-34cd-12ab-56ef-0987654321ba";

    private const string ExpectedContextKey = "ncode-identity:root-context";

    private const string RoleArn = "arn:aws:iam::444455556666:role/ncode-identity-tenant-root";

    private static KeyAccess Access { get; } = new(RoleArn, "tenant:acme");

    private Mock<IAwsKmsKeyAccessClientFactory> ClientFactory { get; }

    private Mock<IAmazonKeyManagementService> Client { get; }

    private CapturedRequest? EncryptCall { get; set; }

    private CapturedRequest? DecryptCall { get; set; }

    public AwsKmsKeyWrapperTests()
    {
        ClientFactory = CreateStrictMock<IAwsKmsKeyAccessClientFactory>();
        Client = CreateStrictMock<IAmazonKeyManagementService>();
    }

    // The provider disposes the streams it sends once the call returns, so the test keeps a copy of what was sent.
    private sealed record CapturedRequest(
        string? KeyId,
        byte[] Data,
        EncryptionAlgorithmSpec? Algorithm,
        Dictionary<string, string> EncryptionContext
    );

    private AwsKmsKeyWrapper CreateProvider(string? keyArn, params string[] allowedRegions) =>
        new(
            ClientFactory.Object,
            Microsoft.Extensions.Options.Options.Create(
                new AwsKmsKeyWrapperOptions
                {
                    KeyArn = keyArn,
                    AllowedRegions = [.. allowedRegions],
                }
            )
        );

    // The provider zeroes an exposed buffer once it has copied it, so the stream is created over a copy.
    private static MemoryStream CreateStream(byte[] bytes, bool bufferIsVisible)
    {
        var copy = bytes.ToArray();
        return new MemoryStream(
            copy,
            0,
            copy.Length,
            writable: false,
            publiclyVisible: bufferIsVisible
        );
    }

    private static WrappedKey CreateWrappedKey(string keyId, byte[] ciphertext) =>
        new()
        {
            WrapperName = KeyWrapperNames.AwsKms,
            KeyId = keyId,
            Ciphertext = BinaryTextEncoding.EncodeToString(
                ciphertext,
                BinaryTextFormat.Base64UrlStrict
            ),
        };

    // The factory runs the operation of the provider with the client mock, as it runs it with a client of the region.
    private void SetupEncryptClient(string region, KeyAccess? access = null) =>
        ClientFactory
            .Setup(x =>
                x.ExecuteAsync(
                    region,
                    access,
                    It.IsAny<
                        Func<
                            IAmazonKeyManagementService,
                            CancellationToken,
                            ValueTask<EncryptResponse>
                        >
                    >(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    string _,
                    KeyAccess? _,
                    Func<
                        IAmazonKeyManagementService,
                        CancellationToken,
                        ValueTask<EncryptResponse>
                    > operation,
                    CancellationToken token
                ) => operation(Client.Object, token)
            )
            .Verifiable();

    private void SetupDecryptClient(string region, KeyAccess? access = null) =>
        ClientFactory
            .Setup(x =>
                x.ExecuteAsync(
                    region,
                    access,
                    It.IsAny<
                        Func<
                            IAmazonKeyManagementService,
                            CancellationToken,
                            ValueTask<DecryptResponse>
                        >
                    >(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    string _,
                    KeyAccess? _,
                    Func<
                        IAmazonKeyManagementService,
                        CancellationToken,
                        ValueTask<DecryptResponse>
                    > operation,
                    CancellationToken token
                ) => operation(Client.Object, token)
            )
            .Verifiable();

    private void SetupEncrypt(EncryptResponse response, CancellationToken cancellationToken) =>
        Client
            .Setup(x => x.EncryptAsync(It.IsAny<EncryptRequest>(), cancellationToken))
            .Callback<EncryptRequest, CancellationToken>(
                (request, _) =>
                    EncryptCall = new CapturedRequest(
                        request.KeyId,
                        request.Plaintext.ToArray(),
                        request.EncryptionAlgorithm,
                        new Dictionary<string, string>(request.EncryptionContext)
                    )
            )
            .ReturnsAsync(response)
            .Verifiable();

    private void SetupDecrypt(DecryptResponse response, CancellationToken cancellationToken) =>
        Client
            .Setup(x => x.DecryptAsync(It.IsAny<DecryptRequest>(), cancellationToken))
            .Callback<DecryptRequest, CancellationToken>(
                (request, _) =>
                    DecryptCall = new CapturedRequest(
                        request.KeyId,
                        request.CiphertextBlob.ToArray(),
                        request.EncryptionAlgorithm,
                        new Dictionary<string, string>(request.EncryptionContext)
                    )
            )
            .ReturnsAsync(response)
            .Verifiable();

    private void SetupDecryptThrows(Exception exception) =>
        Client
            .Setup(x => x.DecryptAsync(It.IsAny<DecryptRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception)
            .Verifiable();

    private void SetupEncryptThrows(Exception exception) =>
        Client
            .Setup(x => x.EncryptAsync(It.IsAny<EncryptRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception)
            .Verifiable();

    #region WrapAsync Tests

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WrapAsync_SendsKeyArnPlaintextAndEncryptionContext(
        bool ciphertextBufferIsVisible
    )
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        using var cancellationSource = new CancellationTokenSource();
        SetupEncryptClient("us-west-2");
        SetupEncrypt(
            new EncryptResponse
            {
                KeyId = KeyArn,
                CiphertextBlob = CreateStream(ciphertext, ciphertextBufferIsVisible),
            },
            cancellationSource.Token
        );
        var provider = CreateProvider(KeyArn);

        var wrappedKey = await provider.WrapAsync(key, context, cancellationSource.Token);

        var request = Assert.IsType<CapturedRequest>(EncryptCall);
        Assert.Equal(KeyArn, request.KeyId);
        Assert.Equal(key, request.Data);
        Assert.Equal(EncryptionAlgorithmSpec.SYMMETRIC_DEFAULT, request.Algorithm);
        var contextEntry = Assert.Single(request.EncryptionContext);
        Assert.Equal(ExpectedContextKey, contextEntry.Key);
        Assert.Equal(
            BinaryTextEncoding.EncodeToString(context, BinaryTextFormat.Base64UrlStrict),
            contextEntry.Value
        );
        Assert.Equal(KeyWrapperNames.AwsKms, wrappedKey.WrapperName);
        Assert.Equal(KeyArn, wrappedKey.KeyId);
        Assert.Equal(
            BinaryTextEncoding.EncodeToString(ciphertext, BinaryTextFormat.Base64UrlStrict),
            wrappedKey.Ciphertext
        );
    }

    [Fact]
    public async Task WrapAsync_AliasConfigured_ReturnsResponseKeyArn()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        SetupEncryptClient("us-west-2");
        SetupEncrypt(
            new EncryptResponse
            {
                KeyId = KeyArn,
                CiphertextBlob = CreateStream(ciphertext, bufferIsVisible: true),
            },
            CancellationToken.None
        );
        var provider = CreateProvider(AliasArn);

        var wrappedKey = await provider.WrapAsync(key, context, CancellationToken.None);

        var request = Assert.IsType<CapturedRequest>(EncryptCall);
        Assert.Equal(AliasArn, request.KeyId);
        Assert.Equal(KeyArn, wrappedKey.KeyId);
    }

    [Fact]
    public async Task WrapAsync_KeyArnUnset_Throws()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var provider = CreateProvider(keyArn: null);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.WrapAsync(key, context, CancellationToken.None).AsTask()
        );
    }

    [Fact]
    public async Task WrapAsync_ReferencedKey_SendsReferenceToTheClientOfItsRegion()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        SetupEncryptClient("eu-central-1");
        SetupEncrypt(
            new EncryptResponse
            {
                KeyId = OtherRegionKeyArn,
                CiphertextBlob = CreateStream(ciphertext, bufferIsVisible: true),
            },
            CancellationToken.None
        );
        var provider = CreateProvider(KeyArn);

        var wrappedKey = await provider.WrapAsync(
            new ReferencedKey(AliasOtherRegion, null),
            key,
            context,
            CancellationToken.None
        );

        var request = Assert.IsType<CapturedRequest>(EncryptCall);
        Assert.Equal(AliasOtherRegion, request.KeyId);
        Assert.Equal(key, request.Data);
        var contextEntry = Assert.Single(request.EncryptionContext);
        Assert.Equal(ExpectedContextKey, contextEntry.Key);
        Assert.Equal(
            BinaryTextEncoding.EncodeToString(context, BinaryTextFormat.Base64UrlStrict),
            contextEntry.Value
        );
        Assert.Equal(KeyWrapperNames.AwsKms, wrappedKey.WrapperName);
        Assert.Equal(OtherRegionKeyArn, wrappedKey.KeyId);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyInvalid_ThrowsWithoutCallingTheClient()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var provider = CreateProvider(KeyArn);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            provider
                .WrapAsync(
                    new ReferencedKey("not-an-arn", null),
                    key,
                    context,
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Equal("referencedKey", exception.ParamName);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyOutsideTheAllowedRegions_ThrowsWithoutCallingTheClient()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var provider = CreateProvider(KeyArn, "us-west-2");

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            provider
                .WrapAsync(
                    new ReferencedKey(AliasOtherRegion, null),
                    key,
                    context,
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Equal("referencedKey", exception.ParamName);
        Assert.Contains("allowed AWS regions", exception.Message);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyWithAccess_RunsTheCallThroughTheAccess()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        SetupEncryptClient("eu-central-1", Access);
        SetupEncrypt(
            new EncryptResponse
            {
                KeyId = OtherRegionKeyArn,
                CiphertextBlob = CreateStream(ciphertext, bufferIsVisible: true),
            },
            CancellationToken.None
        );
        var provider = CreateProvider(keyArn: null);

        var wrappedKey = await provider.WrapAsync(
            new ReferencedKey(AliasOtherRegion, Access),
            key,
            context,
            CancellationToken.None
        );

        var request = Assert.IsType<CapturedRequest>(EncryptCall);
        Assert.Equal(AliasOtherRegion, request.KeyId);
        Assert.Equal(OtherRegionKeyArn, wrappedKey.KeyId);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyWithoutAccess_RunsTheCallWithoutAccess()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        SetupEncryptClient("eu-central-1", access: null);
        SetupEncrypt(
            new EncryptResponse
            {
                KeyId = OtherRegionKeyArn,
                CiphertextBlob = CreateStream(ciphertext, bufferIsVisible: true),
            },
            CancellationToken.None
        );
        var provider = CreateProvider(keyArn: null);

        var wrappedKey = await provider.WrapAsync(
            new ReferencedKey(AliasOtherRegion, Access: null),
            key,
            context,
            CancellationToken.None
        );

        Assert.Equal(OtherRegionKeyArn, wrappedKey.KeyId);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyWithInvalidReference_Throws()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var provider = CreateProvider(KeyArn);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            provider
                .WrapAsync(
                    new ReferencedKey("not-an-arn", Access),
                    key,
                    context,
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Equal("referencedKey", exception.ParamName);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyWithInvalidRoleArn_Throws()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var provider = CreateProvider(KeyArn);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            provider
                .WrapAsync(
                    new ReferencedKey(AliasOtherRegion, new KeyAccess("not-a-role", "tenant:acme")),
                    key,
                    context,
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Equal("referencedKey", exception.ParamName);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyWithAccessFails_Propagates()
    {
        var failure = new InvalidOperationException("The role cannot be assumed.");
        SetupEncryptClient("eu-central-1", Access);
        SetupEncryptThrows(failure);
        var provider = CreateProvider(keyArn: null);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider
                .WrapAsync(
                    new ReferencedKey(AliasOtherRegion, Access),
                    RandomNumberGenerator.GetBytes(32),
                    "root-context"u8.ToArray(),
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Same(failure, exception);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyWithoutAccessFails_Propagates()
    {
        var failure = new InvalidOperationException("The service is unavailable.");
        SetupEncryptClient("eu-central-1", access: null);
        SetupEncryptThrows(failure);
        var provider = CreateProvider(keyArn: null);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider
                .WrapAsync(
                    new ReferencedKey(AliasOtherRegion, Access: null),
                    RandomNumberGenerator.GetBytes(32),
                    "root-context"u8.ToArray(),
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Same(failure, exception);
    }

    [Fact]
    public async Task WrapAsync_ReferencedKeyWithAccessIsCanceled_Propagates()
    {
        var failure = new OperationCanceledException();
        SetupEncryptClient("eu-central-1", Access);
        SetupEncryptThrows(failure);
        var provider = CreateProvider(keyArn: null);

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            provider
                .WrapAsync(
                    new ReferencedKey(AliasOtherRegion, Access),
                    RandomNumberGenerator.GetBytes(32),
                    "root-context"u8.ToArray(),
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Same(failure, exception);
    }

    #endregion

    #region UnwrapAsync Tests

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnwrapAsync_SendsRecordedKeyArnAndEncryptionContext_WritesPlaintextToDestination(
        bool plaintextBufferIsVisible
    )
    {
        var plaintext = RandomNumberGenerator.GetBytes(32);
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        var context = "root-context"u8.ToArray();
        var wrappedKey = CreateWrappedKey(OtherRegionKeyArn, ciphertext);
        var destination = new ArrayBufferWriter<byte>();
        using var cancellationSource = new CancellationTokenSource();
        SetupDecryptClient("eu-central-1");
        SetupDecrypt(
            new DecryptResponse { Plaintext = CreateStream(plaintext, plaintextBufferIsVisible) },
            cancellationSource.Token
        );
        var provider = CreateProvider(KeyArn);

        await provider.UnwrapAsync(wrappedKey, context, destination, cancellationSource.Token);

        var request = Assert.IsType<CapturedRequest>(DecryptCall);
        Assert.Equal(OtherRegionKeyArn, request.KeyId);
        Assert.Equal(ciphertext, request.Data);
        Assert.Equal(EncryptionAlgorithmSpec.SYMMETRIC_DEFAULT, request.Algorithm);
        var contextEntry = Assert.Single(request.EncryptionContext);
        Assert.Equal(ExpectedContextKey, contextEntry.Key);
        Assert.Equal(
            BinaryTextEncoding.EncodeToString(context, BinaryTextFormat.Base64UrlStrict),
            contextEntry.Value
        );
        Assert.Equal(plaintext.Length, destination.WrittenCount);
        Assert.Equal(plaintext, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task UnwrapAsync_KeyWrappedUnderReference_UnwrapsThroughItsKeyId()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var context = "root-context"u8.ToArray();
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        SetupEncryptClient("eu-central-1");
        SetupEncrypt(
            new EncryptResponse
            {
                KeyId = OtherRegionKeyArn,
                CiphertextBlob = CreateStream(ciphertext, bufferIsVisible: true),
            },
            CancellationToken.None
        );
        SetupDecryptClient("eu-central-1");
        SetupDecrypt(
            new DecryptResponse { Plaintext = CreateStream(key, bufferIsVisible: false) },
            CancellationToken.None
        );
        var provider = CreateProvider(keyArn: null);
        var wrappedKey = await provider.WrapAsync(
            new ReferencedKey(OtherRegionKeyArn, null),
            key,
            context,
            CancellationToken.None
        );
        var destination = new ArrayBufferWriter<byte>();

        await provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None);

        var request = Assert.IsType<CapturedRequest>(DecryptCall);
        Assert.Equal(OtherRegionKeyArn, request.KeyId);
        Assert.Equal(key, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task UnwrapAsync_InvalidCiphertext_ThrowsCryptographicException()
    {
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        var context = "root-context"u8.ToArray();
        var wrappedKey = CreateWrappedKey(KeyArn, ciphertext);
        var destination = new ArrayBufferWriter<byte>();
        var kmsException = new InvalidCiphertextException("The ciphertext is invalid.");
        SetupDecryptClient("us-west-2");
        SetupDecryptThrows(kmsException);
        var provider = CreateProvider(KeyArn);

        var exception = await Assert.ThrowsAsync<CryptographicException>(() =>
            provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None).AsTask()
        );

        Assert.Same(kmsException, exception.InnerException);
    }

    [Fact]
    public async Task UnwrapAsync_IncorrectKey_ThrowsCryptographicException()
    {
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        var context = "root-context"u8.ToArray();
        var wrappedKey = CreateWrappedKey(KeyArn, ciphertext);
        var destination = new ArrayBufferWriter<byte>();
        var kmsException = new IncorrectKeyException("The key does not match the ciphertext.");
        SetupDecryptClient("us-west-2");
        SetupDecryptThrows(kmsException);
        var provider = CreateProvider(KeyArn);

        var exception = await Assert.ThrowsAsync<CryptographicException>(() =>
            provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None).AsTask()
        );

        Assert.Same(kmsException, exception.InnerException);
    }

    [Fact]
    public async Task UnwrapAsync_KmsInternalError_Propagates()
    {
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        var context = "root-context"u8.ToArray();
        var wrappedKey = CreateWrappedKey(KeyArn, ciphertext);
        var destination = new ArrayBufferWriter<byte>();
        var kmsException = new KMSInternalException("The service failed.");
        SetupDecryptClient("us-west-2");
        SetupDecryptThrows(kmsException);
        var provider = CreateProvider(KeyArn);

        var exception = await Assert.ThrowsAsync<KMSInternalException>(() =>
            provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None).AsTask()
        );

        Assert.Same(kmsException, exception);
    }

    [Fact]
    public async Task UnwrapAsync_MalformedKeyArn_ThrowsCryptographicException()
    {
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        var context = "root-context"u8.ToArray();
        var wrappedKey = CreateWrappedKey("not-an-arn", ciphertext);
        var destination = new ArrayBufferWriter<byte>();
        var provider = CreateProvider(KeyArn);

        await Assert.ThrowsAsync<CryptographicException>(() =>
            provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None).AsTask()
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("AAAAA")]
    [InlineData("AA!A")]
    public async Task UnwrapAsync_MalformedCiphertext_ThrowsCryptographicException(
        string ciphertext
    )
    {
        var context = "root-context"u8.ToArray();
        var wrappedKey = new WrappedKey
        {
            WrapperName = KeyWrapperNames.AwsKms,
            KeyId = KeyArn,
            Ciphertext = ciphertext,
        };
        var destination = new ArrayBufferWriter<byte>();
        var provider = CreateProvider(KeyArn);

        await Assert.ThrowsAsync<CryptographicException>(() =>
            provider.UnwrapAsync(wrappedKey, context, destination, CancellationToken.None).AsTask()
        );
    }

    [Fact]
    public async Task UnwrapAsync_WithAccess_RunsTheCallThroughTheAccess()
    {
        var plaintext = RandomNumberGenerator.GetBytes(32);
        var ciphertext = RandomNumberGenerator.GetBytes(64);
        var context = "root-context"u8.ToArray();
        var wrappedKey = CreateWrappedKey(OtherRegionKeyArn, ciphertext);
        var destination = new ArrayBufferWriter<byte>();
        SetupDecryptClient("eu-central-1", Access);
        SetupDecrypt(
            new DecryptResponse { Plaintext = CreateStream(plaintext, bufferIsVisible: false) },
            CancellationToken.None
        );
        var provider = CreateProvider(keyArn: null);

        await provider.UnwrapAsync(
            wrappedKey,
            Access,
            context,
            destination,
            CancellationToken.None
        );

        var request = Assert.IsType<CapturedRequest>(DecryptCall);
        Assert.Equal(OtherRegionKeyArn, request.KeyId);
        Assert.Equal(plaintext, destination.WrittenSpan.ToArray());
    }

    [Fact]
    public async Task UnwrapAsync_WithNullAccess_Throws()
    {
        var wrappedKey = CreateWrappedKey(OtherRegionKeyArn, RandomNumberGenerator.GetBytes(64));
        var provider = CreateProvider(keyArn: null);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            provider
                .UnwrapAsync(
                    wrappedKey,
                    null!,
                    "root-context"u8.ToArray(),
                    new ArrayBufferWriter<byte>(),
                    CancellationToken.None
                )
                .AsTask()
        );
    }

    [Fact]
    public async Task UnwrapAsync_WithAccessFails_Propagates()
    {
        var failure = new InvalidOperationException("The role cannot be assumed.");
        var wrappedKey = CreateWrappedKey(OtherRegionKeyArn, RandomNumberGenerator.GetBytes(64));
        SetupDecryptClient("eu-central-1", Access);
        SetupDecryptThrows(failure);
        var provider = CreateProvider(keyArn: null);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider
                .UnwrapAsync(
                    wrappedKey,
                    Access,
                    "root-context"u8.ToArray(),
                    new ArrayBufferWriter<byte>(),
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Same(failure, exception);
    }

    [Fact]
    public async Task UnwrapAsync_WithAccessRejectedByTheService_ThrowsCryptographicException()
    {
        var failure = new InvalidCiphertextException("The ciphertext is invalid.");
        var wrappedKey = CreateWrappedKey(OtherRegionKeyArn, RandomNumberGenerator.GetBytes(64));
        SetupDecryptClient("eu-central-1", Access);
        SetupDecryptThrows(failure);
        var provider = CreateProvider(keyArn: null);

        var exception = await Assert.ThrowsAsync<CryptographicException>(() =>
            provider
                .UnwrapAsync(
                    wrappedKey,
                    Access,
                    "root-context"u8.ToArray(),
                    new ArrayBufferWriter<byte>(),
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Same(failure, exception.InnerException);
    }

    [Fact]
    public async Task UnwrapAsync_WithoutAccessFails_Propagates()
    {
        var failure = new InvalidOperationException("The service is unavailable.");
        var wrappedKey = CreateWrappedKey(OtherRegionKeyArn, RandomNumberGenerator.GetBytes(64));
        SetupDecryptClient("eu-central-1");
        SetupDecryptThrows(failure);
        var provider = CreateProvider(keyArn: null);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider
                .UnwrapAsync(
                    wrappedKey,
                    "root-context"u8.ToArray(),
                    new ArrayBufferWriter<byte>(),
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Same(failure, exception);
    }

    [Fact]
    public async Task UnwrapAsync_WithAccessIsCanceled_Propagates()
    {
        var failure = new OperationCanceledException();
        var wrappedKey = CreateWrappedKey(OtherRegionKeyArn, RandomNumberGenerator.GetBytes(64));
        SetupDecryptClient("eu-central-1", Access);
        SetupDecryptThrows(failure);
        var provider = CreateProvider(keyArn: null);

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            provider
                .UnwrapAsync(
                    wrappedKey,
                    Access,
                    "root-context"u8.ToArray(),
                    new ArrayBufferWriter<byte>(),
                    CancellationToken.None
                )
                .AsTask()
        );

        Assert.Same(failure, exception);
    }

    #endregion

    #region TryValidateKeyReference Tests

    [Theory]
    [InlineData(KeyArn, true)]
    [InlineData(AliasArn, true)]
    [InlineData("not-an-arn", false)]
    [InlineData("", false)]
    [InlineData("arn:aws:s3:::bucket", false)]
    public void TryValidateKeyReference_Reference_ReportsSyntax(string reference, bool expected)
    {
        var provider = CreateProvider(keyArn: null);

        var valid = provider.TryValidateKeyReference(reference, out var failure);

        Assert.Equal(expected, valid);
        Assert.Equal(expected, failure is null);
        if (!expected)
            Assert.StartsWith("must be the ARN of a KMS key or alias", failure);
    }

    [Theory]
    [InlineData(KeyArn)]
    [InlineData(AliasOtherRegion)]
    public void TryValidateKeyReference_RegionListed_Valid(string reference)
    {
        var provider = CreateProvider(null, "us-west-2", "eu-central-1");

        var valid = provider.TryValidateKeyReference(reference, out var failure);

        Assert.True(valid);
        Assert.Null(failure);
    }

    [Fact]
    public void TryValidateKeyReference_RegionNotListed_FailsNamingAllowedRegions()
    {
        var provider = CreateProvider(null, "us-west-2", "us-east-1");

        var valid = provider.TryValidateKeyReference(OtherRegionKeyArn, out var failure);

        Assert.False(valid);
        Assert.NotNull(failure);
        Assert.Contains("us-west-2, us-east-1", failure);
    }

    [Fact]
    public void TryValidateKeyReference_NoAllowedRegions_AllowsAnyRegion()
    {
        var provider = CreateProvider(keyArn: null);

        var valid = provider.TryValidateKeyReference(OtherRegionKeyArn, out var failure);

        Assert.True(valid);
        Assert.Null(failure);
    }

    #endregion

    #region TryValidateAccessIdentity Tests

    [Theory]
    [InlineData(RoleArn, true)]
    [InlineData("arn:aws-us-gov:iam::444455556666:role/path/tenant-root", true)]
    [InlineData("not-a-role", false)]
    [InlineData("", false)]
    [InlineData(KeyArn, false)]
    public void TryValidateAccessIdentity_Identity_ReportsSyntax(string identity, bool expected)
    {
        var provider = CreateProvider(keyArn: null);

        var valid = provider.TryValidateAccessIdentity(identity, out var failure);

        Assert.Equal(expected, valid);
        Assert.Equal(expected, failure is null);
        if (!expected)
            Assert.StartsWith("must be the ARN of an IAM role", failure);
    }

    #endregion

    #region GetConfigurationFailures Tests

    [Theory]
    [InlineData(KeyArn)]
    [InlineData(AliasArn)]
    public void GetConfigurationFailures_WithAValidKeyArn_ReturnsNone(string keyArn)
    {
        var provider = CreateProvider(keyArn);

        var failures = provider.GetConfigurationFailures();

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-arn")]
    [InlineData("arn:aws:s3:::bucket")]
    public void GetConfigurationFailures_WithAMalformedKeyArn_ReturnsTheMessage(string? keyArn)
    {
        var provider = CreateProvider(keyArn);

        var failures = provider.GetConfigurationFailures();

        var failure = Assert.Single(failures);
        Assert.Equal(
            "SecretProtection:RootKeyProviders:AwsKms:KeyArn must be the ARN of a KMS key or alias, such as arn:aws:kms:us-west-2:111122223333:alias/ncode-identity-root.",
            failure
        );
    }

    #endregion

    #region GetReferenceConfigurationFailures Tests

    [Fact]
    public void GetReferenceConfigurationFailures_ReturnsNone()
    {
        var provider = CreateProvider(keyArn: null);

        var failures = provider.GetReferenceConfigurationFailures();

        Assert.Empty(failures);
    }

    #endregion
}
