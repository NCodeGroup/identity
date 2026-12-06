// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace NCode.Identity.Settings;

/// <summary>
/// Provides a default implementation of the <see cref="ISettingCollection"/> abstraction.
/// </summary>
internal class DefaultSettingCollection : ISettingCollection
{
    private Dictionary<string, Setting> Store { get; }
    private ISettingDescriptorCollectionProvider SettingDescriptorCollectionProvider { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultSettingCollection"/> class that is empty.
    /// </summary>
    /// <param name="settingDescriptorCollectionProvider">The <see cref="ISettingDescriptorCollectionProvider"/> instance.</param>
    public DefaultSettingCollection(
        ISettingDescriptorCollectionProvider settingDescriptorCollectionProvider
    )
    {
        Store = new Dictionary<string, Setting>(StringComparer.Ordinal);
        SettingDescriptorCollectionProvider = settingDescriptorCollectionProvider;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultSettingCollection"/> class with the specified settings.
    /// </summary>
    /// <param name="settingDescriptorCollectionProvider">The <see cref="ISettingDescriptorCollectionProvider"/> instance.</param>
    /// <param name="settings">The collection of <see cref="Setting"/> instances to initialize the collection with.</param>
    public DefaultSettingCollection(
        ISettingDescriptorCollectionProvider settingDescriptorCollectionProvider,
        IEnumerable<Setting> settings
    )
    {
        Store = settings.ToDictionary(setting => setting.Descriptor.Name, StringComparer.Ordinal);
        SettingDescriptorCollectionProvider = settingDescriptorCollectionProvider;
    }

    private DefaultSettingCollection(
        ISettingDescriptorCollectionProvider settingDescriptorCollectionProvider,
        Dictionary<string, Setting> store
    )
    {
        Store = store;
        SettingDescriptorCollectionProvider = settingDescriptorCollectionProvider;
    }

    /// <inheritdoc />
    public int Count => Store.Count;

    /// <inheritdoc />
    public IEnumerator<Setting> GetEnumerator() => Store.Values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public TValue GetValue<TValue>(SettingKey<TValue> key)
        where TValue : notnull
    {
        if (TryGet(key, out var setting))
        {
            return setting.Value;
        }

        if (
            SettingDescriptorCollectionProvider.Collection.TryGet(key, out var descriptor)
            && descriptor.HasDefault
        )
        {
            return descriptor.DefaultOrNull;
        }

        throw new KeyNotFoundException(
            $"The setting '{key.SettingName}' has no configured value and no registered default; "
                + "a setting read at runtime must have a registered descriptor default."
        );
    }

    /// <inheritdoc />
    public bool TryGet(string settingName, [MaybeNullWhen(false)] out Setting setting)
    {
        return Store.TryGetValue(settingName, out setting);
    }

    /// <inheritdoc />
    public bool TryGet<TValue>(
        SettingKey<TValue> key,
        [MaybeNullWhen(false)] out Setting<TValue> setting
    )
        where TValue : notnull
    {
        if (
            Store.TryGetValue(key.SettingName, out var baseSetting)
            && baseSetting is Setting<TValue> typedSetting
        )
        {
            setting = typedSetting;
            return true;
        }

        setting = null;
        return false;
    }

    /// <inheritdoc />
    public bool TryGetValue(string settingName, [MaybeNullWhen(false)] out object value)
    {
        if (TryGet(settingName, out var setting))
        {
            value = setting.GetValue();
            return true;
        }

        value = null;
        return false;
    }

    /// <inheritdoc />
    public bool TryGetValue<TValue>(SettingKey<TValue> key, [MaybeNullWhen(false)] out TValue value)
        where TValue : notnull
    {
        if (TryGet(key, out var setting))
        {
            value = setting.Value;
            return true;
        }

        value = default;
        return false;
    }

    /// <inheritdoc />
    public void Set(Setting setting)
    {
        Store[setting.Descriptor.Name] = setting;
    }

    /// <inheritdoc />
    public void Set<TValue>(SettingKey<TValue> key, TValue value)
        where TValue : notnull
    {
        var settingName = key.SettingName;
        if (!SettingDescriptorCollectionProvider.Collection.TryGet(settingName, out var registered))
        {
            throw new InvalidOperationException(
                $"The setting '{settingName}' has no registered descriptor; a setting must be registered before it "
                    + "can be set."
            );
        }

        if (registered is not SettingDescriptor<TValue> descriptor)
        {
            throw new InvalidOperationException(
                $"The setting '{settingName}' is registered with the value type {registered.ValueType}, not "
                    + $"{typeof(TValue)}."
            );
        }

        Store[settingName] = descriptor.Create(value);
    }

    /// <inheritdoc />
    public bool Remove<TValue>(SettingKey<TValue> key)
        where TValue : notnull => Store.Remove(key.SettingName);

    /// <inheritdoc />
    public ISettingCollection Merge(IEnumerable<Setting> otherCollection)
    {
        var newStore = new Dictionary<string, Setting>(StringComparer.Ordinal);

        // TL;DR: Full Outer Join

        foreach (var otherSetting in otherCollection)
        {
            var baseDescriptor = otherSetting.Descriptor;
            var settingName = baseDescriptor.Name;

            var newSetting = otherSetting;
            if (TryGet(settingName, out var currentSetting))
            {
                newSetting = baseDescriptor.Merge(currentSetting, otherSetting);
            }

            newStore.Add(settingName, newSetting);
        }

        foreach (var currentSetting in Store.Values)
        {
            var settingName = currentSetting.Descriptor.Name;
            newStore.TryAdd(settingName, currentSetting);
        }

        return new DefaultSettingCollection(SettingDescriptorCollectionProvider, newStore);
    }

    /// <inheritdoc />
    public ISettingCollection Combine(IEnumerable<Setting> otherCollection)
    {
        var otherSettings = otherCollection.ToList();

        // Every contributed setting must merge with a lattice operation whether or not this collection carries it, so a
        // descriptor that cannot be combined fails the same way for every pair of collections (NCodeGroup/Jose ADR-1154 (https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md)).
        foreach (var otherSetting in otherSettings)
        {
            var descriptor = otherSetting.Descriptor;
            if (!descriptor.HasLatticeMerge)
            {
                throw new InvalidOperationException(
                    $"The setting '{descriptor.Name}' cannot be combined across sibling scopes because it does not "
                        + "merge with a lattice operation (Min, Max, And, Or, Intersect, or Union)."
                );
            }
        }

        return Merge(otherSettings);
    }
}
