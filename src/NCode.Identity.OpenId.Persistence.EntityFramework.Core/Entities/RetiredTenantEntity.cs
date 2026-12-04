// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using NCode.Identity.OpenId.Persistence.EntityFramework.Configuration;
using NCode.Identity.Persistence;

namespace NCode.Identity.OpenId.Persistence.EntityFramework.Core.Entities;

/// <summary>
/// Represents an entity framework data contract for the identifier of a deleted tenant. A tenant identifier is never
/// reissued, so a new tenant cannot take the name a deleted tenant was known by.
/// </summary>
// See ADR-1160.
[Index(nameof(NormalizedTenantId), IsUnique = true)]
public sealed class RetiredTenantEntity
{
    /// <summary>
    /// Gets the surrogate identifier for this entity.
    /// </summary>
    [Key]
    [SurrogateKey]
    public Guid Id { get; init; }

    /// <summary>
    /// Gets the identifier of the deleted tenant.
    /// </summary>
    [Unicode(false)]
    [MaxLength(MaxLengths.ResourceId)]
    public required string TenantId { get; init; }

    /// <summary>
    /// Gets the value of <see cref="TenantId"/> normalized so that lookups can be sargable for DBMS engines that don't
    /// support case-insensitive indices.
    /// </summary>
    [Unicode(false)]
    [MaxLength(MaxLengths.ResourceId)]
    public required string NormalizedTenantId { get; init; }

    /// <summary>
    /// Gets when the cell retired the tenant.
    /// </summary>
    public DateTimeOffset RetiredWhen { get; init; }
}
