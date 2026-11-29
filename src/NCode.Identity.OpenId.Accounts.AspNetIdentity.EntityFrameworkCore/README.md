# NCode.Identity.OpenId.Accounts.AspNetIdentity.EntityFrameworkCore

The Entity Framework Core model configuration of NCode.Identity's ASP.NET Core Identity local-account store: the lengths
of the columns its tenant-prefixed lookups need, and the display name and connection columns it requires.

## Registration

The package registers no service. A host's `IdentityDbContext` calls `HasTenantLookupLengths()` on the user entity in
`OnModelCreating`, after `base.OnModelCreating`:

```csharp
protected override void OnModelCreating(ModelBuilder builder)
{
    base.OnModelCreating(builder);
    builder.Entity<AppUser>().HasTenantLookupLengths();
}
```

## Related Packages

- `NCode.Identity.OpenId.Accounts.AspNetIdentity` is the store whose columns this package sizes.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1051](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md):
  a local account belongs to one local connection behind a named, pluggable store seam.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
