using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace InventoryKit;

/// <summary>Looks up item definitions by id. Implement it to serve definitions from your own database.</summary>
public interface IItemCatalog
{
    bool TryGet(string id, [NotNullWhen(true)] out ItemDefinition? definition);
    IEnumerable<ItemDefinition> All { get; }
}

/// <summary>In-memory catalog. Adding a definition with an existing id replaces it.</summary>
public sealed class ItemCatalog : IItemCatalog
{
    private readonly Dictionary<string, ItemDefinition> _defs = new(StringComparer.Ordinal);

    public ItemCatalog() { }
    public ItemCatalog(IEnumerable<ItemDefinition> definitions) => AddRange(definitions);

    public int Count => _defs.Count;
    public IEnumerable<ItemDefinition> All => _defs.Values;

    public ItemCatalog Add(ItemDefinition definition) { _defs[definition.Id] = definition; return this; }

    public ItemCatalog AddRange(IEnumerable<ItemDefinition> definitions)
    {
        foreach (var d in definitions) Add(d);
        return this;
    }

    public bool Remove(string id) => _defs.Remove(id);
    public bool Contains(string id) => _defs.ContainsKey(id);

    public bool TryGet(string id, [NotNullWhen(true)] out ItemDefinition? definition) => _defs.TryGetValue(id, out definition);

    /// <summary>Returns the definition or throws <see cref="KeyNotFoundException"/>.</summary>
    public ItemDefinition Get(string id) =>
        _defs.TryGetValue(id, out var d) ? d : throw new KeyNotFoundException($"Unknown item '{id}'.");
}
