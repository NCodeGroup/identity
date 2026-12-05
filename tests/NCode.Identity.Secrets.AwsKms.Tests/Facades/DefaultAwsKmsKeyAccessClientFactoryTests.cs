// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Amazon.KeyManagementService;
using Amazon.Runtime;
using Moq;
using NCode.Identity.Secrets.AwsKms.Facades;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Jose.Secrets.AwsKms.Facades;
using Xunit;

namespace NCode.Identity.Secrets.AwsKms.Tests.Facades;

public class DefaultAwsKmsKeyAccessClientFactoryTests : BaseTests
{
    private const string Region = "us-west-2";

    private const string OtherRegion = "eu-central-1";

    private const string RoleArn = "arn:aws:iam::444455556666:role/ncode-identity-tenant-root";

    private const string OtherRoleArn = "arn:aws:iam::444455556666:role/ncode-identity-other-root";

    private Mock<IAwsKmsClientFactory> ClientFactory { get; }

    private Mock<DefaultAwsKmsKeyAccessClientFactory> Mock { get; }

    public DefaultAwsKmsKeyAccessClientFactoryTests()
    {
        ClientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        Mock = CreatePartialMock<DefaultAwsKmsKeyAccessClientFactory>(
            ClientFactory.Object,
            TimeProvider.System
        );
    }

    // Builds a client of an assumed role without any network call.
    private static AssumedRoleKmsClient CreateTestClient(string region)
    {
        var source = new BasicAWSCredentials("AKIDEXAMPLE", "secret");
        var credentials = new AssumeRoleAWSCredentials(
            source,
            RoleArn,
            "test",
            new AssumeRoleAWSCredentialsOptions()
        );
        var config = AwsKmsClientConfiguration.Create(region);
        var client = new AmazonKeyManagementServiceClient(credentials, config);
        return new AssumedRoleKmsClient(client, credentials);
    }

    // The client that the operation receives, which the factory hands out for the region and access.
    private static async ValueTask<IAmazonKeyManagementService> GetClientAsync(
        DefaultAwsKmsKeyAccessClientFactory factory,
        string region,
        KeyAccess? access,
        CancellationToken cancellationToken
    ) =>
        await factory.ExecuteAsync(
            region,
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
                    Region,
                    It.IsAny<
                        Func<IAmazonKeyManagementService, CancellationToken, ValueTask<int>>
                    >(),
                    CancellationToken.None
                )
            )
            .ReturnsAsync(42)
            .Verifiable();
        using var factory = Mock.Object;

        var result = await factory.ExecuteAsync(
            Region,
            access: null,
            (_, _) => ValueTask.FromResult(42),
            CancellationToken.None
        );

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task ExecuteAsync_SameRegionIdentityAndBinding_RunsOperationsWithTheSameClient()
    {
        var assumed = CreateTestClient(Region);
        Mock.Setup(x => x.CreateAssumedRoleClient(Region, new KeyAccess(RoleArn, "tenant:acme")))
            .Returns(assumed)
            .Verifiable(Times.Once());
        using var factory = Mock.Object;

        var first = await GetClientAsync(
            factory,
            Region,
            new KeyAccess(RoleArn, "tenant:acme"),
            CancellationToken.None
        );
        var second = await GetClientAsync(
            factory,
            Region,
            new KeyAccess(RoleArn, "tenant:acme"),
            CancellationToken.None
        );

        Assert.Same(assumed.Client, first);
        Assert.Same(first, second);
    }

    [Fact]
    public async Task ExecuteAsync_DifferentRegionIdentityOrBinding_RunsOperationsWithDifferentClients()
    {
        var baseline = CreateTestClient(Region);
        var byRegion = CreateTestClient(OtherRegion);
        var byIdentity = CreateTestClient(Region);
        var byBinding = CreateTestClient(Region);
        Mock.Setup(x => x.CreateAssumedRoleClient(Region, new KeyAccess(RoleArn, "tenant:acme")))
            .Returns(baseline)
            .Verifiable(Times.Once());
        Mock.Setup(x =>
                x.CreateAssumedRoleClient(OtherRegion, new KeyAccess(RoleArn, "tenant:acme"))
            )
            .Returns(byRegion)
            .Verifiable(Times.Once());
        Mock.Setup(x =>
                x.CreateAssumedRoleClient(Region, new KeyAccess(OtherRoleArn, "tenant:acme"))
            )
            .Returns(byIdentity)
            .Verifiable(Times.Once());
        Mock.Setup(x => x.CreateAssumedRoleClient(Region, new KeyAccess(RoleArn, "tenant:other")))
            .Returns(byBinding)
            .Verifiable(Times.Once());
        using var factory = Mock.Object;

        var first = await GetClientAsync(
            factory,
            Region,
            new KeyAccess(RoleArn, "tenant:acme"),
            CancellationToken.None
        );
        var second = await GetClientAsync(
            factory,
            OtherRegion,
            new KeyAccess(RoleArn, "tenant:acme"),
            CancellationToken.None
        );
        var third = await GetClientAsync(
            factory,
            Region,
            new KeyAccess(OtherRoleArn, "tenant:acme"),
            CancellationToken.None
        );
        var fourth = await GetClientAsync(
            factory,
            Region,
            new KeyAccess(RoleArn, "tenant:other"),
            CancellationToken.None
        );

        Assert.Same(baseline.Client, first);
        Assert.Same(byRegion.Client, second);
        Assert.Same(byIdentity.Client, third);
        Assert.Same(byBinding.Client, fourth);
    }

    [Fact]
    public async Task ExecuteAsync_OperationFailsForAnotherAccess_KeepsTheClientOfTheAccess()
    {
        var assumed = CreateTestClient(Region);
        var access = new KeyAccess(RoleArn, "tenant:acme");
        var otherAccess = new KeyAccess(OtherRoleArn, "tenant:acme");
        Mock.Setup(x => x.CreateAssumedRoleClient(Region, access))
            .Returns(assumed)
            .Verifiable(Times.Once());
        Mock.Setup(x => x.CreateAssumedRoleClient(Region, otherAccess))
            .Returns(CreateTestClient(Region))
            .Verifiable(Times.Once());
        using var factory = Mock.Object;
        var failure = new InvalidOperationException("The role cannot be assumed.");
        var before = await GetClientAsync(factory, Region, access, CancellationToken.None);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            factory
                .ExecuteAsync<int>(
                    Region,
                    otherAccess,
                    (_, _) => throw failure,
                    CancellationToken.None
                )
                .AsTask()
        );
        var after = await GetClientAsync(factory, Region, access, CancellationToken.None);

        Assert.Same(failure, exception);
        Assert.Same(before, after);
    }

    [Fact]
    public async Task ExecuteAsync_NullOperation_Throws()
    {
        using var factory = Mock.Object;

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            factory.ExecuteAsync<int>(Region, access: null, null!, CancellationToken.None).AsTask()
        );
    }

    #endregion
}
