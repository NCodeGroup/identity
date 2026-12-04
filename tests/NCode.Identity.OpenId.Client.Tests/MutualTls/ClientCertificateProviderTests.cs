// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NCode.Buffers;
using NCode.Identity.OpenId.Client.MutualTls;
using NCode.Identity.Secrets;
using NCode.Identity.Secrets.Collections;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using Xunit;

namespace NCode.Identity.OpenId.Client.Tests.MutualTls;

public class ClientCertificateProviderTests : BaseTests, IAsyncLifetime
{
    private const string Issuer = "https://op.example.test";
    private const string ClientId = "client-1";
    private const string KeyRing = "ring-1";
    private const string ServerAuthOid = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuthOid = "1.3.6.1.5.5.7.3.2";

    private ServiceProvider ServiceProvider { get; }
    private FakeTimeProvider TimeProvider { get; } =
        new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private List<IDisposable> Disposables { get; } = [];
    private List<X509Certificate2> IssuedIntermediates { get; } = [];

    public ClientCertificateProviderTests()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddSecretsLibrary();
        ServiceProvider = serviceCollection.BuildServiceProvider();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        // On Windows the TLS certificate context stores the issuers it is given.
        if (OperatingSystem.IsWindows())
        {
            using var store = new X509Store(
                StoreName.CertificateAuthority,
                StoreLocation.CurrentUser
            );
            store.Open(OpenFlags.ReadWrite);
            foreach (var certificate in IssuedIntermediates)
                store.Remove(certificate);
        }

        foreach (var disposable in Disposables)
            disposable.Dispose();

