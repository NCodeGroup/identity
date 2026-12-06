// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Management.Contracts.Capabilities;
using NCode.Identity.OpenId.Management.Endpoints.Secrets;
using NCode.Jose;
using NCode.Jose.Algorithms;
using NCode.Jose.Secrets;
using NCode.Jose.Secrets.KeyMaterial;
using NCode.Jose.Secrets.Keys;
using NCode.Jose.Secrets.KeyTypes;
using NCode.Jose.Secrets.RemoteKeys;

namespace NCode.Identity.OpenId.Management.Endpoints.Capabilities;

public sealed class CapabilitiesProvidersTests : IDisposable
{
    private MockRepository MockRepository { get; } = new(MockBehavior.Strict);

    public void Dispose() => MockRepository.Verify();

    // The providers read only the capabilities document, so a strict context with no setups proves they never touch it.
    private OpenIdContext CreateOpenIdContext() => MockRepository.Create<OpenIdContext>().Object;

    [Fact]
    public async Task SecretTypeCapabilitiesProvider_AddsSecretTypesSection()
    {
        var mockDescriptor = MockRepository.Create<ISecretKeyTypeDescriptor>();
        mockDescriptor.Setup(x => x.KeyType).Returns("rsa").Verifiable();
        mockDescriptor.Setup(x => x.IsAsymmetric).Returns(true).Verifiable();
        mockDescriptor.Setup(x => x.SupportsPublicKeyExport).Returns(true).Verifiable();
        mockDescriptor.Setup(x => x.PublicKeyImportFormats).Returns(["jwk"]).Verifiable();

        var mockCatalog = MockRepository.Create<ISecretKeyTypeCatalog>();
        mockCatalog.Setup(x => x.Descriptors).Returns([mockDescriptor.Object]).Verifiable();

        var provider = new SecretTypeCapabilitiesProvider(mockCatalog.Object);
        var capabilities = new Dictionary<string, object>();

        await provider.HandleAsync(
            new DiscoverManagementCapabilitiesCommand(CreateOpenIdContext(), capabilities),
            CancellationToken.None
        );

        var section = Assert.IsType<List<SecretTypeCapabilityResource>>(
            capabilities[SecretTypeCapabilitiesProvider.SectionName]
        );
        var item = Assert.Single(section);
        Assert.Equal("rsa", item.SecretType);
        Assert.True(item.IsAsymmetric);
        Assert.True(item.SupportsPublicKeyExport);
        Assert.True(item.SupportsPublicKeyImport);
    }

    [Fact]
    public async Task CellCapabilitiesProvider_AddsCellSectionWithTheOptionsNameRegionAndControlPlaneFlag()
    {
        var provider = new CellCapabilitiesProvider(
            Options.Create(
                new CellOptions
                {
                    Name = "cell-eu-1",
                    Region = "eu",
                    IsControlPlane = true,
                }
            )
        );
        var capabilities = new Dictionary<string, object>();

        await provider.HandleAsync(
            new DiscoverManagementCapabilitiesCommand(CreateOpenIdContext(), capabilities),
            CancellationToken.None
        );

        var section = Assert.IsType<CellCapabilityResource>(
            capabilities[CellCapabilitiesProvider.SectionName]
        );
        Assert.Equal("cell-eu-1", section.Name);
        Assert.Equal("eu", section.Region);
        Assert.True(section.IsControlPlane);
    }

    [Fact]
    public async Task CellCapabilitiesProvider_WhenASectionIsAlreadyPresent_KeepsIt()
    {
        var provider = new CellCapabilitiesProvider(
            Options.Create(new CellOptions { Name = "cell-eu-1", Region = "eu" })
        );
        var existing = new object();
        var capabilities = new Dictionary<string, object>
        {
            [CellCapabilitiesProvider.SectionName] = existing,
        };

        await provider.HandleAsync(
            new DiscoverManagementCapabilitiesCommand(CreateOpenIdContext(), capabilities),
            CancellationToken.None
        );

        Assert.Same(existing, capabilities[CellCapabilitiesProvider.SectionName]);
    }

