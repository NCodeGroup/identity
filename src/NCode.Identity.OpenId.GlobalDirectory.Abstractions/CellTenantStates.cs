// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;

namespace NCode.Identity.OpenId.GlobalDirectory;

/// <summary>
/// Contains the known values of <see cref="CellTenant.State"/>. The vocabulary is open: code compares states ordinally
/// without assuming these are all of them.
/// </summary>
[PublicAPI]
public static class CellTenantStates
{
    /// <summary>
    /// A tenant whose identifier the directory holds for a cell, before the cell serves it.
    /// </summary>
    public const string Reserved = "reserved";

    /// <summary>
    /// A tenant that the directory places in a cell, which serves it.
    /// </summary>
    public const string Placed = "placed";
}