        await ServiceProvider.DisposeAsync();
    }

    private ISecretKeyFactory KeyFactory => ServiceProvider.GetRequiredService<ISecretKeyFactory>();

    private T Track<T>(T disposable)
        where T : IDisposable
    {
        Disposables.Add(disposable);
        return disposable;
    }

    private (RSA Rsa, X509Certificate2 Certificate) CreateRsaCertificate(
        DateTimeOffset? notBefore = null,
        DateTimeOffset? notAfter = null,
        string? ekuOid = null,
        X509KeyUsageFlags? keyUsage = null
    )
    {
        var rsa = Track(RSA.Create(2048));
        var request = new CertificateRequest(
            "CN=test-client",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        AddUsages(request, ekuOid, keyUsage);
        var certificate = Track(CreateSelfSigned(request, notBefore, notAfter));
        return (rsa, certificate);
    }

    private static void AddUsages(
        CertificateRequest request,
        string? ekuOid,
        X509KeyUsageFlags? keyUsage
    )
    {
        if (ekuOid is not null)
        {
            request.CertificateExtensions.Add(
                new X509EnhancedKeyUsageExtension([new Oid(ekuOid)], critical: false)
            );
        }

        if (keyUsage is not null)
        {
            request.CertificateExtensions.Add(new X509KeyUsageExtension(keyUsage.Value, true));
        }
    }

    private X509Certificate2 CreateSelfSigned(
        CertificateRequest request,
        DateTimeOffset? notBefore,
        DateTimeOffset? notAfter
    ) =>
        request.CreateSelfSigned(
            notBefore ?? TimeProvider.GetUtcNow().AddDays(-1),
            notAfter ?? TimeProvider.GetUtcNow().AddDays(30)
        );

    private ClientCertificateProvider CreateProvider(params SecretKey[] keys)
    {
        var mockKeyRingProvider = CreateStrictMock<IClientKeyRingProvider>();
        mockKeyRingProvider
            .Setup(x => x.GetKeyRing(KeyRing))
            .Returns(ServiceProvider.GetRequiredService<ISecretKeyCollectionFactory>().Create(keys))
            .Verifiable();

        return Track(new ClientCertificateProvider(mockKeyRingProvider.Object, TimeProvider));
    }

    private static ClientRegistration CreateRegistration(string? keyRing = KeyRing) =>
        new(Issuer, ClientId, OpenIdProtocol.ClientAuthenticationMethods.SelfSignedTlsClientAuth)
        {
            KeyRing = keyRing,
        };

    private static string GetThumbprint(X509Certificate2 certificate) =>
        BinaryTextEncoding.EncodeToString(
            SHA256.HashData(certificate.RawData),
            BinaryTextFormat.HexUpper
        );

    #region SelectHttpClientName Tests

    [Fact]
    public void SelectHttpClientName_WithRsaCertificate_ReturnsPrefixedThumbprintAndCachesCertificate()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);

        var name = provider.SelectHttpClientName(CreateRegistration());

        var thumbprint = GetThumbprint(certificate);
        Assert.Equal(OpenIdClientDefaults.MutualTlsHttpClientNamePrefix + thumbprint, name);
        Assert.True(provider.TryGetCertificate(thumbprint, out var cached));
        Assert.True(cached.HasPrivateKey);
        Assert.Equal(certificate.RawData, cached.RawData);
    }

    [Fact]
    public void SelectHttpClientName_CalledTwice_ReusesTheCachedCertificate()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var mockKeyRingProvider = CreateStrictMock<IClientKeyRingProvider>();
        mockKeyRingProvider
            .Setup(x => x.GetKeyRing(KeyRing))
            .Returns(
                ServiceProvider.GetRequiredService<ISecretKeyCollectionFactory>().Create([key])
            )
            .Verifiable();
        var provider = Track(
            new ClientCertificateProvider(mockKeyRingProvider.Object, TimeProvider)
        );

        provider.SelectHttpClientName(CreateRegistration());
        provider.SelectHttpClientName(CreateRegistration());

        var thumbprint = GetThumbprint(certificate);
        Assert.True(provider.TryGetCertificate(thumbprint, out var first));
        Assert.True(provider.TryGetCertificate(thumbprint, out var second));
        Assert.Same(first, second);
    }

    [Fact]
    public void SelectHttpClientName_SameCertificateTwice_CachesOneEntry()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);

        var firstName = provider.SelectHttpClientName(CreateRegistration());
        var secondName = provider.SelectHttpClientName(CreateRegistration());

        var thumbprint = GetThumbprint(certificate);
        Assert.Equal(firstName, secondName);
        Assert.True(provider.TryGetCertificate(thumbprint, out var first));
        Assert.True(provider.TryGetCertificate(thumbprint, out var second));
        Assert.Same(first, second);

        using var firstHandler = provider.CreatePrimaryHandler(thumbprint);
        using var secondHandler = provider.CreatePrimaryHandler(thumbprint);
        Assert.NotNull(firstHandler.SslOptions.ClientCertificateContext);
        Assert.Same(
            firstHandler.SslOptions.ClientCertificateContext,
            secondHandler.SslOptions.ClientCertificateContext
        );
    }

    [Fact]
    public void SelectHttpClientName_WithEcdsaCertificate_ReturnsPrefixedThumbprint()
    {
        var ecdsa = Track(ECDsa.Create(ECCurve.NamedCurves.nistP256));
        var request = new CertificateRequest("CN=test-ec", ecdsa, HashAlgorithmName.SHA256);
        var certificate = Track(CreateSelfSigned(request, null, null));
        var key = KeyFactory.CreateEcc(new KeyMetadata { KeyId = "k1" }, ecdsa, certificate);
        var provider = CreateProvider(key);

        var name = provider.SelectHttpClientName(CreateRegistration());

        var thumbprint = GetThumbprint(certificate);
        Assert.Equal(OpenIdClientDefaults.MutualTlsHttpClientNamePrefix + thumbprint, name);
        Assert.True(provider.TryGetCertificate(thumbprint, out var cached));
        Assert.True(cached.HasPrivateKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void SelectHttpClientName_WithoutKeyRing_Throws(string? keyRing)
    {
        var mockKeyRingProvider = CreateStrictMock<IClientKeyRingProvider>();
        var provider = Track(
            new ClientCertificateProvider(mockKeyRingProvider.Object, TimeProvider)
        );

        Assert.Throws<InvalidOperationException>(() =>
            provider.SelectHttpClientName(CreateRegistration(keyRing))
        );
    }

    [Fact]
    public void SelectHttpClientName_WithExpiredCertificate_Throws()
    {
        var (rsa, certificate) = CreateRsaCertificate(
            notBefore: TimeProvider.GetUtcNow().AddDays(-10),
            notAfter: TimeProvider.GetUtcNow().AddDays(-1)
        );
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);

        Assert.Throws<InvalidOperationException>(() =>
            provider.SelectHttpClientName(CreateRegistration())
        );
    }

    [Fact]
    public void SelectHttpClientName_WithNotYetValidCertificate_SkipsItUntilItIsValid()
    {
        var (rsa, certificate) = CreateRsaCertificate(
            notBefore: TimeProvider.GetUtcNow().AddDays(1),
            notAfter: TimeProvider.GetUtcNow().AddDays(30)
        );
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var mockKeyRingProvider = CreateStrictMock<IClientKeyRingProvider>();
        mockKeyRingProvider
            .Setup(x => x.GetKeyRing(KeyRing))
            .Returns(
                ServiceProvider.GetRequiredService<ISecretKeyCollectionFactory>().Create([key])
            )
            .Verifiable();
        var provider = Track(
            new ClientCertificateProvider(mockKeyRingProvider.Object, TimeProvider)
        );

        Assert.Throws<InvalidOperationException>(() =>
            provider.SelectHttpClientName(CreateRegistration())
        );

        TimeProvider.Advance(TimeSpan.FromDays(2));

        var name = provider.SelectHttpClientName(CreateRegistration());
        Assert.Equal(
            OpenIdClientDefaults.MutualTlsHttpClientNamePrefix + GetThumbprint(certificate),
            name
        );
    }

    [Fact]
    public void SelectHttpClientName_WithExpiredAndValidCertificates_SelectsTheValidOne()
    {
        var (expiredRsa, expiredCertificate) = CreateRsaCertificate(
            notBefore: TimeProvider.GetUtcNow().AddDays(-10),
            notAfter: TimeProvider.GetUtcNow().AddDays(-1)
        );
        var (validRsa, validCertificate) = CreateRsaCertificate();
        var expiredKey = KeyFactory.CreateRsa(
            new KeyMetadata
            {
                KeyId = "expired",
                ExpiresWhen = TimeProvider.GetUtcNow().AddDays(100),
            },
            expiredRsa,
            expiredCertificate
        );
        var validKey = KeyFactory.CreateRsa(
            new KeyMetadata { KeyId = "valid", ExpiresWhen = TimeProvider.GetUtcNow().AddDays(10) },
            validRsa,
            validCertificate
        );
        var provider = CreateProvider(expiredKey, validKey);

        var name = provider.SelectHttpClientName(CreateRegistration());

        Assert.Equal(
            OpenIdClientDefaults.MutualTlsHttpClientNamePrefix + GetThumbprint(validCertificate),
            name
        );
    }

    [Fact]
    public void SelectHttpClientName_WithEncryptionKey_Throws()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        var key = KeyFactory.CreateRsa(
            new KeyMetadata { KeyId = "k1", Use = "enc" },
            rsa,
            certificate
        );
        var provider = CreateProvider(key);

        Assert.Throws<InvalidOperationException>(() =>
            provider.SelectHttpClientName(CreateRegistration())
        );
    }

    [Fact]
    public void SelectHttpClientName_WithPublicOnlyKey_Throws()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        using var publicRsa = RSA.Create();
        publicRsa.ImportParameters(rsa.ExportParameters(includePrivateParameters: false));
        var key = KeyFactory.CreateRsaPublicKey(
            new KeyMetadata { KeyId = "k1" },
            publicRsa,
            certificate
        );
        var provider = CreateProvider(key);

        Assert.Throws<InvalidOperationException>(() =>
            provider.SelectHttpClientName(CreateRegistration())
        );
    }

    [Fact]
    public void SelectHttpClientName_WithServerAuthOnlyCertificate_Throws()
    {
        var (rsa, certificate) = CreateRsaCertificate(ekuOid: ServerAuthOid);
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);

        Assert.Throws<InvalidOperationException>(() =>
            provider.SelectHttpClientName(CreateRegistration())
        );
    }

    [Fact]
    public void SelectHttpClientName_WithClientAuthCertificate_ReturnsPrefixedThumbprint()
    {
        var (rsa, certificate) = CreateRsaCertificate(
            ekuOid: ClientAuthOid,
            keyUsage: X509KeyUsageFlags.DigitalSignature
        );
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);

        var name = provider.SelectHttpClientName(CreateRegistration());

        Assert.Equal(
            OpenIdClientDefaults.MutualTlsHttpClientNamePrefix + GetThumbprint(certificate),
            name
        );
    }

    [Fact]
    public void SelectHttpClientName_WithoutDigitalSignatureKeyUsage_Throws()
    {
        var (rsa, certificate) = CreateRsaCertificate(keyUsage: X509KeyUsageFlags.KeyEncipherment);
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);

        Assert.Throws<InvalidOperationException>(() =>
            provider.SelectHttpClientName(CreateRegistration())
        );
    }

    [Fact]
    public void SelectHttpClientName_WithKeyWithoutCertificate_Throws()
    {
        var rsa = Track(RSA.Create(2048));
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa);
        var provider = CreateProvider(key);

        Assert.Throws<InvalidOperationException>(() =>
            provider.SelectHttpClientName(CreateRegistration())
        );
    }

    #endregion

    #region CreatePrimaryHandler Tests

    [Fact]
    public void CreatePrimaryHandler_WithUnknownThumbprint_Throws()
    {
        var mockKeyRingProvider = CreateStrictMock<IClientKeyRingProvider>();
        var provider = Track(
            new ClientCertificateProvider(mockKeyRingProvider.Object, TimeProvider)
        );

        Assert.Throws<InvalidOperationException>(() => provider.CreatePrimaryHandler("UNKNOWN"));
    }

    [Fact]
    public void CreatePrimaryHandler_WithSelectedCertificate_DisablesRedirectsAndCookies()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);
        provider.SelectHttpClientName(CreateRegistration());

        using var handler = provider.CreatePrimaryHandler(GetThumbprint(certificate));

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.NotNull(handler.SslOptions.ClientCertificateContext);
    }

    [Fact]
    public async Task CreatePrimaryHandler_WithSelectedCertificate_PresentsItInTheTlsHandshake()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);
        provider.SelectHttpClientName(CreateRegistration());
        Assert.True(
            provider.TryGetCertificate(GetThumbprint(certificate), out var clientCertificate)
        );

        var serverCertificate = Track(CreateServerCertificate());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var serverTask = Task.Run(
                async () =>
                {
                    using var tcpClient = await listener.AcceptTcpClientAsync(cts.Token);
                    await using var sslStream = new SslStream(tcpClient.GetStream());
                    await sslStream.AuthenticateAsServerAsync(
                        new SslServerAuthenticationOptions
                        {
                            ServerCertificate = serverCertificate,
                            ClientCertificateRequired = true,
#pragma warning disable CA5359 // hermetic loopback server with a throwaway self-signed certificate
                            RemoteCertificateValidationCallback = (_, _, _, _) => true,
#pragma warning restore CA5359
                        },
                        cts.Token
                    );

                    var captured = sslStream.RemoteCertificate?.GetRawCertData();

                    var buffer = new byte[1024];
                    var total = 0;
                    while (total < buffer.Length)
                    {
                        var read = await sslStream.ReadAsync(buffer.AsMemory(total), cts.Token);
                        if (read == 0)
                            break;
                        total += read;
                        if (buffer.AsSpan(0, total).IndexOf("\r\n\r\n"u8) >= 0)
                            break;
                    }

                    await sslStream.WriteAsync(
                        "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(),
                        cts.Token
                    );
                    await sslStream.FlushAsync(cts.Token);

                    return captured;
                },
                cts.Token
            );

            using var handler = provider.CreatePrimaryHandler(GetThumbprint(certificate));