    [Fact]
    public async Task EccCurveCapabilitiesProvider_AddsEccCurvesSection()
    {
        var mockCatalog = MockRepository.Create<IEccCurveCatalog>();
        mockCatalog
            .Setup(x => x.Curves)
            .Returns([
                new EccCurveSpecification
                {
                    CurveName = "P-256",
                    CurveSizeBits = 256,
                    Curve = ECCurve.NamedCurves.nistP256,
                    Domain = EccCurveDomain.FromCurve(ECCurve.NamedCurves.nistP256),
                },
            ])
            .Verifiable();

        var provider = new EccCurveCapabilitiesProvider(mockCatalog.Object);
        var capabilities = new Dictionary<string, object>();

        await provider.HandleAsync(
            new DiscoverManagementCapabilitiesCommand(CreateOpenIdContext(), capabilities),
            CancellationToken.None
        );

        var section = Assert.IsType<List<EccCurveCapabilityResource>>(
            capabilities[EccCurveCapabilitiesProvider.SectionName]
        );
        var item = Assert.Single(section);
        Assert.Equal("P-256", item.CurveName);
        Assert.Equal(256, item.CurveSizeBits);
    }

    [Fact]
    public async Task RemoteKeyProviderCapabilitiesProvider_WhenProvidersAreDescribed_AddsEachWithTheRowsTheValidatorAccepts()
    {
        var mockCatalog = MockRepository.Create<IRemoteKeyDescriptorCatalog>();
        mockCatalog
            .Setup(x => x.Providers)
            .Returns([
                new RemoteKeyProviderDescriptor { Name = "google-cloud-kms", CreatesKeys = false },
                new RemoteKeyProviderDescriptor { Name = "aws-kms" },
            ])
            .Verifiable();

        var es256Row = CreateRow("aws-kms", "ES256", "ecc", 256, "P-256");
        var rs256Row = CreateRow("aws-kms", "RS256", "rsa", 2048, null);
        var unregisteredRow = CreateRow("aws-kms", "XS999", "rsa", 2048, null);
        var ps256Row = CreateRow("google-cloud-kms", "PS256", "rsa", 3072, null);
        var otherRow = CreateRow("other-kms", "RS256", "rsa", 2048, null);
        var oaepRow = new RemoteDecryptionAlgorithm
        {
            Provider = "aws-kms",
            Algorithm = "RSA-OAEP-256",
            SecretType = "rsa",
            KeySizeBits = 3072,
            KeySpec = "RSA_3072",
            EncryptionAlgorithm = "RSAES_OAEP_SHA_256",
        };
        mockCatalog
            .Setup(x => x.Algorithms)
            .Returns([es256Row, rs256Row, unregisteredRow, oaepRow, ps256Row, otherRow])
            .Verifiable();

        // The strict validator is never asked about the row of the provider that is not described.
        var mockValidator = MockRepository.Create<ISecretValidator>();
        mockValidator
            .Setup(x => x.ValidateRemoteKey(es256Row.Selector))
            .Returns(
                SecretCreateValidation.Valid(
                    new SecretKeyGenerationParameters { KeySizeBits = 256, Curve = "P-256" }
                )
            )
            .Verifiable();
        mockValidator
            .Setup(x => x.ValidateRemoteKey(rs256Row.Selector))
            .Returns(
                SecretCreateValidation.Valid(
                    new SecretKeyGenerationParameters { KeySizeBits = 2048 }
                )
            )
            .Verifiable();
        mockValidator
            .Setup(x => x.ValidateRemoteKey(unregisteredRow.Selector))
            .Returns(
                SecretCreateValidation.Invalid(
                    new ManagementError { StatusCode = 400, Detail = "refused" }
                )
            )
            .Verifiable();
        mockValidator
            .Setup(x => x.ValidateRemoteKey(oaepRow.Selector))
            .Returns(
                SecretCreateValidation.Valid(
                    new SecretKeyGenerationParameters { KeySizeBits = 3072 }
                )
            )
            .Verifiable();
        mockValidator
            .Setup(x => x.ValidateRemoteKey(ps256Row.Selector))
            .Returns(
                SecretCreateValidation.Valid(
                    new SecretKeyGenerationParameters { KeySizeBits = 3072 }
                )
            )
            .Verifiable();

        var provider = new RemoteKeyProviderCapabilitiesProvider(
            mockCatalog.Object,
            mockValidator.Object
        );
        var capabilities = new Dictionary<string, object>();

        await provider.HandleAsync(
            new DiscoverManagementCapabilitiesCommand(CreateOpenIdContext(), capabilities),
            CancellationToken.None
        );

        var section = Assert.IsType<List<RemoteKeyProviderCapabilityResource>>(
            capabilities[RemoteKeyProviderCapabilitiesProvider.SectionName]
        );
        Assert.Equal(["aws-kms", "google-cloud-kms"], section.Select(x => x.Name));
        Assert.Equal([true, false], section.Select(x => x.CreatesKeys));

        Assert.Equal(
            [
                ("ES256", SecretKeyUses.Signature, "ecc", 256, "P-256"),
                ("RS256", SecretKeyUses.Signature, "rsa", 2048, (string?)null),
                ("RSA-OAEP-256", SecretKeyUses.Encryption, "rsa", 3072, (string?)null),
            ],
            section[0]
                .Algorithms.Select(x => (x.Algorithm, x.Use, x.SecretType, x.KeySizeBits, x.Curve))
        );
        var googleAlgorithm = Assert.Single(section[1].Algorithms);
        Assert.Equal("PS256", googleAlgorithm.Algorithm);
        Assert.Equal(SecretKeyUses.Signature, googleAlgorithm.Use);
        Assert.Equal(3072, googleAlgorithm.KeySizeBits);
        Assert.Null(googleAlgorithm.Curve);
    }

