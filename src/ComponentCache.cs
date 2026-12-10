using System;
using System.Collections.Generic;
using UnityEngine;

namespace InscryptionLanguageToggle;

internal sealed class ComponentCache<TKey, TValue>
    where TKey : Component
    where TValue : class, new()
{
    private readonly Dictionary<TKey, TValue> entries = new();
    private readonly List<TKey> destroyed = new();
    private int trimAt = 128;

    internal bool TryGetValue(TKey key, out TValue value) => entries.TryGetValue(key, out value);

    internal void Remove(TKey key) => entries.Remove(key);

    internal TValue GetOrCreateValue(TKey key) => GetValue(key, _ => new TValue());

    internal TValue GetValue(TKey key, Func<TKey, TValue> create)
    {
        if (entries.TryGetValue(key, out var value))
            return value;
        if (entries.Count >= trimAt)
            Trim();
        value = create(key);
        entries.Add(key, value);
        return value;
    }

    internal void Trim()
    {
        foreach (var component in entries.Keys)
        {
            if (component == null)
                destroyed.Add(component);
        }
        foreach (var component in destroyed)
            entries.Remove(component);
        destroyed.Clear();
        trimAt = entries.Count + 128;
    }
}
