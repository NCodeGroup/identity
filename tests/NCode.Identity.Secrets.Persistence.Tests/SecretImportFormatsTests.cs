// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Moq;
using NCode.Secrets.KeyMaterial;
using NCode.Secrets.KeyTypes;

namespace NCode.Identity.Secrets.Persistence;

public class SecretImportFormatsTests : BaseTests
{
    private Mock<ISecretKeyTypeDescriptor> CreateDescriptor()
    {
        var mockDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockDescriptor
            .Setup(x => x.PublicKeyImportFormats)
            .Returns([SecretKeyImportFormats.Pem, SecretKeyImportFormats.Certificate])
            .Verifiable();
        return mockDescriptor;
    }

    #region GetPublicKeyImportFormats Tests

    [Fact]
    public void GetPublicKeyImportFormats_WithAJsonWebKeyProjection_LeadsWithJwk()
    {
        var mockDescriptor = CreateDescriptor();

        var formats = SecretImportFormats.GetPublicKeyImportFormats(mockDescriptor.Object, true);

        Assert.Equal(
            [
                SecretImportFormats.Jwk,
                SecretKeyImportFormats.Pem,
                SecretKeyImportFormats.Certificate,
            ],
            formats
        );
    }

    [Fact]
    public void GetPublicKeyImportFormats_WithoutAJsonWebKeyProjection_ReturnsTheDescriptorsFormats()
    {
        var mockDescriptor = CreateDescriptor();

        var formats = SecretImportFormats.GetPublicKeyImportFormats(mockDescriptor.Object, false);

        Assert.Equal([SecretKeyImportFormats.Pem, SecretKeyImportFormats.Certificate], formats);
    }

    [Fact]
    public void GetPublicKeyImportFormats_WhenTheDescriptorIsNull_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            "descriptor",
            () => SecretImportFormats.GetPublicKeyImportFormats(null!, true)
        );
    }

    #endregion
}
