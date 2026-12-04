// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Collections.Frozen;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Google.Api.Gax.Grpc;
using Google.Cloud.Kms.V1;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using Grpc.Core;
using Microsoft.Extensions.Options;
using NCode.Buffers;
using NCode.Identity.Secrets.GoogleCloudKms.Facades;
using NCode.Identity.Secrets.GoogleCloudKms.Options;
using NCode.Identity.Secrets.RemoteKeys;

namespace NCode.Identity.Secrets.GoogleCloudKms;

/// <summary>
/// Provides an implementation of <see cref="IRemoteKeyProvider"/> that creates signing and decryption keys in Google
/// Cloud Key Management Service, signs and decrypts with them, and destroys them, so the private half of a key never
/// leaves the service. The provider reaches the service with the credentials of the deployment.
/// </summary>
/// <remarks>
/// <para>
/// The group of a creation request names a Cloud KMS crypto key in the configured key ring, and every key the provider
/// creates for the group is a version of that crypto key. The provider creates the crypto key, a signing or decryption
/// key as the requested row says, with the algorithm of the row, the configured protection level and labels that name
/// its group and algorithm, the first time a version is created in a crypto key that does not exist. The identifier of
/// a key is the resource name of its crypto key version.
/// </para>
/// <para>
/// A version of a hardware key is generated asynchronously, so reading the public key of a version polls the version
/// until it is enabled, with a delay that doubles from 250 milliseconds to 4 seconds, for 60 seconds at most. Creating
/// a key returns the version name as soon as the service reports it, so the caller can destroy the version when a
/// later step fails.
/// </para>
/// <para>
/// Every request and response carries CRC32C checksums, so a value corrupted in transit is detected. A response that
/// fails its check fails with an <see cref="IOException"/>, because the call can be retried. Reads, signing,
/// decryption and destruction are retried by the client library with jittered back-off; a call that creates a crypto
/// key or a crypto key version is made once and never retried. A ciphertext that the service refuses fails with a
/// <see cref="CryptographicException"/>. Cloud KMS agrees no keys, so the provider holds no key agreement key. Logs and
/// messages carry identifiers only, never the signing input, a digest, a signature, a ciphertext or a content key.
/// </para>
/// </remarks>
// See ADR-1471.
internal class GoogleCloudKmsRemoteKeyProvider(
    IGoogleCloudKmsClientFactory clientFactory,
    IOptions<GoogleCloudKmsRemoteKeyProviderOptions> options,
    TimeProvider timeProvider
) : IRemoteKeyProvider
{
    /// <summary>
    /// The key of the label that carries the group of a crypto key.
    /// </summary>
    internal const string GroupLabelKey = "ncode-identity-group";

    /// <summary>
    /// The key of the label that carries the JOSE algorithm of a crypto key, in lower case.
    /// </summary>
    internal const string AlgorithmLabelKey = "ncode-identity-algorithm";

    /// <summary>
    /// The key of the label that carries the name of the deployment that created a crypto key.
    /// </summary>
    internal const string DeploymentLabelKey = "ncode-identity-deployment";

    private static TimeSpan InitialPollDelay { get; } = TimeSpan.FromMilliseconds(250);
    private static TimeSpan MaxPollDelay { get; } = TimeSpan.FromSeconds(4);
    private static TimeSpan PollTimeout { get; } = TimeSpan.FromSeconds(60);

    // The wire name of each algorithm, such as RSA_SIGN_PSS_3072_SHA256, is the original name of the enum member in
    // the protocol buffer definition.
    private static FrozenDictionary<
        string,
        CryptoKeyVersion.Types.CryptoKeyVersionAlgorithm
    > KeySpecs { get; } = CreateKeySpecs();

    private IGoogleCloudKmsClientFactory ClientFactory { get; } = clientFactory;

    private IOptions<GoogleCloudKmsRemoteKeyProviderOptions> ProviderOptions { get; } = options;

    private TimeProvider TimeProvider { get; } = timeProvider;

    /// <inheritdoc />
    public string Name => RemoteKeyProviderNames.GoogleCloudKms;

    /// <summary>
    /// Maps the wire name of a Cloud KMS algorithm to the member of the client library's enumeration.
    /// </summary>
    /// <param name="keySpec">The wire name of the algorithm, such as <c>RSA_SIGN_PSS_3072_SHA256</c>.</param>
    /// <param name="algorithm">The member that has the wire name.</param>
    /// <returns><see langword="true"/> if a member has the wire name; otherwise, <see langword="false"/>.</returns>
    internal static bool TryGetAlgorithm(
        string keySpec,
        out CryptoKeyVersion.Types.CryptoKeyVersionAlgorithm algorithm
    ) => KeySpecs.TryGetValue(keySpec, out algorithm);

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">
    /// Thrown when the configured key ring is not a Cloud KMS key ring name.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the key specification of the algorithm of <paramref name="request"/> is not a Cloud KMS algorithm.
    /// </exception>
    /// <exception cref="IOException">
    /// Thrown when the service creates a key version that does not belong to the crypto key.
    /// </exception>
    public async ValueTask<RemoteKeyCreationResult> CreateKeyAsync(
        RemoteKeyCreationRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        var keyRing = GetKeyRing();

        var row = request.Algorithm;
        if (!KeySpecs.ContainsKey(row.KeySpec))
        {
            throw new ArgumentException(
                $"The key specification '{row.KeySpec}' is not a Cloud KMS algorithm.",
                nameof(request)
            );
        }

        var cryptoKeyName = $"{keyRing}/cryptoKeys/{GetCryptoKeyId(request)}";

        var version = await CreateVersionAsync(cryptoKeyName, request, cancellationToken);

        var versionName = version.Name;
        var versionOfCryptoKey = false;
        if (GoogleCloudKmsKeyName.IsCryptoKeyVersionName(versionName))
        {
            var versionCryptoKeyName = GoogleCloudKmsKeyName.GetCryptoKeyName(versionName);
            versionOfCryptoKey = string.Equals(
                versionCryptoKeyName,
                cryptoKeyName,
                StringComparison.Ordinal
            );
        }

        if (!versionOfCryptoKey)
        {
            throw new IOException(
                $"Google Cloud KMS created '{versionName}', which is not a version of the crypto key '{cryptoKeyName}'; the response names another key."
            );
        }

        return new RemoteKeyCreationResult { KeyId = versionName };
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    /// Thrown when the key identifier of <paramref name="request"/> is not a Cloud KMS crypto key version name, or the
    /// key specification of its algorithm is not a Cloud KMS algorithm.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the service fails to generate the key version or does not enable it within 60 seconds.
    /// </exception>
    /// <exception cref="CryptographicException">
    /// Thrown when the service reports a public key of another algorithm, or a public key that is not a PEM-encoded
    /// <c>SubjectPublicKeyInfo</c>.
    /// </exception>
    /// <exception cref="IOException">
    /// Thrown when the service does not confirm the integrity of the public key.
    /// </exception>
    public async ValueTask GetPublicKeyAsync(
        RemotePublicKeyRequest request,
        IBufferWriter<byte> subjectPublicKeyInfo,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(subjectPublicKeyInfo);

        var keyId = request.KeyId;
        if (!GoogleCloudKmsKeyName.IsCryptoKeyVersionName(keyId))
        {
            throw new ArgumentException(
                "The key identifier is not the name of a Cloud KMS crypto key version.",
                nameof(request)
            );
        }

        var row = request.Algorithm;
        if (!KeySpecs.TryGetValue(row.KeySpec, out var algorithm))
        {
            throw new ArgumentException(
                $"The key specification '{row.KeySpec}' is not a Cloud KMS algorithm.",
                nameof(request)
            );
        }

        await WaitUntilEnabledAsync(keyId, cancellationToken);

        var publicKey = await ReadPublicKeyAsync(keyId, algorithm, cancellationToken);

        subjectPublicKeyInfo.Write(publicKey);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    /// Thrown when the key identifier of <paramref name="request"/> is not a Cloud KMS crypto key version name, or the
    /// algorithm of the request names a digest that Cloud KMS does not accept.
    /// </exception>
    /// <exception cref="IOException">
    /// Thrown when the service does not confirm the integrity of the request and response, or reports that another
    /// key version made the signature.
    /// </exception>
    /// <exception cref="CryptographicException">
    /// Thrown when the signature does not fit in the buffer.
    /// </exception>
    public async ValueTask<int> SignAsync(
        RemoteSignatureRequest request,
        Memory<byte> signature,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        var keyId = request.KeyId;
        if (!GoogleCloudKmsKeyName.IsCryptoKeyVersionName(keyId))
        {
            throw new ArgumentException(
                "The key identifier is not the name of a Cloud KMS crypto key version.",
                nameof(request)
            );
        }

        var data = request.Data;
        var checksum = GoogleCloudKmsChecksum.Compute(data.Span);

        // The call only reads the caller's buffer and it outlives the call, so it is wrapped without a copy.
        var signRequest = new AsymmetricSignRequest { Name = keyId };
        var isDigest = request.Algorithm.DigestAlgorithm is not null;
        if (request.Algorithm.DigestAlgorithm is { } digestAlgorithm)
        {
            var digestBytes = UnsafeByteOperations.UnsafeWrap(data);
            signRequest.Digest = CreateDigest(digestAlgorithm, digestBytes);
            signRequest.DigestCrc32C = checksum;
        }
        else
        {
            signRequest.Data = UnsafeByteOperations.UnsafeWrap(data);
            signRequest.DataCrc32C = checksum;
        }

        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Retrying,
            cancellationToken
        );

        var response = await ClientFactory.ExecuteAsync(
            access: null,
            (client, _) =>
            {
                var signTask = client.AsymmetricSignAsync(signRequest, callSettings);
                return new ValueTask<AsymmetricSignResponse>(signTask);
            },
            cancellationToken
        );

        var isRequestVerified = isDigest
            ? response.VerifiedDigestCrc32C
            : response.VerifiedDataCrc32C;

        if (
            !isRequestVerified
            || response.SignatureCrc32C != GoogleCloudKmsChecksum.Compute(response.Signature.Span)
        )
        {
            throw new IOException(
                $"Google Cloud KMS did not confirm the integrity of the sign request and response for '{keyId}'; the call can be retried."
            );
        }

        if (!string.Equals(response.Name, keyId, StringComparison.Ordinal))
        {
            throw new IOException(
                $"Google Cloud KMS key version '{keyId}' was asked to sign, but the service reports that '{response.Name}' made the signature; the call can be retried."
            );
        }

        var bytes = response.Signature.Span;
        if (bytes.Length > signature.Length)
        {
            throw new CryptographicException(
                $"The signature of Google Cloud KMS key version '{keyId}' does not fit in the buffer."
            );
        }

        bytes.CopyTo(signature.Span);
        return bytes.Length;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    /// Thrown when the key identifier of <paramref name="request"/> is not a Cloud KMS crypto key version name.
    /// </exception>
    /// <exception cref="IOException">
    /// Thrown when the service does not confirm the integrity of the request and response.
    /// </exception>
    /// <exception cref="CryptographicException">
    /// Thrown when the service refuses the ciphertext or the content key does not fit in the buffer.
    /// </exception>
    public async ValueTask<int> DecryptAsync(
        RemoteDecryptionRequest request,
        Memory<byte> plaintext,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        var keyId = request.KeyId;
        if (!GoogleCloudKmsKeyName.IsCryptoKeyVersionName(keyId))
        {
            throw new ArgumentException(
                "The key identifier is not the name of a Cloud KMS crypto key version.",
                nameof(request)
            );
        }

        var ciphertext = ByteString.CopyFrom(request.Ciphertext.Span);
        var decryptRequest = new AsymmetricDecryptRequest
        {
            Name = keyId,
            Ciphertext = ciphertext,
            CiphertextCrc32C = GoogleCloudKmsChecksum.Compute(request.Ciphertext.Span),
        };

        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Retrying,
            cancellationToken
        );

        AsymmetricDecryptResponse response;
        try
        {
            response = await ClientFactory.ExecuteAsync(
                access: null,
                (client, _) =>
                {
                    var decryptTask = client.AsymmetricDecryptAsync(decryptRequest, callSettings);
                    return new ValueTask<AsymmetricDecryptResponse>(decryptTask);
                },
                cancellationToken
            );
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.InvalidArgument)
        {
            throw new CryptographicException(
                $"Google Cloud KMS key version '{keyId}' refused the ciphertext.",
                exception
            );
        }

        if (
            !response.VerifiedCiphertextCrc32C
            || response.PlaintextCrc32C != GoogleCloudKmsChecksum.Compute(response.Plaintext.Span)
        )
        {
            throw new IOException(
                $"Google Cloud KMS did not confirm the integrity of the decryption for '{keyId}'; the call can be retried."
            );
        }

        var bytes = response.Plaintext.Span;
        if (bytes.Length > plaintext.Length)
        {
            throw new CryptographicException(
                $"The content key of Google Cloud KMS key version '{keyId}' does not fit in the buffer."
            );
        }

        bytes.CopyTo(plaintext.Span);
        return bytes.Length;
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">
    /// Always thrown, because Google Cloud KMS agrees no keys.
    /// </exception>
    public ValueTask<int> DeriveSharedSecretAsync(
        RemoteKeyAgreementRequest request,
        Memory<byte> sharedSecret,
        CancellationToken cancellationToken
    ) => throw new NotSupportedException("Google Cloud KMS agrees no keys.");

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="keyId"/> is not a Cloud KMS crypto key version name.
    /// </exception>
    public async ValueTask DestroyKeyAsync(string keyId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keyId);

        if (!GoogleCloudKmsKeyName.IsCryptoKeyVersionName(keyId))
        {
            throw new ArgumentException(
                "The key identifier is not the name of a Cloud KMS crypto key version.",
                nameof(keyId)
            );
        }

        var destroyRequest = new DestroyCryptoKeyVersionRequest { Name = keyId };
        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Retrying,
            cancellationToken
        );

        try
        {
            await ClientFactory.ExecuteAsync(
                access: null,
                (client, _) =>
                {
                    var destroyTask = client.DestroyCryptoKeyVersionAsync(
                        destroyRequest,
                        callSettings
                    );
                    return new ValueTask<CryptoKeyVersion>(destroyTask);
                },
                cancellationToken
            );
        }
        catch (RpcException exception)
            when (exception.StatusCode is StatusCode.NotFound or StatusCode.FailedPrecondition)
        {
            // The version is already missing, or it is not in a state that can be destroyed because it is already
            // scheduled for destruction or destroyed.
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="keyId"/> is not a Cloud KMS crypto key version name.
    /// </exception>
    public async ValueTask RetagKeyAsync(
        string keyId,
        string deployment,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(keyId);
        ArgumentNullException.ThrowIfNull(deployment);

        if (!GoogleCloudKmsKeyName.IsCryptoKeyVersionName(keyId))
        {
            throw new ArgumentException(
                "The key identifier is not the name of a Cloud KMS crypto key version.",
                nameof(keyId)
            );
        }

        var cryptoKeyName = GoogleCloudKmsKeyName.GetCryptoKeyName(keyId);
        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Retrying,
            cancellationToken
        );

        try
        {
            await ClientFactory.ExecuteAsync(
                access: null,
                async (client, _) =>
                {
                    // An update with the field mask 'labels' replaces the whole label map, so the other labels are read
                    // first and written back.
                    var getRequest = new GetCryptoKeyRequest { Name = cryptoKeyName };
                    var cryptoKey = await client.GetCryptoKeyAsync(getRequest, callSettings);

                    cryptoKey.Labels[DeploymentLabelKey] = deployment;

                    var updateRequest = new UpdateCryptoKeyRequest
                    {
                        CryptoKey = cryptoKey,
                        UpdateMask = new Google.Protobuf.WellKnownTypes.FieldMask
                        {
                            Paths = { "labels" },
                        },
                    };
                    return await client.UpdateCryptoKeyAsync(updateRequest, callSettings);
                },
                cancellationToken
            );
        }
        catch (RpcException exception) when (exception.StatusCode is StatusCode.NotFound)
        {
            // The crypto key is already missing.
        }
    }

    /// <inheritdoc />
    public bool IsInLocation(string keyId)
    {
        ArgumentNullException.ThrowIfNull(keyId);

        var keyRing = ProviderOptions.Value.KeyRing;
        return GoogleCloudKmsKeyName.IsKeyRingName(keyRing)
            && GoogleCloudKmsKeyName.IsCryptoKeyVersionName(keyId)
            && GoogleCloudKmsKeyName
                .GetCryptoKeyName(keyId)
                .StartsWith(keyRing + "/cryptoKeys/", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">
    /// Thrown when the configured key ring is not a Cloud KMS key ring name.
    /// </exception>
    public async IAsyncEnumerable<RemoteKeyListing> ListKeysAsync(
        RemoteKeyListRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        var keyRing = GetKeyRing();
        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Retrying,
            cancellationToken
        );

        var cryptoKeys = await ClientFactory.ExecuteAsync(
            access: null,
            async (client, _) =>
            {
                var result = new List<CryptoKey>();
                var listCryptoKeysRequest = new ListCryptoKeysRequest { Parent = keyRing };
                await foreach (
                    var cryptoKey in client.ListCryptoKeysAsync(listCryptoKeysRequest, callSettings)
                )
                {
                    if (
                        cryptoKey.Labels.TryGetValue(DeploymentLabelKey, out var deployment)
                        && string.Equals(deployment, request.Deployment, StringComparison.Ordinal)
                        && cryptoKey.Labels.TryGetValue(GroupLabelKey, out var group)
                        && group.StartsWith(RemoteKeyGroupNames.Prefix, StringComparison.Ordinal)
                    )
                    {
                        result.Add(cryptoKey);
                    }
                }

                return result;
            },
            cancellationToken
        );

        foreach (var cryptoKey in cryptoKeys)
        {
            var versions = await ClientFactory.ExecuteAsync(
                access: null,
                async (client, _) =>
                {
                    var result = new List<CryptoKeyVersion>();
                    var listVersionsRequest = new ListCryptoKeyVersionsRequest
                    {
                        Parent = cryptoKey.Name,
                        Filter = "state=ENABLED",
                    };
                    await foreach (
                        var version in client.ListCryptoKeyVersionsAsync(
                            listVersionsRequest,
                            callSettings
                        )
                    )
                    {
                        if (
                            version.State == CryptoKeyVersion.Types.CryptoKeyVersionState.Enabled
                            && version.CreateTime is not null
                        )
                        {
                            result.Add(version);
                        }
                    }

                    return result;
                },
                cancellationToken
            );

            foreach (var version in versions)
            {
                yield return new RemoteKeyListing
                {
                    KeyId = version.Name,
                    GroupName = cryptoKey.Labels[GroupLabelKey],
                    CreatedWhen = version.CreateTime.ToDateTimeOffset(),
                };
            }
        }
    }

    private string GetKeyRing()
    {
        var keyRing = ProviderOptions.Value.KeyRing;
        if (!GoogleCloudKmsKeyName.IsKeyRingName(keyRing))
        {
            throw new InvalidOperationException(
                "SecretProtection:RemoteKeyProviders:GoogleCloudKms:KeyRing is not a Cloud KMS key ring name."
            );
        }

        return keyRing;
    }

    // The suffix separates the crypto keys of the two protection levels, so a change of the option never adds a version
    // of another protection level to an existing crypto key.
    private string GetCryptoKeyId(RemoteKeyCreationRequest request) =>
        $"{request.GroupName}-{(ProviderOptions.Value.HardwareProtected ? 'h' : 's')}";

    private async ValueTask<CryptoKeyVersion> CreateVersionAsync(
        string cryptoKeyName,
        RemoteKeyCreationRequest request,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await TryCreateVersionAsync(cryptoKeyName, cancellationToken);
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.NotFound)
        {
            // The first key of the group creates its crypto key, which holds the algorithm and protection level of
            // every version that follows.
        }

        await CreateCryptoKeyAsync(request, cancellationToken);

        return await TryCreateVersionAsync(cryptoKeyName, cancellationToken);
    }

    private async ValueTask<CryptoKeyVersion> TryCreateVersionAsync(
        string cryptoKeyName,
        CancellationToken cancellationToken
    )
    {
        var versionRequest = new CreateCryptoKeyVersionRequest
        {
            Parent = cryptoKeyName,
            CryptoKeyVersion = new CryptoKeyVersion(),
        };
        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Creating,
            cancellationToken
        );

        return await ClientFactory.ExecuteAsync(
            access: null,
            (client, _) =>
            {
                var createVersionTask = client.CreateCryptoKeyVersionAsync(
                    versionRequest,
                    callSettings
                );
                return new ValueTask<CryptoKeyVersion>(createVersionTask);
            },
            cancellationToken
        );
    }

    private async ValueTask CreateCryptoKeyAsync(
        RemoteKeyCreationRequest request,
        CancellationToken cancellationToken
    )
    {
        var purpose = request.Algorithm switch
        {
            RemoteSigningAlgorithm => CryptoKey.Types.CryptoKeyPurpose.AsymmetricSign,
            RemoteDecryptionAlgorithm => CryptoKey.Types.CryptoKeyPurpose.AsymmetricDecrypt,
            _ => throw new ArgumentException(
                $"The row '{request.Algorithm.Algorithm}' is not a kind of key that Google Cloud KMS holds.",
                nameof(request)
            ),
        };

        var cryptoKey = new CryptoKey
        {
            Purpose = purpose,
            VersionTemplate = new CryptoKeyVersionTemplate
            {
                Algorithm = KeySpecs[request.Algorithm.KeySpec],
                ProtectionLevel = ProviderOptions.Value.HardwareProtected
                    ? ProtectionLevel.Hsm
                    : ProtectionLevel.Software,
            },
            Labels =
            {
                { GroupLabelKey, request.GroupName },
                { AlgorithmLabelKey, request.Algorithm.Algorithm.ToLowerInvariant() },
                { DeploymentLabelKey, request.Deployment },
            },
        };

        var cryptoKeyRequest = new CreateCryptoKeyRequest
        {
            Parent = ProviderOptions.Value.KeyRing,
            CryptoKeyId = GetCryptoKeyId(request),
            CryptoKey = cryptoKey,
            SkipInitialVersionCreation = true,
        };
        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Creating,
            cancellationToken
        );

        try
        {
            await ClientFactory.ExecuteAsync(
                access: null,
                (client, _) =>
                {
                    var createCryptoKeyTask = client.CreateCryptoKeyAsync(
                        cryptoKeyRequest,
                        callSettings
                    );
                    return new ValueTask<CryptoKey>(createCryptoKeyTask);
                },
                cancellationToken
            );
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.AlreadyExists)
        {
            // Another creation of a key of the group made the crypto key first.
        }
    }

    private async ValueTask WaitUntilEnabledAsync(
        string versionName,
        CancellationToken cancellationToken
    )
    {
        var versionRequest = new GetCryptoKeyVersionRequest { Name = versionName };
        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Retrying,
            cancellationToken
        );

        var waited = TimeSpan.Zero;
        var nextDelay = InitialPollDelay;

        while (true)
        {
            var version = await ClientFactory.ExecuteAsync(
                access: null,
                (client, _) =>
                {
                    var versionTask = client.GetCryptoKeyVersionAsync(versionRequest, callSettings);
                    return new ValueTask<CryptoKeyVersion>(versionTask);
                },
                cancellationToken
            );

            switch (version.State)
            {
                case CryptoKeyVersion.Types.CryptoKeyVersionState.Enabled:
                    return;

                case CryptoKeyVersion.Types.CryptoKeyVersionState.GenerationFailed:
                    throw new InvalidOperationException(
                        $"Google Cloud KMS failed to generate the key version '{versionName}'."
                    );
            }

            if (waited >= PollTimeout)
            {
                throw new InvalidOperationException(
                    $"Google Cloud KMS did not enable the key version '{versionName}' within {PollTimeout.TotalSeconds:0} seconds."
                );
            }

            var delayTicks = Math.Min(nextDelay.Ticks, (PollTimeout - waited).Ticks);
            var delay = TimeSpan.FromTicks(delayTicks);
            await Task.Delay(delay, TimeProvider, cancellationToken);

            waited += delay;
            var nextDelayTicks = Math.Min(nextDelay.Ticks * 2, MaxPollDelay.Ticks);
            nextDelay = TimeSpan.FromTicks(nextDelayTicks);
        }
    }

    private async ValueTask<byte[]> ReadPublicKeyAsync(
        string versionName,
        CryptoKeyVersion.Types.CryptoKeyVersionAlgorithm algorithm,
        CancellationToken cancellationToken
    )
    {
        var publicKeyRequest = new GetPublicKeyRequest { Name = versionName };
        var callSettings = CreateCallSettings(
            GoogleCloudKmsCallSettings.Retrying,
            cancellationToken
        );

        var publicKey = await ClientFactory.ExecuteAsync(
            access: null,
            (client, _) =>
            {
                var publicKeyTask = client.GetPublicKeyAsync(publicKeyRequest, callSettings);
                return new ValueTask<PublicKey>(publicKeyTask);
            },
            cancellationToken
        );

        var pem = publicKey.Pem;
        var isPublicKeyVerified = false;
        if (string.Equals(publicKey.Name, versionName, StringComparison.Ordinal))
        {
            var pemBytes = SecureEncoding.UTF8.GetBytes(pem);
            isPublicKeyVerified = publicKey.PemCrc32C == GoogleCloudKmsChecksum.Compute(pemBytes);
        }

        if (!isPublicKeyVerified)
        {
            throw new IOException(
                $"Google Cloud KMS did not confirm the integrity of the public key of '{versionName}'; the call can be retried."
            );
        }

        if (publicKey.Algorithm != algorithm)
        {
            throw new CryptographicException(
                $"Google Cloud KMS key version '{versionName}' does not have the algorithm '{algorithm}'."
            );
        }

        if (
            !PemEncoding.TryFind(pem, out var fields)
            || !pem.AsSpan(fields.Label).SequenceEqual("PUBLIC KEY")
        )
        {
            throw new CryptographicException(
                $"Google Cloud KMS key version '{versionName}' reported a public key that is not a PEM-encoded SubjectPublicKeyInfo."
            );
        }

        try
        {
            return BinaryTextEncoding.DecodeToArray(
                pem[fields.Base64Data],
                BinaryTextFormat.Base64
            );
        }
        catch (FormatException exception)
        {
            throw new CryptographicException(
                $"Google Cloud KMS key version '{versionName}' reported a public key that is not valid base64 text.",
                exception
            );
        }
    }

    private static Digest CreateDigest(HashAlgorithmName digestAlgorithm, ByteString digest)
    {
        // Cloud KMS accepts a digest in one of three fields, one for each hash algorithm that its signing algorithms
        // use, so the switch is closed over them.
        if (digestAlgorithm == HashAlgorithmName.SHA256)
        {
            return new Digest { Sha256 = digest };
        }

        if (digestAlgorithm == HashAlgorithmName.SHA384)
        {
            return new Digest { Sha384 = digest };
        }

        if (digestAlgorithm == HashAlgorithmName.SHA512)
        {
            return new Digest { Sha512 = digest };
        }

        throw new ArgumentException(
            $"Cloud KMS does not sign a digest made with '{digestAlgorithm}'.",
            nameof(digestAlgorithm)
        );
    }

    private static CallSettings CreateCallSettings(
        CallSettings settings,
        CancellationToken cancellationToken
    )
    {
        var tokenSettings = CallSettings.FromCancellationToken(cancellationToken);
        return settings.MergedWith(tokenSettings);
    }

    private static FrozenDictionary<
        string,
        CryptoKeyVersion.Types.CryptoKeyVersionAlgorithm
    > CreateKeySpecs()
    {
        var keySpecs = new Dictionary<string, CryptoKeyVersion.Types.CryptoKeyVersionAlgorithm>(
            StringComparer.Ordinal
        );

        foreach (
            var algorithm in Enum.GetValues<CryptoKeyVersion.Types.CryptoKeyVersionAlgorithm>()
        )
        {
            var algorithmName = algorithm.ToString();
            var originalName = typeof(CryptoKeyVersion.Types.CryptoKeyVersionAlgorithm)
                .GetField(algorithmName)
                ?.GetCustomAttribute<OriginalNameAttribute>()
                ?.Name;

            if (originalName is not null)
            {
                keySpecs[originalName] = algorithm;
            }
        }

        return keySpecs.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