    private static RemoteKeyAlgorithm CreateRow(
        string provider,
        string algorithm,
        string secretType,
        int keySizeBits,
        string? curve
    ) =>
        new RemoteSigningAlgorithm
        {
            Provider = provider,
            Algorithm = algorithm,
            SecretType = secretType,
            KeySizeBits = keySizeBits,
            Curve = curve,
            KeySpec = "SPEC",
            SigningAlgorithm = "SIGN",
        };

    [Fact]
    public async Task AlgorithmCapabilitiesProvider_PublishesSignatureAndKeyManagementAlgorithms()
    {
        // Resolve the real algorithm collection and key-type catalog so the section is asserted against the exact
        // set of algorithms and key types the server supports — the same source of truth the provider reads.
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddSecretsLibrary().AddJoseLibrary();
        await using var serviceProvider = serviceCollection.BuildServiceProvider();

        var provider = new AlgorithmCapabilitiesProvider(
            serviceProvider.GetRequiredService<IAlgorithmCollectionProvider>(),
            serviceProvider.GetRequiredService<ISecretKeyTypeCatalog>()
        );
        var capabilities = new Dictionary<string, object>();

        await provider.HandleAsync(
            new DiscoverManagementCapabilitiesCommand(CreateOpenIdContext(), capabilities),
            CancellationToken.None
        );

        var section = Assert.IsType<List<AlgorithmCapabilityResource>>(
            capabilities[AlgorithmCapabilitiesProvider.SectionName]
        );

        // Only signature and key-management algorithms are published (no AEAD or compression algorithms).
        Assert.NotEmpty(section);
        Assert.All(
            section,
            algorithm =>
                Assert.Contains(
                    algorithm.Use,
                    new[] { SecretKeyUses.Signature, SecretKeyUses.Encryption }
                )
        );

        var rs256 = Assert.Single(
            section,
            algorithm => algorithm.Code == AlgorithmCodes.DigitalSignature.RsaSha256
        );
        Assert.Equal(SecretKeyUses.Signature, rs256.Use);
        var rs256KeyType = Assert.Single(rs256.KeyTypes);
        Assert.Equal(SecretKeyTypes.Rsa, rs256KeyType.SecretType);
        Assert.NotEmpty(rs256KeyType.KeyBitSizes);
        Assert.Empty(rs256KeyType.Curves);

        // ES256 is bound to P-256, so the console can offer that curve alone.
        var es256 = Assert.Single(
            section,
            algorithm => algorithm.Code == AlgorithmCodes.DigitalSignature.EcdsaSha256
        );
        Assert.Equal(
            [("P-256", 256)],
            Assert
                .Single(es256.KeyTypes)
                .Curves.Select(curve => (curve.CurveName, curve.CurveSizeBits))
        );

        var rsaOaep = Assert.Single(
            section,
            algorithm => algorithm.Code == AlgorithmCodes.KeyManagement.RsaOaep
        );
        Assert.Equal(SecretKeyUses.Encryption, rsaOaep.Use);
        Assert.Equal(SecretKeyTypes.Rsa, Assert.Single(rsaOaep.KeyTypes).SecretType);
    }

