// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NCode.Buffers;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Identity.Secrets.Persistence.Options;

namespace NCode.Identity.Secrets.Persistence.Protection;

public class MasterKeyFactoryTests : BaseTests
{
    private static DateTimeOffset Now { get; } = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);

    // The mixed case proves that the row keeps the owner as given while the key and the key check normalize it.
    private static SecretOwner Owner { get; } = SecretOwner.ForTenant("Tenant-A");

    private Mock<IKeyWrapperCatalog> Catalog { get; }
    private FakeTimeProvider TimeProvider { get; } = new(Now);
    private EphemeralKeyWrapper Provider { get; } = new();
    private RecoveryKeyWrapper DisabledRecovery { get; } =
        new(Microsoft.Extensions.Options.Options.Create(new SecretProtectionOptions()));

    public MasterKeyFactoryTests()
    {
        Catalog = CreateStrictMock<IKeyWrapperCatalog>();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisabledRecovery.Dispose();
            Provider.Dispose();
        }

        base.Dispose(disposing);
    }

    private MasterKeyFactory CreateFactory(IRecoveryKeyWrapper recovery) =>
        new(Catalog.Object, recovery, TimeProvider);

    // CreateAsync selects the configured provider.
    private void ExpectCreate() =>
        Catalog.Setup(x => x.GetConfigured()).Returns(Provider).Verifiable();

    // UnwrapAsync looks the provider up by the name that the row records.
    private void ExpectGet(IKeyWrapper provider) =>
        Catalog.Setup(x => x.Get(KeyWrapperNames.Ephemeral)).Returns(provider).Verifiable();

    private static PersistedMasterKey CopyRow(
        PersistedMasterKey row,
        string? ownerId = null,
        int? version = null,
        string? keyCheck = null
    ) =>
        new()
        {
            KeyId = row.KeyId,
            OwnerType = row.OwnerType,
            OwnerId = ownerId ?? row.OwnerId,
            Version = version ?? row.Version,
            CreatedWhen = row.CreatedWhen,
            RootKeyProvider = row.RootKeyProvider,
            RootKeyId = row.RootKeyId,
            RootWrappedKey = row.RootWrappedKey,
            KeyCheck = keyCheck ?? row.KeyCheck,
        };

    private static byte[] CreateRootContext(Guid keyId, SecretOwner owner)
    {
        var context = new byte[SecretProtectionFormat.GetRootContextSize(owner)];
        var written = SecretProtectionFormat.WriteRootContext(keyId, owner, context);

        Assert.Equal(context.Length, written);
        return context;
    }

    private static string ComputeKeyCheck(
        ReadOnlySpan<byte> material,
        Guid keyId,
        SecretOwner owner,
        int version
    )
    {
        var keyCheck = new byte[SecretProtectionFormat.KeyCheckSizeBytes];
        SecretProtectionFormat.ComputeKeyCheck(material, keyId, owner, version, keyCheck);

        return BinaryTextEncoding.EncodeToString(keyCheck, BinaryTextFormat.Base64UrlStrict);
    }

    #region CreateAsync Tests

    [Fact]
    public async Task CreateThenUnwrap_RoundTripsMaterial()
    {
        ExpectCreate();
        ExpectGet(Provider);
        var factory = CreateFactory(DisabledRecovery);

        var created = await factory.CreateAsync(
            Owner,
            version: 1,
            rootKey: null,
            CancellationToken.None
        );
        using var createdKey = created.Key;
        using var unwrapped = await factory.UnwrapAsync(created.Row, CancellationToken.None);

        // A key that is all zeros would also round-trip, so the check against zeros proves that zeroing the temporary
        // material did not touch the key.
        Assert.NotEqual(
            new byte[SecretProtectionFormat.MasterKeySizeBytes],
            createdKey.Material.ToArray()
        );
        Assert.Equal(createdKey.Material.ToArray(), unwrapped.Material.ToArray());
        Assert.Equal(created.Row.KeyId, unwrapped.KeyId);
        Assert.Equal(Owner.Normalize(), unwrapped.Owner);
        Assert.Equal(1, unwrapped.Version);
    }

    [Fact]
    public async Task Create_MapsOwnerVersionAndTimes()
    {
        ExpectCreate();
        var factory = CreateFactory(DisabledRecovery);

        var created = await factory.CreateAsync(
            Owner,
            version: 3,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;
        var row = created.Row;

        Assert.Equal(key.KeyId, row.KeyId);
        Assert.Equal(Owner.OwnerType, row.OwnerType);
        Assert.Equal(Owner.OwnerId, row.OwnerId);
        Assert.Equal(3, row.Version);
        Assert.Equal(Now, row.CreatedWhen);
        Assert.Null(row.RetiredWhen);
        Assert.Equal(ComputeKeyCheck(key.Material, row.KeyId, Owner, version: 3), row.KeyCheck);
    }

    [Fact]
    public async Task Create_RecordsProviderAndRecovery()
    {
        using var recoveryKey = RSA.Create(3072);
        using var recovery = RecoveryKeyWrapper.FromPem(
            recoveryKey.ExportSubjectPublicKeyInfoPem()
        );
        ExpectCreate();
        var factory = CreateFactory(recovery);

        var created = await factory.CreateAsync(
            Owner,
            version: 1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;
        var row = created.Row;
        var context = CreateRootContext(row.KeyId, Owner);
        var probe = await Provider.WrapAsync(
            new byte[SecretProtectionFormat.MasterKeySizeBytes],
            context,
            CancellationToken.None
        );
        var rootDestination = new ArrayBufferWriter<byte>();
        await Provider.UnwrapAsync(
            new WrappedKey
            {
                WrapperName = row.RootKeyProvider,
                KeyId = row.RootKeyId,
                Ciphertext = row.RootWrappedKey,
            },
            context,
            rootDestination,
            CancellationToken.None
        );

        Assert.Equal(KeyWrapperNames.Ephemeral, row.RootKeyProvider);
        Assert.Equal(probe.KeyId, row.RootKeyId);
        Assert.Equal(SecretProtectionFormat.MasterKeySizeBytes, rootDestination.WrittenCount);
        Assert.Equal(key.Material.ToArray(), rootDestination.WrittenSpan.ToArray());
        Assert.Equal(recovery.RecoveryKeyId, row.RecoveryKeyId);
        Assert.NotNull(row.RecoveryWrappedKey);
        var recoveryUnwrapped = recoveryKey.Decrypt(
            BinaryTextEncoding.DecodeToArray(
                row.RecoveryWrappedKey,
                BinaryTextFormat.Base64UrlStrict
            ),
            RSAEncryptionPadding.OaepSHA256
        );
        Assert.Equal(key.Material.ToArray(), recoveryUnwrapped);
    }

    [Fact]
    public async Task Create_RecoveryDisabled_LeavesRecoveryNull()
    {
        ExpectCreate();
        var factory = CreateFactory(DisabledRecovery);

        var created = await factory.CreateAsync(
            Owner,
            version: 1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;

        Assert.Null(created.Row.RecoveryKeyId);
        Assert.Null(created.Row.RecoveryWrappedKey);
    }

    #endregion

    #region UnwrapAsync Tests

    [Fact]
    public async Task Unwrap_KeyCheckForOtherOwner_Throws()
    {
        ExpectCreate();
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            Owner,
            version: 1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;
        var otherRow = CopyRow(created.Row, ownerId: "other-tenant");

        // The provider ignores the context of the other owner, so that the key check is the only defense that remains.
        var originalContext = CreateRootContext(created.Row.KeyId, Owner);
        var provider = CreateStrictMock<IKeyWrapper>();
        provider
            .Setup(x =>
                x.UnwrapAsync(
                    It.IsAny<WrappedKey>(),
                    It.IsAny<ReadOnlyMemory<byte>>(),
                    It.IsAny<IBufferWriter<byte>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    WrappedKey wrapped,
                    ReadOnlyMemory<byte> _,
                    IBufferWriter<byte> destination,
                    CancellationToken token
                ) => Provider.UnwrapAsync(wrapped, originalContext, destination, token)
            )
            .Verifiable();
        ExpectGet(provider.Object);

        var exception = await Assert.ThrowsAsync<CryptographicException>(async () =>
            await factory.UnwrapAsync(otherRow, CancellationToken.None)
        );

        Assert.Contains("key-check", exception.Message);
        Assert.Contains(created.Row.KeyId.ToString(), exception.Message);
        Assert.Contains("other-tenant", exception.Message);
    }

    [Fact]
    public async Task Unwrap_RootContextForOtherOwner_Throws()
    {
        ExpectCreate();
        ExpectGet(Provider);
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            Owner,
            version: 1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;
        var otherRow = CopyRow(created.Row, ownerId: "other-tenant");

        await Assert.ThrowsAnyAsync<CryptographicException>(async () =>
            await factory.UnwrapAsync(otherRow, CancellationToken.None)
        );
    }

    [Fact]
    public async Task Unwrap_OtherVersion_Throws()
    {
        ExpectCreate();
        ExpectGet(Provider);
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            Owner,
            version: 1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;
        var otherRow = CopyRow(created.Row, version: 2);

        var exception = await Assert.ThrowsAsync<CryptographicException>(async () =>
            await factory.UnwrapAsync(otherRow, CancellationToken.None)
        );

        Assert.Contains("key-check", exception.Message);
        Assert.Contains(created.Row.KeyId.ToString(), exception.Message);
        Assert.Contains(Owner.ToString(), exception.Message);
    }

    [Fact]
    public async Task Unwrap_WrongKeyLength_Throws()
    {
        var row = new PersistedMasterKey
        {
            KeyId = Guid.NewGuid(),
            OwnerType = Owner.OwnerType,
            OwnerId = Owner.OwnerId,
            Version = 1,
            CreatedWhen = Now,
            RootKeyProvider = KeyWrapperNames.Ephemeral,
            RootKeyId = "root-key-id",
            RootWrappedKey = "root-wrapped-key",
            KeyCheck = "key-check",
        };
        var expectedContext = CreateRootContext(row.KeyId, Owner);
        var material = RandomNumberGenerator.GetBytes(
            SecretProtectionFormat.MasterKeySizeBytes - 1
        );
        var provider = CreateStrictMock<IKeyWrapper>();
        provider
            .Setup(x =>
                x.UnwrapAsync(
                    It.Is<WrappedKey>(wrapped =>
                        wrapped.WrapperName == KeyWrapperNames.Ephemeral
                        && wrapped.KeyId == "root-key-id"
                        && wrapped.Ciphertext == "root-wrapped-key"
                    ),
                    It.Is<ReadOnlyMemory<byte>>(context =>
                        Enumerable.SequenceEqual(context.ToArray(), expectedContext)
                    ),
                    It.IsAny<IBufferWriter<byte>>(),
                    CancellationToken.None
                )
            )
            .Returns(
                (
                    WrappedKey _,
                    ReadOnlyMemory<byte> _,
                    IBufferWriter<byte> destination,
                    CancellationToken _
                ) =>
                {
                    destination.Write(material);
                    return ValueTask.CompletedTask;
                }
            )
            .Verifiable();
        ExpectGet(provider.Object);
        var factory = CreateFactory(DisabledRecovery);

        var exception = await Assert.ThrowsAsync<CryptographicException>(async () =>
            await factory.UnwrapAsync(row, CancellationToken.None)
        );

        Assert.Contains(row.KeyId.ToString(), exception.Message);
    }

    [Fact]
    public async Task Unwrap_OverlongKey_ThrowsCryptographicException()
    {
        var row = new PersistedMasterKey
        {
            KeyId = Guid.NewGuid(),
            OwnerType = Owner.OwnerType,
            OwnerId = Owner.OwnerId,
            Version = 1,
            CreatedWhen = Now,
            RootKeyProvider = KeyWrapperNames.Ephemeral,
            RootKeyId = "root-key-id",
            RootWrappedKey = "root-wrapped-key",
            KeyCheck = "key-check",
        };
        var material = RandomNumberGenerator.GetBytes(
            SecretProtectionFormat.MasterKeySizeBytes + 1
        );
        var provider = CreateStrictMock<IKeyWrapper>();
        provider
            .Setup(x =>
                x.UnwrapAsync(
                    It.IsAny<WrappedKey>(),
                    It.IsAny<ReadOnlyMemory<byte>>(),
                    It.IsAny<IBufferWriter<byte>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    WrappedKey _,
                    ReadOnlyMemory<byte> _,
                    IBufferWriter<byte> destination,
                    CancellationToken _
                ) =>
                {
                    destination.Write(material);
                    return ValueTask.CompletedTask;
                }
            )
            .Verifiable();
        ExpectGet(provider.Object);
        var factory = CreateFactory(DisabledRecovery);

        var exception = await Assert.ThrowsAsync<CryptographicException>(async () =>
            await factory.UnwrapAsync(row, CancellationToken.None)
        );

        Assert.Contains(row.KeyId.ToString(), exception.Message);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("AAAA")]
    [InlineData("!!!!!!!!!!" + "!!!!!!!!!!" + "!!!!!!!!!!" + "!!!!!!!!!!" + "!!!")]
    public async Task Unwrap_MalformedKeyCheck_Throws(string keyCheck)
    {
        ExpectCreate();
        ExpectGet(Provider);
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            Owner,
            version: 1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;
        var otherRow = CopyRow(created.Row, keyCheck: keyCheck);

        var exception = await Assert.ThrowsAsync<CryptographicException>(async () =>
            await factory.UnwrapAsync(otherRow, CancellationToken.None)
        );

        Assert.Contains("key-check", exception.Message);
    }

    #endregion

    #region UnwrapWithRecovery and Wrap Tests

    [Fact]
    public async Task UnwrapWithRecovery_ARowWithoutARecoveryCopy_Throws()
    {
        using var pair = RSA.Create(3072);
        using var unwrapper = RecoveryKeyUnwrapper.FromPem(pair.ExportPkcs8PrivateKeyPem());
        ExpectCreate();
        var created = await CreateFactory(DisabledRecovery)
            .CreateAsync(Owner.Normalize(), 1, rootKey: null, CancellationToken.None);
        created.Key.Dispose();

        Assert.Throws<CryptographicException>(() =>
            MasterKeyFactory.UnwrapWithRecovery(created.Row, unwrapper)
        );
    }

    [Fact]
    public async Task UnwrapWithRecovery_ARowWithARecoveryCopy_ReturnsTheKey()
    {
        using var pair = RSA.Create(3072);
        using var recovery = RecoveryKeyWrapper.FromPem(pair.ExportSubjectPublicKeyInfoPem());
        using var unwrapper = RecoveryKeyUnwrapper.FromPem(pair.ExportPkcs8PrivateKeyPem());
        ExpectCreate();
        var created = await CreateFactory(recovery)
            .CreateAsync(Owner.Normalize(), 1, rootKey: null, CancellationToken.None);
        created.Key.Dispose();

        using var key = MasterKeyFactory.UnwrapWithRecovery(created.Row, unwrapper);

        Assert.Equal(created.Row.KeyId, key.KeyId);
        Assert.Equal(created.Row.Version, key.Version);
    }

    [Fact]
    public async Task Wrap_WithoutARecoveryKey_ReturnsNoRecoveryCopy()
    {
        ExpectCreate();
        var created = await CreateFactory(DisabledRecovery)
            .CreateAsync(Owner.Normalize(), 1, rootKey: null, CancellationToken.None);
        using var key = created.Key;
        ExpectCreate();

        var wraps = await CreateFactory(DisabledRecovery)
            .WrapAsync(key, rootKey: null, CancellationToken.None);

        Assert.Null(wraps.Recovery);
        Assert.False(wraps.ClearsRecovery);
        Assert.Null(wraps.RootKeyReference);
        Assert.Equal(KeyWrapperNames.Ephemeral, wraps.Root.WrapperName);
    }

    [Fact]
    public async Task Wrap_WithARecoveryKey_ReturnsARecoveryCopy()
    {
        using var pair = RSA.Create(3072);
        using var recovery = RecoveryKeyWrapper.FromPem(pair.ExportSubjectPublicKeyInfoPem());
        ExpectCreate();
        var created = await CreateFactory(recovery)
            .CreateAsync(Owner.Normalize(), 1, rootKey: null, CancellationToken.None);
        using var key = created.Key;
        ExpectCreate();

        var wraps = await CreateFactory(recovery)
            .WrapAsync(key, rootKey: null, CancellationToken.None);

        Assert.NotNull(wraps.Recovery);
        Assert.False(wraps.ClearsRecovery);
    }

    #endregion

    #region Owner Root Key Tests

    private static PersistedOwnerRootKey CreateRootKey(
        string state = OwnerRootKeyStates.Active,
        string reference = "kms://tenant-a/root",
        string? accessIdentity = null,
        SecretOwner? owner = null
    ) =>
        new()
        {
            OwnerType = (owner ?? Owner).OwnerType,
            OwnerId = (owner ?? Owner).OwnerId,
            KeyWrapperName = "fake-kms",
            KeyReference = reference,
            AccessIdentity = accessIdentity,
            State = state,
            CreatedWhen = Now,
            StateChangedWhen = Now,
        };

    [Fact]
    public async Task Create_OwnerRootKeyWithAnAccessIdentity_WrapsThroughTheBindingAndRecordsTheIdentity()
    {
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        var factory = CreateFactory(DisabledRecovery);

        var created = await factory.CreateAsync(
            SecretOwner.ForTenant("Acme"),
            version: 1,
            CreateRootKey(
                accessIdentity: "test-identity-acme",
                owner: SecretOwner.ForTenant("Acme")
            ),
            CancellationToken.None
        );
        using var key = created.Key;

        Assert.Equal("test-identity-acme", created.Row.RootKeyAccessIdentity);
        Assert.Equal("tenant:acme", created.Row.RootKeyAccessBinding);
        Assert.Equal(new KeyAccess("test-identity-acme", "tenant:acme"), fake.LastWrapAccess);
    }

    [Fact]
    public async Task Create_TeamRootKeyWithAnAccessIdentity_WrapsThroughTheTeamsBindingAndRecordsIt()
    {
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        var factory = CreateFactory(DisabledRecovery);

        var created = await factory.CreateAsync(
            SecretOwner.ForTenant("Acme"),
            version: 1,
            CreateRootKey(
                accessIdentity: "test-identity-team",
                owner: new SecretOwner(SecretOwnerTypes.Team, "Team-A")
            ),
            CancellationToken.None
        );
        using var key = created.Key;

        Assert.Equal("test-identity-team", created.Row.RootKeyAccessIdentity);
        Assert.Equal("team:team-a", created.Row.RootKeyAccessBinding);
        Assert.Equal(new KeyAccess("test-identity-team", "team:team-a"), fake.LastWrapAccess);
    }

    [Fact]
    public async Task Create_OwnerRootKeyWithoutAnAccessIdentity_WrapsWithoutAccess()
    {
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        var factory = CreateFactory(DisabledRecovery);

        var created = await factory.CreateAsync(
            Owner.Normalize(),
            version: 1,
            CreateRootKey(),
            CancellationToken.None
        );
        using var key = created.Key;

        Assert.Null(created.Row.RootKeyAccessIdentity);
        Assert.Null(created.Row.RootKeyAccessBinding);
        Assert.Null(fake.LastWrapAccess);
    }

    [Fact]
    public async Task Unwrap_RowWithAnAccessIdentity_UnwrapsThroughTheAccessOverload()
    {
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            SecretOwner.ForTenant("Acme"),
            version: 1,
            CreateRootKey(
                accessIdentity: "test-identity-acme",
                owner: SecretOwner.ForTenant("Acme")
            ),
            CancellationToken.None
        );
        using var createdKey = created.Key;

        using var unwrapped = await factory.UnwrapAsync(created.Row, CancellationToken.None);

        Assert.Equal(createdKey.Material.ToArray(), unwrapped.Material.ToArray());
        Assert.Equal(new KeyAccess("test-identity-acme", "tenant:acme"), fake.LastUnwrapAccess);
    }

    [Fact]
    public async Task Unwrap_RowUnderATeamRootKeyWithAnAccessIdentity_UnwrapsThroughTheTeamsBinding()
    {
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            SecretOwner.ForTenant("Acme"),
            version: 1,
            CreateRootKey(
                accessIdentity: "test-identity-team",
                owner: new SecretOwner(SecretOwnerTypes.Team, "Team-A")
            ),
            CancellationToken.None
        );
        using var createdKey = created.Key;

        using var unwrapped = await factory.UnwrapAsync(created.Row, CancellationToken.None);

        Assert.Equal(createdKey.Material.ToArray(), unwrapped.Material.ToArray());
        Assert.Equal(new KeyAccess("test-identity-team", "team:team-a"), fake.LastUnwrapAccess);
    }

    [Fact]
    public async Task Unwrap_RowWithAnAccessIdentityAndNoBinding_ThrowsCryptographicException()
    {
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            SecretOwner.ForTenant("Acme"),
            version: 1,
            CreateRootKey(
                accessIdentity: "test-identity-acme",
                owner: SecretOwner.ForTenant("Acme")
            ),
            CancellationToken.None
        );
        using var createdKey = created.Key;
        created.Row.RootKeyAccessBinding = null;

        await Assert.ThrowsAsync<CryptographicException>(async () =>
            await factory.UnwrapAsync(created.Row, CancellationToken.None)
        );
    }

    [Fact]
    public async Task Wrap_OwnerRootKeyWithAnAccessIdentity_ReturnsTheIdentity()
    {
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        ExpectCreate();
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            Owner.Normalize(),
            1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;

        var wraps = await factory.WrapAsync(
            key,
            CreateRootKey(accessIdentity: "test-identity-a"),
            CancellationToken.None
        );

        Assert.Equal("test-identity-a", wraps.RootKeyAccessIdentity);
        Assert.Equal("tenant:tenant-a", wraps.RootKeyAccessBinding);
        Assert.Equal(new KeyAccess("test-identity-a", "tenant:tenant-a"), fake.LastWrapAccess);
    }

    [Fact]
    public async Task Create_ActiveOwnerRootKey_WrapsUnderItWithNoRecoveryCopy()
    {
        using var pair = RSA.Create(3072);
        using var recovery = RecoveryKeyWrapper.FromPem(pair.ExportSubjectPublicKeyInfoPem());
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        ExpectGetFake(fake);
        var factory = CreateFactory(recovery);

        var created = await factory.CreateAsync(
            Owner.Normalize(),
            version: 1,
            CreateRootKey(),
            CancellationToken.None
        );
        using var createdKey = created.Key;
        using var unwrapped = await factory.UnwrapAsync(created.Row, CancellationToken.None);

        Assert.Equal("fake-kms", created.Row.RootKeyProvider);
        Assert.Equal("kms://tenant-a/root", created.Row.RootKeyReference);
        Assert.Equal("kms://tenant-a/root/v1", created.Row.RootKeyId);
        Assert.Null(created.Row.RecoveryKeyId);
        Assert.Null(created.Row.RecoveryWrappedKey);
        Assert.Equal(createdKey.Material.ToArray(), unwrapped.Material.ToArray());
    }

    [Theory]
    [InlineData(OwnerRootKeyStates.Unavailable)]
    [InlineData("unknown-state")]
    public async Task Create_UnavailableOwnerRootKey_ThrowsBeforeAnyWrap(string state)
    {
        var factory = CreateFactory(DisabledRecovery);

        var exception = await Assert.ThrowsAsync<OwnerRootKeyUnavailableException>(async () =>
            await factory.CreateAsync(
                Owner.Normalize(),
                version: 1,
                CreateRootKey(state),
                CancellationToken.None
            )
        );

        Assert.Equal(Owner.Normalize(), exception.Owner);
        Assert.IsNotAssignableFrom<CryptographicException>(exception);
    }

    [Fact]
    public async Task Create_RemovingOwnerRootKey_WrapsUnderTheDeploymentRoot()
    {
        ExpectCreate();
        var factory = CreateFactory(DisabledRecovery);

        var created = await factory.CreateAsync(
            Owner.Normalize(),
            version: 1,
            CreateRootKey(OwnerRootKeyStates.Removing),
            CancellationToken.None
        );
        using var key = created.Key;

        Assert.Equal(KeyWrapperNames.Ephemeral, created.Row.RootKeyProvider);
        Assert.Null(created.Row.RootKeyReference);
    }

    [Fact]
    public async Task Wrap_ActiveOwnerRootKey_ClearsTheRecoveryCopy()
    {
        var fake = new FakeReferencedKeyWrapper();
        Catalog.Setup(x => x.GetReferenced("fake-kms")).Returns(fake).Verifiable();
        ExpectCreate();
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            Owner.Normalize(),
            1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;

        var wraps = await factory.WrapAsync(key, CreateRootKey(), CancellationToken.None);

        Assert.True(wraps.ClearsRecovery);
        Assert.Null(wraps.Recovery);
        Assert.Equal("kms://tenant-a/root", wraps.RootKeyReference);
        Assert.Equal("fake-kms", wraps.Root.WrapperName);
    }

    [Fact]
    public async Task Wrap_UnavailableOwnerRootKey_Throws()
    {
        ExpectCreate();
        var factory = CreateFactory(DisabledRecovery);
        var created = await factory.CreateAsync(
            Owner.Normalize(),
            1,
            rootKey: null,
            CancellationToken.None
        );
        using var key = created.Key;

        await Assert.ThrowsAsync<OwnerRootKeyUnavailableException>(async () =>
            await factory.WrapAsync(
                key,
                CreateRootKey(OwnerRootKeyStates.Unavailable),
                CancellationToken.None
            )
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData(OwnerRootKeyStates.Removing)]
    public void Conforms_NoOwnerRootKeyOrOneBeingRemoved_RequiresTheDeploymentRoot(string? state)
    {
        var rootKey = state is null ? null : CreateRootKey(state);

        Assert.True(MasterKeyFactory.Conforms(CreateRow(rootKeyReference: null), rootKey));
        Assert.False(MasterKeyFactory.Conforms(CreateRow("kms://tenant-a/root"), rootKey));
    }

    [Fact]
    public void Conforms_OwnerRootKey_RequiresItsWrapperItsReferenceAndNoRecoveryCopy()
    {
        var rootKey = CreateRootKey();

        Assert.True(MasterKeyFactory.Conforms(CreateRow("kms://tenant-a/root"), rootKey));
        Assert.False(MasterKeyFactory.Conforms(CreateRow(null), rootKey));
        Assert.False(MasterKeyFactory.Conforms(CreateRow("kms://tenant-a/other"), rootKey));
        Assert.False(
            MasterKeyFactory.Conforms(
                CreateRow("kms://tenant-a/root", provider: "other-kms"),
                rootKey
            )
        );

        var withRecovery = CreateRow("kms://tenant-a/root");
        withRecovery.RecoveryKeyId = "recovery";
        withRecovery.RecoveryWrappedKey = "wrapped";
        Assert.False(MasterKeyFactory.Conforms(withRecovery, rootKey));
    }

    [Fact]
    public void Conforms_OwnerRootKeyWithAnAccessIdentity_RequiresTheSameIdentityAndTheKeyOwnersBinding()
    {
        var rootKey = CreateRootKey(accessIdentity: "test-identity-a");

        Assert.True(
            MasterKeyFactory.Conforms(
                CreateRow(
                    "kms://tenant-a/root",
                    accessIdentity: "test-identity-a",
                    accessBinding: "tenant:tenant-a"
                ),
                rootKey
            )
        );
        Assert.False(
            MasterKeyFactory.Conforms(
                CreateRow(
                    "kms://tenant-a/root",
                    accessIdentity: "test-identity-b",
                    accessBinding: "tenant:tenant-a"
                ),
                rootKey
            )
        );
        Assert.False(
            MasterKeyFactory.Conforms(
                CreateRow(
                    "kms://tenant-a/root",
                    accessIdentity: "test-identity-a",
                    accessBinding: "team:team-a"
                ),
                rootKey
            )
        );
        Assert.False(
            MasterKeyFactory.Conforms(
                CreateRow("kms://tenant-a/root", accessIdentity: "test-identity-a"),
                rootKey
            )
        );
        Assert.False(MasterKeyFactory.Conforms(CreateRow("kms://tenant-a/root"), rootKey));
        Assert.False(
            MasterKeyFactory.Conforms(
                CreateRow(
                    "kms://tenant-a/root",
                    accessIdentity: "test-identity-a",
                    accessBinding: "tenant:tenant-a"
                ),
                CreateRootKey()
            )
        );
    }

    [Fact]
    public void Conforms_NoOwnerRootKey_RequiresNoAccessIdentity()
    {
        Assert.False(
            MasterKeyFactory.Conforms(
                CreateRow(rootKeyReference: null, accessIdentity: "test-identity-a"),
                rootKey: null
            )
        );
    }

    [Fact]
    public void IsUnderKey_OwnerRootKey_IgnoresTheAccessIdentity()
    {
        var rootKey = CreateRootKey(accessIdentity: "test-identity-a");

        Assert.True(
            MasterKeyFactory.IsUnderKey(
                CreateRow("kms://tenant-a/root", accessIdentity: "test-identity-b"),
                rootKey
            )
        );
        Assert.True(MasterKeyFactory.IsUnderKey(CreateRow("kms://tenant-a/root"), rootKey));
        Assert.False(MasterKeyFactory.IsUnderKey(CreateRow("kms://tenant-a/other"), rootKey));
        Assert.False(
            MasterKeyFactory.IsUnderKey(
                CreateRow("kms://tenant-a/root", provider: "other-kms"),
                rootKey
            )
        );
        Assert.False(MasterKeyFactory.IsUnderKey(CreateRow(null), rootKey));
        Assert.False(MasterKeyFactory.IsUnderKey(CreateRow("kms://tenant-a/root"), null));
        Assert.False(
            MasterKeyFactory.IsUnderKey(
                CreateRow("kms://tenant-a/root"),
                CreateRootKey(OwnerRootKeyStates.Removing)
            )
        );
    }

    [Fact]
    public void IsWrappedByKey_OwnerRootKey_IgnoresTheStateAndTheAccessIdentity()
    {
        var removing = CreateRootKey(
            OwnerRootKeyStates.Removing,
            accessIdentity: "test-identity-a"
        );

        Assert.True(
            MasterKeyFactory.IsWrappedByKey(
                CreateRow("kms://tenant-a/root", accessIdentity: "test-identity-b"),
                removing
            )
        );
        Assert.True(
            MasterKeyFactory.IsWrappedByKey(CreateRow("kms://tenant-a/root"), CreateRootKey())
        );
        Assert.False(MasterKeyFactory.IsWrappedByKey(CreateRow("kms://tenant-a/other"), removing));
        Assert.False(
            MasterKeyFactory.IsWrappedByKey(
                CreateRow("kms://tenant-a/root", provider: "other-kms"),
                removing
            )
        );
        Assert.False(MasterKeyFactory.IsWrappedByKey(CreateRow(null), removing));
        Assert.False(MasterKeyFactory.IsUnderKey(CreateRow("kms://tenant-a/root"), removing));
    }

    [Theory]
    [InlineData(OwnerRootKeyStates.Active, true)]
    [InlineData(OwnerRootKeyStates.Unavailable, true)]
    [InlineData("unknown-state", true)]
    [InlineData(OwnerRootKeyStates.Removing, false)]
    public void IsOwnerRooted_ByState_IsFalseOnlyWhileRemoving(string state, bool expected)
    {
        Assert.Equal(expected, MasterKeyFactory.IsOwnerRooted(CreateRootKey(state)));
        Assert.False(MasterKeyFactory.IsOwnerRooted(null));
    }

    private static PersistedMasterKey CreateRow(
        string? rootKeyReference,
        string provider = "fake-kms",
        string? accessIdentity = null,
        string? accessBinding = null
    ) =>
        new()
        {
            KeyId = Guid.NewGuid(),
            OwnerType = Owner.OwnerType,
            OwnerId = Owner.OwnerId,
            Version = 1,
            CreatedWhen = Now,
            RootKeyProvider = provider,
            RootKeyId = "id",
            RootKeyReference = rootKeyReference,
            RootKeyAccessIdentity = accessIdentity,
            RootKeyAccessBinding = accessBinding,
            RootWrappedKey = "wrapped",
            KeyCheck = "check",
        };

    private void ExpectGetFake(IKeyWrapper provider) =>
        Catalog.Setup(x => x.Get("fake-kms")).Returns(provider).Verifiable();

    #endregion
}
