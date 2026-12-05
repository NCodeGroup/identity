// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Google.Cloud.Kms.V1;
using Moq;
using NCode.Identity.Secrets.GoogleCloudKms.Facades;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Jose.Secrets.GoogleCloudKms.Facades;
using Xunit;

namespace NCode.Identity.Secrets.GoogleCloudKms.Tests.Facades;

public class DefaultGoogleCloudKmsKeyAccessClientFactoryTests : BaseTests
{
    private const string ServiceAccount = "kms-root@tenant-project.iam.gserviceaccount.com";

    private const string OtherServiceAccount = "kms-root@other-project.iam.gserviceaccount.com";

    private Mock<IGoogleCloudKmsClientFactory> ClientFactory { get; }

    private Mock<DefaultGoogleCloudKmsKeyAccessClientFactory> Mock { get; }

    public DefaultGoogleCloudKmsKeyAccessClientFactoryTests()
    {
        ClientFactory = CreateStrictMock<IGoogleCloudKmsClientFactory>();
        Mock = CreatePartialMock<DefaultGoogleCloudKmsKeyAccessClientFactory>(
            ClientFactory.Object,
            TimeProvider.System
        );
    }

    private KeyManagementServiceClient CreateTestClient() =>
        CreateStrictMock<KeyManagementServiceClient>().Object;

    // The client that the operation receives, which the factory hands out for the access.
    private static async ValueTask<KeyManagementServiceClient> GetClientAsync(
        DefaultGoogleCloudKmsKeyAccessClientFactory factory,
        KeyAccess? access,
        CancellationToken cancellationToken
    ) =>
        await factory.ExecuteAsync(
            access,
            (client, _) => ValueTask.FromResult(client),
            cancellationToken
        );

    #region ExecuteAsync Tests

    [Fact]
    public async Task ExecuteAsync_NullAccess_RunsTheOperationWithTheProvidersClient()
    {
        ClientFactory
            .Setup(x =>
                x.ExecuteAsync(
                    It.IsAny<Func<KeyManagementServiceClient, CancellationToken, ValueTask<int>>>(),
                    CancellationToken.None
                )
            )
            .ReturnsAsync(42)
            .Verifiable();
        using var factory = Mock.Object;

        var result = await factory.ExecuteAsync(
            access: null,
            (_, _) => ValueTask.FromResult(42),
            CancellationToken.None
        );

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task ExecuteAsync_SameServiceAccount_RunsOperationsWithTheSameClient()
    {
        var client = CreateTestClient();
        Mock.Setup(x =>
                x.CreateImpersonatedClientAsync(
                    It.Is<KeyAccess>(a => a.Identity == ServiceAccount),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(client)
            .Verifiable(Times.Once());
        using var factory = Mock.Object;

        var first = await GetClientAsync(
            factory,
            new KeyAccess(ServiceAccount, "tenant:acme"),
            CancellationToken.None
        );
        var second = await GetClientAsync(
            factory,
            new KeyAccess(ServiceAccount, "tenant:other"),
            CancellationToken.None
        );

        Assert.Same(client, first);
        Assert.Same(client, second);
    }

    [Fact]
    public async Task ExecuteAsync_DifferentServiceAccounts_RunsOperationsWithDifferentClients()
    {
        var client = CreateTestClient();
        var otherClient = CreateTestClient();
        Mock.Setup(x =>
                x.CreateImpersonatedClientAsync(
                    It.Is<KeyAccess>(a => a.Identity == ServiceAccount),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(client)
            .Verifiable(Times.Once());
        Mock.Setup(x =>
                x.CreateImpersonatedClientAsync(
                    It.Is<KeyAccess>(a => a.Identity == OtherServiceAccount),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(otherClient)
            .Verifiable(Times.Once());
        using var factory = Mock.Object;

        var first = await GetClientAsync(
            factory,
            new KeyAccess(ServiceAccount, "tenant:acme"),
            CancellationToken.None
        );
        var second = await GetClientAsync(
            factory,
            new KeyAccess(OtherServiceAccount, "tenant:acme"),
            CancellationToken.None
        );

        Assert.Same(client, first);
        Assert.Same(otherClient, second);
        Assert.NotSame(first, second);
    }

    [Fact]
    public async Task ExecuteAsync_ClientCreationFails_CreatesTheClientAgainOnTheNextCall()
    {
        var client = CreateTestClient();
        var failure = new InvalidOperationException("The service account cannot be impersonated.");
        Mock.SetupSequence(x =>
                x.CreateImpersonatedClientAsync(
                    It.IsAny<KeyAccess>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Throws(failure)
            .ReturnsAsync(client);
        using var factory = Mock.Object;
        var access = new KeyAccess(ServiceAccount, "tenant:acme");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            GetClientAsync(factory, access, CancellationToken.None).AsTask()
        );
        var result = await GetClientAsync(factory, access, CancellationToken.None);

        Assert.Same(failure, exception);
        Assert.Same(client, result);
        Mock.Verify(
            x =>
                x.CreateImpersonatedClientAsync(
                    It.IsAny<KeyAccess>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Exactly(2)
        );
    }

    [Fact]
    public async Task ExecuteAsync_NullOperation_Throws()
    {
        using var factory = Mock.Object;

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            factory.ExecuteAsync<int>(access: null, null!, CancellationToken.None).AsTask()
        );
    }

    #endregion
}
