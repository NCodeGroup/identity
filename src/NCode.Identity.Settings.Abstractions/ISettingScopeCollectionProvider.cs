// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;
using NCode.LiveCollections;

namespace NCode.Identity.Settings;

/// <summary>
/// Provides the composition root (i.e. top-level collection) of <see cref="SettingScopeDescriptor"/> instances by
/// aggregating multiple data sources and providing change notifications.
/// </summary>
[PublicAPI]
public interface ISettingScopeCollectionProvider
    : ICollectionProvider<SettingScopeDescriptor, ISettingScopeCollection>
{
    // nothing
}