#pragma warning disable CA5359 // hermetic loopback server with a throwaway self-signed certificate
            handler.SslOptions.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
#pragma warning restore CA5359
            using var httpClient = new HttpClient(handler);

            using var response = await httpClient.GetAsync($"https://127.0.0.1:{port}/", cts.Token);
            var captured = await serverTask;

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.NotNull(captured);
            Assert.Equal(clientCertificate.RawData, captured);
        }
        finally
        {
            listener.Stop();
        }
    }

    // A root, an intermediate it issued, and a client certificate the intermediate issued, with its private key.
    private (X509Certificate2 Leaf, X509Certificate2 Intermediate) CreateIssuedRsaCertificate()
    {
        var notBefore = TimeProvider.GetUtcNow().AddDays(-1);
        var notAfter = TimeProvider.GetUtcNow().AddDays(30);

        using var rootKey = RSA.Create(2048);
        var rootRequest = new CertificateRequest(
            $"CN=test-root-{Guid.NewGuid():N}",
            rootKey,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        rootRequest.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(true, false, 0, true)
        );
        rootRequest.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true)
        );
        using var root = rootRequest.CreateSelfSigned(notBefore.AddDays(-1), notAfter.AddDays(1));

        using var intermediateKey = RSA.Create(2048);
        var intermediateRequest = new CertificateRequest(
            $"CN=test-intermediate-{Guid.NewGuid():N}",
            intermediateKey,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        intermediateRequest.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(true, false, 0, true)
        );
        intermediateRequest.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true)
        );
        using var intermediatePublic = intermediateRequest.Create(
            root,
            notBefore,
            notAfter,
            [1, 2, 3, 4]
        );
        using var intermediate = intermediatePublic.CopyWithPrivateKey(intermediateKey);

        var leafKey = Track(RSA.Create(2048));
        var leafRequest = new CertificateRequest(
            "CN=test-client",
            leafKey,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        AddUsages(leafRequest, ClientAuthOid, X509KeyUsageFlags.DigitalSignature);
        using var leafPublic = leafRequest.Create(intermediate, notBefore, notAfter, [5, 6, 7, 8]);

        var issuedIntermediate = Track(
            X509CertificateLoader.LoadCertificate(intermediatePublic.RawData)
        );
        IssuedIntermediates.Add(issuedIntermediate);

        return (Track(leafPublic.CopyWithPrivateKey(leafKey)), issuedIntermediate);
    }

    [Fact]
    public void CreatePrimaryHandler_WithAnIssuedCertificate_PresentsItsIssuers()
    {
        var (leaf, intermediate) = CreateIssuedRsaCertificate();
        var key = KeyFactory.Create(new KeyMetadata { KeyId = "k1" }, [leaf, intermediate]);
        var provider = CreateProvider(key);
        provider.SelectHttpClientName(CreateRegistration());
        var thumbprint = GetThumbprint(leaf);

        using var handler = provider.CreatePrimaryHandler(thumbprint);

        var context = handler.SslOptions.ClientCertificateContext;
        Assert.NotNull(context);
        Assert.Contains(
            context.IntermediateCertificates,
            certificate => certificate.RawData.AsSpan().SequenceEqual(intermediate.RawData)
        );
    }

    [Fact]
    public void CreatePrimaryHandler_WithoutIssuers_PresentsTheCertificateAlone()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);
        provider.SelectHttpClientName(CreateRegistration());
        var thumbprint = GetThumbprint(certificate);

        using var handler = provider.CreatePrimaryHandler(thumbprint);

        Assert.NotNull(handler.SslOptions.ClientCertificateContext);
        Assert.Empty(handler.SslOptions.ClientCertificateContext.IntermediateCertificates);
    }

    private static X509Certificate2 CreateServerCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=localhost",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        using var selfSigned = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(30)
        );

        if (!OperatingSystem.IsWindows())
            return X509CertificateLoader.LoadPkcs12(
                selfSigned.Export(X509ContentType.Pkcs12),
                null
            );

        // SChannel cannot use an ephemeral private key for TLS.
        const string password = "test-password";
        return X509CertificateLoader.LoadPkcs12(
            selfSigned.Export(X509ContentType.Pkcs12, password),
            password,
            X509KeyStorageFlags.DefaultKeySet
        );
    }

    #endregion

    #region TryGetCertificate Tests

    [Fact]
    public void TryGetCertificate_WithUnknownThumbprint_ReturnsFalse()
    {
        var mockKeyRingProvider = CreateStrictMock<IClientKeyRingProvider>();
        var provider = Track(
            new ClientCertificateProvider(mockKeyRingProvider.Object, TimeProvider)
        );

        Assert.False(provider.TryGetCertificate("UNKNOWN", out var certificate));
        Assert.Null(certificate);
    }

    #endregion

    #region Dispose Tests

    [Fact]
    public void Dispose_WithCachedCertificate_ClearsTheCache()
    {
        var (rsa, certificate) = CreateRsaCertificate();
        var key = KeyFactory.CreateRsa(new KeyMetadata { KeyId = "k1" }, rsa, certificate);
        var provider = CreateProvider(key);
        provider.SelectHttpClientName(CreateRegistration());

        provider.Dispose();

        Assert.False(provider.TryGetCertificate(GetThumbprint(certificate), out _));
    }

    #endregion
}
