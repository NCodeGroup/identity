// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.OpenId.Accounts.Credentials;
using NCode.Identity.OpenId.Accounts.DataContracts;
using NCode.Identity.OpenId.Accounts.Stores;
using NCode.Identity.OpenId.Persistence.EntityFramework.Core.Entities;
using NCode.Identity.Persistence;
using NCode.Identity.Persistence.Stores;

namespace NCode.Identity.OpenId.Persistence.EntityFramework.Accounts.Stores;

public sealed class LocalAccountStoreTests : IDisposable
{
    private const string TenantId = "tenant-1";
    private const string ConnectionId = "tenant-1-local";
    private const string OtherConnectionId = "tenant-1-other";

    private static Func<string, CancellationToken, ValueTask<bool>> NotRefused { get; } =
        static (_, _) => ValueTask.FromResult(false);

    private ServiceProvider Provider { get; }
    private OpenIdDbContext DbContext { get; }
    private IDisposable TenantScope { get; }
    private LocalAccountStore Store { get; }
    private PlainPasswordHasher Hasher { get; } = new();

    public LocalAccountStoreTests()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddTestOpenIdDbContext(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
        );

        Provider = serviceCollection.BuildServiceProvider();
        DbContext = Provider.GetRequiredService<OpenIdDbContext>();
        var keyGenerator = Provider.GetRequiredService<ISurrogateKeyGenerator>();
        DbContext.SeedTenant(keyGenerator, TenantId);
        TenantScope = Provider.GetRequiredService<TestAmbientTenantAccessor>().BeginScope(TenantId);
        Store = new LocalAccountStore(
            Mock.Of<IStoreProvider>(),
            keyGenerator,
            TestPageCursorProtector.Instance,
            Mock.Of<IPasswordHasher>(),
            DbContext
        );
    }

    public void Dispose()
    {
        TenantScope.Dispose();
        DbContext.Dispose();
        Provider.Dispose();
    }

    #region Helpers

    private static PersistedLocalAccount CreateAccount(
        string localAccountId,
        string userName,
        string? email = null,
        bool isEnabled = true,
        string connectionId = ConnectionId,
        params PersistedLocalAccountClaim[] claims
    ) =>
        new()
        {
            TenantId = TenantId,
            ConnectionId = connectionId,
            LocalAccountId = localAccountId,
            UserName = userName,
            DisplayName = "Alice Example",
            Email = email,
            EmailVerified = false,
            SecurityStamp = "stamp",
            IsEnabled = isEnabled,
            Claims = claims,
            ConcurrencyToken = string.Empty,
        };

    private async ValueTask AddAndDetachAsync(
        PersistedLocalAccount account,
        CancellationToken cancellationToken
    )
    {
        await Store.AddAsync(account, password: null, cancellationToken);
        await DbContext.SaveChangesAsync(cancellationToken);
        DbContext.ChangeTracker.Clear();
    }

    private LocalAccountStore CreateStoreWithPasswords() =>
        new(
            Mock.Of<IStoreProvider>(),
            Provider.GetRequiredService<ISurrogateKeyGenerator>(),
            TestPageCursorProtector.Instance,
            Hasher,
            DbContext
        );

    private async ValueTask AddWithPasswordAndDetachAsync(
        LocalAccountStore store,
        PersistedLocalAccount account,
        string password,
        CancellationToken cancellationToken
    )
    {
        await store.AddAsync(account, SecureEncoding.UTF8.GetBytes(password), cancellationToken);
        await DbContext.SaveChangesAsync(cancellationToken);
        DbContext.ChangeTracker.Clear();
    }

    private sealed class PlainPasswordHasher : IPasswordHasher
    {
        public string DummyPasswordHash { get; set; } = "plain:dummy";

        public List<string> VerifiedHashes { get; } = [];

        public string HashPassword(ReadOnlySpan<byte> password) =>
            "plain:" + BinaryTextEncoding.EncodeToString(password, BinaryTextFormat.Base64);

        public PasswordVerificationResult VerifyHashedPassword(
            string hashedPassword,
            ReadOnlySpan<byte> password
        )
        {
            VerifiedHashes.Add(hashedPassword);
            return string.Equals(hashedPassword, HashPassword(password), StringComparison.Ordinal)
                ? PasswordVerificationResult.Success
                : PasswordVerificationResult.Failed;
        }
    }

    #endregion

    #region AddAsync Tests

    [Fact]
    public async Task AddAsync_WhenPersisted_RoundTripsById()
    {
        await AddAndDetachAsync(
            CreateAccount("account-1", "alice", email: "alice@example.com"),
            CancellationToken.None
        );

        var loaded = await Store.GetByIdOrDefaultAsync("account-1", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("account-1", loaded.LocalAccountId);
        Assert.Equal("alice", loaded.UserName);
        Assert.Equal("alice@example.com", loaded.Email);
        Assert.True(loaded.IsEnabled);
        Assert.NotEmpty(loaded.ConcurrencyToken);
    }

    [Fact]
    public async Task AddAsync_ThenGetById_ReturnsTheDisplayName()
    {
        await AddAndDetachAsync(CreateAccount("account-1", "alice"), CancellationToken.None);

        var loaded = await Store.GetByIdOrDefaultAsync("account-1", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("Alice Example", loaded.DisplayName);
    }

    [Fact]
    public async Task AddAsync_WhenPersisted_StampsOwningTenant()
    {
        await AddAndDetachAsync(CreateAccount("account-1", "alice"), CancellationToken.None);

        var loaded = await Store.GetByIdOrDefaultAsync("account-1", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(TenantId, loaded.TenantId);
    }

    [Fact]
    public async Task AddAsync_WhenClaimsPresent_PersistsAndMapsClaims()
    {
        await AddAndDetachAsync(
            CreateAccount(
                "account-1",
                "alice",
                claims: new PersistedLocalAccountClaim { Type = "role", Value = "admin" }
            ),
            CancellationToken.None
        );

        var loaded = await Store.GetByIdOrDefaultAsync("account-1", CancellationToken.None);

        Assert.NotNull(loaded);
        var claim = Assert.Single(loaded.Claims);
        Assert.Equal("role", claim.Type);
        Assert.Equal("admin", claim.Value);
    }

    #endregion

    #region GetByIdOrDefaultAsync Tests

    [Fact]
    public async Task GetByIdOrDefaultAsync_WhenCaseDiffers_IsCaseInsensitive()
    {
        await AddAndDetachAsync(CreateAccount("Account-1", "alice"), CancellationToken.None);

        var loaded = await Store.GetByIdOrDefaultAsync("account-1", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("Account-1", loaded.LocalAccountId);
    }

    [Fact]
    public async Task GetByIdOrDefaultAsync_WhenMissing_ReturnsNull()
    {
        var loaded = await Store.GetByIdOrDefaultAsync("missing", CancellationToken.None);

        Assert.Null(loaded);
    }

    #endregion

    #region GetByUserNameOrDefaultAsync Tests

    [Fact]
    public async Task GetByUserNameOrDefaultAsync_WhenCaseDiffers_IsCaseInsensitive()
    {
        await AddAndDetachAsync(CreateAccount("account-1", "Alice"), CancellationToken.None);

        var loaded = await Store.GetByUserNameOrDefaultAsync(
            ConnectionId,
            "alice",
            CancellationToken.None
        );

        Assert.NotNull(loaded);
        Assert.Equal("Alice", loaded.UserName);
    }

    [Fact]
    public async Task GetByUserNameOrDefaultAsync_WhenMissing_ReturnsNull()
    {
        var loaded = await Store.GetByUserNameOrDefaultAsync(
            ConnectionId,
            "nobody",
            CancellationToken.None
        );

        Assert.Null(loaded);
    }

    #endregion

    #region GetNamesByIdsAsync Tests

    [Fact]
    public async Task GetNamesByIdsAsync_WhenSomeIdentifiersMatch_ReturnsTheirNames()
    {
        var seeded1 = CreateAccount("account-1", "alice");
        await AddAndDetachAsync(seeded1, CancellationToken.None);
        var seeded2 = CreateAccount("account-2", "bob");
        await AddAndDetachAsync(seeded2, CancellationToken.None);
        var seeded3 = CreateAccount("account-3", "carol");
        await AddAndDetachAsync(seeded3, CancellationToken.None);
        var query = new[] { "account-1", "account-2", "missing" };

        var names = await Store.GetNamesByIdsAsync(query, CancellationToken.None);

        var ordered = names.OrderBy(name => name.LocalAccountId, StringComparer.Ordinal).ToList();
        Assert.Equal(2, ordered.Count);
        Assert.Equal("account-1", ordered[0].LocalAccountId);
        Assert.Equal(ConnectionId, ordered[0].ConnectionId);
        Assert.Equal("alice", ordered[0].UserName);
        Assert.Equal("Alice Example", ordered[0].DisplayName);
        Assert.Equal("account-2", ordered[1].LocalAccountId);
        Assert.Equal("bob", ordered[1].UserName);
        Assert.Equal("Alice Example", ordered[1].DisplayName);
    }

    [Fact]
    public async Task GetNamesByIdsAsync_WhenCaseDiffers_IsCaseInsensitive()
    {
        var seeded1 = CreateAccount("Account-1", "alice");
        await AddAndDetachAsync(seeded1, CancellationToken.None);
        var query = new[] { "account-1" };

        var names = await Store.GetNamesByIdsAsync(query, CancellationToken.None);

        var name = Assert.Single(names);
        Assert.Equal("Account-1", name.LocalAccountId);
    }

    [Fact]
    public async Task GetNamesByIdsAsync_WhenNoIdentifiers_ReturnsNone()
    {
        var query = Array.Empty<string>();

        var names = await Store.GetNamesByIdsAsync(query, CancellationToken.None);

        Assert.Empty(names);
    }

    #endregion

    #region GetNamesByUserNamesAsync Tests

    [Fact]
    public async Task GetNamesByUserNamesAsync_WhenSomeUserNamesMatch_ReturnsTheirNames()
    {
        var seeded1 = CreateAccount("account-1", "alice");
        await AddAndDetachAsync(seeded1, CancellationToken.None);
        var seeded2 = CreateAccount("account-2", "bob");
        await AddAndDetachAsync(seeded2, CancellationToken.None);
        var seeded3 = CreateAccount("account-3", "carol");
        await AddAndDetachAsync(seeded3, CancellationToken.None);
        var query = new[] { "alice", "bob", "nobody" };

        var names = await Store.GetNamesByUserNamesAsync(
            ConnectionId,
            query,
            CancellationToken.None
        );

        var ordered = names.OrderBy(name => name.LocalAccountId, StringComparer.Ordinal).ToList();
        Assert.Equal(2, ordered.Count);
        Assert.Equal("account-1", ordered[0].LocalAccountId);
        Assert.Equal(ConnectionId, ordered[0].ConnectionId);
        Assert.Equal("alice", ordered[0].UserName);
        Assert.Equal("Alice Example", ordered[0].DisplayName);
        Assert.Equal("account-2", ordered[1].LocalAccountId);
        Assert.Equal("bob", ordered[1].UserName);
        Assert.Equal("Alice Example", ordered[1].DisplayName);
    }

    [Fact]
    public async Task GetNamesByUserNamesAsync_WhenCaseDiffers_IsCaseInsensitive()
    {
        var seeded1 = CreateAccount("account-1", "Alice");
        await AddAndDetachAsync(seeded1, CancellationToken.None);
        var query = new[] { "alice" };

        var names = await Store.GetNamesByUserNamesAsync(
            ConnectionId,
            query,
            CancellationToken.None
        );

        var name = Assert.Single(names);
        Assert.Equal("Alice", name.UserName);
    }

    [Fact]
    public async Task GetNamesByUserNamesAsync_WhenTheUserNameBelongsToAnotherConnection_ReturnsNone()
    {
        var keyGenerator = Provider.GetRequiredService<ISurrogateKeyGenerator>();
        var tenant = await DbContext.Set<TenantEntity>().SingleAsync();
        DbContext.SeedConnection(keyGenerator, tenant, OtherConnectionId, "other");
        var seeded = CreateAccount("account-1", "alice", connectionId: OtherConnectionId);
        await AddAndDetachAsync(seeded, CancellationToken.None);
        var query = new[] { "alice" };

        var names = await Store.GetNamesByUserNamesAsync(
            ConnectionId,
            query,
            CancellationToken.None
        );

        Assert.Empty(names);
    }

    [Fact]
    public async Task GetNamesByUserNamesAsync_WhenNoUserNames_ReturnsNone()
    {
        var query = Array.Empty<string>();

        var names = await Store.GetNamesByUserNamesAsync(
            ConnectionId,
            query,
            CancellationToken.None
        );

        Assert.Empty(names);
    }

    #endregion

    #region VerifyCredentialAsync Tests

    [Fact]
    public async Task VerifyCredentialAsync_WhenTheAccountIsDisabled_ReturnsTheAccount()
    {
        var store = CreateStoreWithPasswords();
        await AddWithPasswordAndDetachAsync(
            store,
            CreateAccount("account-1", "alice", isEnabled: false),
            "secret",
            CancellationToken.None
        );

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "alice" },
            SecureEncoding.UTF8.GetBytes("secret"),
            NotRefused,
            CancellationToken.None
        );

        Assert.True(result.IsVerified);
        Assert.Equal("account-1", result.Account.LocalAccountId);
        Assert.False(result.Account.IsEnabled);
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenThePasswordIsWrong_ReturnsNull()
    {
        var store = CreateStoreWithPasswords();
        await AddWithPasswordAndDetachAsync(
            store,
            CreateAccount("account-1", "alice", isEnabled: false),
            "secret",
            CancellationToken.None
        );

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "alice" },
            SecureEncoding.UTF8.GetBytes("wrong"),
            NotRefused,
            CancellationToken.None
        );

        Assert.Null(result.Account);
        Assert.NotEqual("plain:dummy", Assert.Single(Hasher.VerifiedHashes));
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenTheAccountHasNoPassword_VerifiesAgainstTheDummyHash()
    {
        var store = CreateStoreWithPasswords();
        await AddAndDetachAsync(CreateAccount("account-1", "alice"), CancellationToken.None);

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "alice" },
            SecureEncoding.UTF8.GetBytes("secret"),
            NotRefused,
            CancellationToken.None
        );

        Assert.Null(result.Account);
        Assert.Equal("plain:dummy", Assert.Single(Hasher.VerifiedHashes));
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenNoAccountHasTheUserName_VerifiesAgainstTheDummyHash()
    {
        var store = CreateStoreWithPasswords();

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "nobody" },
            SecureEncoding.UTF8.GetBytes("secret"),
            NotRefused,
            CancellationToken.None
        );

        Assert.Null(result.Account);
        Assert.Equal("plain:dummy", Assert.Single(Hasher.VerifiedHashes));
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenTheDummyHashMatches_ReturnsNull()
    {
        Hasher.DummyPasswordHash = Hasher.HashPassword("secret"u8);
        var store = CreateStoreWithPasswords();

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "nobody" },
            SecureEncoding.UTF8.GetBytes("secret"),
            NotRefused,
            CancellationToken.None
        );

        Assert.Null(result.Account);
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenTheAccountHasNoPasswordAndTheDummyHashMatches_ReturnsNull()
    {
        Hasher.DummyPasswordHash = Hasher.HashPassword("secret"u8);
        var store = CreateStoreWithPasswords();
        await AddAndDetachAsync(CreateAccount("account-1", "alice"), CancellationToken.None);

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "alice" },
            SecureEncoding.UTF8.GetBytes("secret"),
            NotRefused,
            CancellationToken.None
        );

        Assert.Null(result.Account);
        Assert.Equal(Hasher.DummyPasswordHash, Assert.Single(Hasher.VerifiedHashes));
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenTheGateRefuses_VerifiesTheDummyHashInsteadOfTheStoredHash()
    {
        var store = CreateStoreWithPasswords();
        await AddWithPasswordAndDetachAsync(
            store,
            CreateAccount("account-1", "alice"),
            "secret",
            CancellationToken.None
        );

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "alice" },
            SecureEncoding.UTF8.GetBytes("secret"),
            static (_, _) => ValueTask.FromResult(true),
            CancellationToken.None
        );

        Assert.True(result.IsRefused);
        Assert.Null(result.Account);
        Assert.Equal("plain:dummy", Assert.Single(Hasher.VerifiedHashes));
        Assert.Equal(LocalAccountAttemptKeys.ForAccount("account-1"), result.AccountKey);
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenTheCaseDiffers_AsksTheGateAboutTheAccountId()
    {
        var store = CreateStoreWithPasswords();
        await AddWithPasswordAndDetachAsync(
            store,
            CreateAccount("account-1", "Alice"),
            "secret",
            CancellationToken.None
        );
        var askedUserNames = new List<string>();

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "ALICE" },
            SecureEncoding.UTF8.GetBytes("secret"),
            (userName, _) =>
            {
                askedUserNames.Add(userName);
                return ValueTask.FromResult(false);
            },
            CancellationToken.None
        );

        Assert.Equal(
            LocalAccountAttemptKeys.ForAccount("account-1"),
            Assert.Single(askedUserNames)
        );
        Assert.Equal(LocalAccountAttemptKeys.ForAccount("account-1"), result.AccountKey);
        Assert.True(result.IsVerified);
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenNoAccountHasTheUserName_AsksTheGateAboutTheSubmittedUserName()
    {
        var store = CreateStoreWithPasswords();
        var askedUserNames = new List<string>();

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier { ConnectionId = ConnectionId, UserName = "Nobody" },
            SecureEncoding.UTF8.GetBytes("secret"),
            (userName, _) =>
            {
                askedUserNames.Add(userName);
                return ValueTask.FromResult(false);
            },
            CancellationToken.None
        );

        Assert.Equal(
            LocalAccountAttemptKeys.ForIdentifier("Nobody"),
            Assert.Single(askedUserNames)
        );
        Assert.Equal(LocalAccountAttemptKeys.ForIdentifier("Nobody"), result.AccountKey);
        Assert.Equal("plain:dummy", Assert.Single(Hasher.VerifiedHashes));
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenTheIdentifierEqualsAnAccountId_AsksTheGateAboutTheIdentifier()
    {
        var store = CreateStoreWithPasswords();
        await AddWithPasswordAndDetachAsync(
            store,
            CreateAccount("account-1", "alice"),
            "secret",
            CancellationToken.None
        );
        var askedKeys = new List<string>();

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier
            {
                ConnectionId = ConnectionId,
                UserName = "account-1",
            },
            SecureEncoding.UTF8.GetBytes("secret"),
            (key, _) =>
            {
                askedKeys.Add(key);
                return ValueTask.FromResult(false);
            },
            CancellationToken.None
        );

        var expected = LocalAccountAttemptKeys.ForIdentifier("account-1");
        Assert.Equal(expected, Assert.Single(askedKeys));
        Assert.Equal(expected, result.AccountKey);
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenTheUserNameAndTheEmailNameDifferentAccounts_VerifiesTheUserNameAccount()
    {
        var store = CreateStoreWithPasswords();
        await AddWithPasswordAndDetachAsync(
            store,
            CreateAccount("account-1", "alice", "alice@example.com"),
            "secret",
            CancellationToken.None
        );
        await AddWithPasswordAndDetachAsync(
            store,
            CreateAccount("account-2", "bob", "bob@example.com"),
            "secret",
            CancellationToken.None
        );

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier
            {
                ConnectionId = ConnectionId,
                UserName = "alice",
                Email = "bob@example.com",
            },
            SecureEncoding.UTF8.GetBytes("secret"),
            NotRefused,
            CancellationToken.None
        );

        Assert.True(result.IsVerified);
        Assert.Equal("account-1", result.Account.LocalAccountId);
    }

    [Fact]
    public async Task VerifyCredentialAsync_WhenOnlyTheEmailNamesAnAccount_VerifiesTheEmailAccount()
    {
        var store = CreateStoreWithPasswords();
        await AddWithPasswordAndDetachAsync(
            store,
            CreateAccount("account-2", "bob", "bob@example.com"),
            "secret",
            CancellationToken.None
        );

        var result = await store.VerifyCredentialAsync(
            new LocalAccountSignInIdentifier
            {
                ConnectionId = ConnectionId,
                UserName = "nobody",
                Email = "bob@example.com",
            },
            SecureEncoding.UTF8.GetBytes("secret"),
            NotRefused,
            CancellationToken.None
        );

        Assert.True(result.IsVerified);
        Assert.Equal("account-2", result.Account.LocalAccountId);
    }

    #endregion

    #region UpdateAsync Tests

    [Fact]
    public async Task UpdateAsync_WhenAccountExists_UpdatesMutableFields()
    {
        await AddAndDetachAsync(
            CreateAccount("account-1", "alice", isEnabled: true),
            CancellationToken.None
        );

        var account = await Store.GetByIdOrDefaultAsync("account-1", CancellationToken.None);
        Assert.NotNull(account);
        account.UserName = "alice-renamed";
        account.Email = "renamed@example.com";
        account.IsEnabled = false;

        await Store.UpdateAsync(account, CancellationToken.None);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var loaded = await Store.GetByUserNameOrDefaultAsync(
            ConnectionId,
            "alice-renamed",
            CancellationToken.None
        );
        Assert.NotNull(loaded);
        Assert.Equal("renamed@example.com", loaded.Email);
        Assert.False(loaded.IsEnabled);
    }

    [Fact]
    public async Task UpdateAsync_PersistsTheDisplayName()
    {
        await AddAndDetachAsync(CreateAccount("account-1", "alice"), CancellationToken.None);

        var account = await Store.GetByIdOrDefaultAsync("account-1", CancellationToken.None);
        Assert.NotNull(account);
        account.DisplayName = "Alice Renamed";

        await Store.UpdateAsync(account, CancellationToken.None);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var loaded = await Store.GetByIdOrDefaultAsync("account-1", CancellationToken.None);
        Assert.NotNull(loaded);
        Assert.Equal("Alice Renamed", loaded.DisplayName);
    }

    [Fact]
    public async Task UpdateAsync_WhenAccountMissing_Throws()
    {
        var account = CreateAccount("missing", "ghost");

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await Store.UpdateAsync(account, CancellationToken.None)
        );
    }

    #endregion
}