    [Fact]
    public async Task AlgorithmCapabilitiesProvider_WhenAnAlgorithmAcceptsSeveralKeyTypes_ListsEachWithItsSizes()
    {
        // ECDH-ES serves every key type that has a registered agreement; a second agreement adds a second key type with
        // sizes of its own, which the section lists after the first, in the algorithm's order of preference.
        // See NCodeGroup/Jose ADR-1389: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1389-one-algorithm-name-serves-every-key-type-and-curve-it-declares-and-ecdh-es-agreements-are-registered.md
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSecretsLibrary().AddJoseLibrary();
        serviceCollection.AddSingleton<IEcdhKeyAgreement, RsaKeyTypeAgreementStub>();
        await using var serviceProvider = serviceCollection.BuildServiceProvider();

        var provider = new AlgorithmCapabilitiesProvider(
            serviceProvider.GetRequiredService<IAlgorithmCollectionProvider>(),
            serviceProvider.GetRequiredService<ISecretKeyTypeCatalog>()
        );
        var capabilities = new Dictionary<string, object>();

        await provider.HandleAsync(
            new DiscoverManagementCapabilitiesCommand(CreateOpenIdContext(), capabilities),
            CancellationToken.None
        );

        var section = Assert.IsType<List<AlgorithmCapabilityResource>>(
            capabilities[AlgorithmCapabilitiesProvider.SectionName]
        );
        var ecdhEs = Assert.Single(
            section,
            algorithm => algorithm.Code == AlgorithmCodes.KeyManagement.EcdhEs
        );
        Assert.Collection(
            ecdhEs.KeyTypes,
            ecc =>
            {
                Assert.Equal(SecretKeyTypes.Ecc, ecc.SecretType);
                Assert.Collection(
                    ecc.KeyBitSizes,
                    size =>
                        Assert.Equal((256, 256, 0), (size.MinBits, size.MaxBits, size.SkipBits)),
                    size =>
                        Assert.Equal((384, 384, 0), (size.MinBits, size.MaxBits, size.SkipBits)),
                    size => Assert.Equal((521, 521, 0), (size.MinBits, size.MaxBits, size.SkipBits))
                );
                Assert.Equal(
                    [("P-256", 256), ("P-384", 384), ("P-521", 521)],
                    ecc.Curves.Select(curve => (curve.CurveName, curve.CurveSizeBits))
                );
            },
            rsa =>
            {
                Assert.Equal(SecretKeyTypes.Rsa, rsa.SecretType);
                var size = Assert.Single(rsa.KeyBitSizes);
                Assert.Equal((2048, 4096, 1024), (size.MinBits, size.MaxBits, size.SkipBits));
                Assert.Empty(rsa.Curves);
            }
        );
    }

    // Declares a second key type for the ECDH-ES algorithms; the capabilities listing never performs an agreement.
    private sealed class RsaKeyTypeAgreementStub : IEcdhKeyAgreement
    {
        public AlgorithmKeyType AlgorithmKeyType { get; } =
            new(typeof(RsaSecretKey), [new KeySizes(minSize: 2048, maxSize: 4096, skipSize: 1024)]);

        public int GetSharedSecretSizeBytes(SecretKey secretKey) =>
            throw new NotSupportedException();

        public void AgreeWithEphemeralKey(
            SecretKey recipientKey,
            IBufferWriter<byte> ephemeralPublicKeyWriter,
            Span<byte> sharedSecret
        ) => throw new NotSupportedException();

        public void Agree(
            SecretKey recipientKey,
            SecretKey ephemeralPublicKey,
            Span<byte> sharedSecret
        ) => throw new NotSupportedException();
    }
}
