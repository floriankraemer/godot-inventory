using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryKit;

/// <summary>
/// Everything one owner carries: named containers (equipment, backpack, spellbook, ...), a <see cref="Wallet"/>,
/// inventory-wide constraints and free-form <see cref="Meta"/> that is saved with it.
/// </summary>
public sealed class Inventory
{
    private readonly List<ItemContainer> _containers = new();

    public Inventory(string key, IItemCatalog catalog) { Key = key; Catalog = catalog; }

    /// <summary>Owner id; also the default store key.</summary>
    public string Key { get; }
    public IItemCatalog Catalog { get; }
    public Wallet Wallet { get; } = new();
    /// <summary>Saved with the snapshot (JSON-safe values).</summary>
    public PropertyBag Meta { get; } = new();
    public List<IInventoryConstraint> Constraints { get; } = new();
    public IReadOnlyList<ItemContainer> Containers => _containers;

    /// <summary>Raised after every successful change in any of its containers.</summary>
    public event Action<Inventory, IReadOnlyList<InventoryChange>>? Changed;

    /// <summary>Adds a container (ids must be unique) and sets its <see cref="ItemContainer.Owner"/>.</summary>
    public ItemContainer AddContainer(ItemContainer container)
    {
        if (GetContainer(container.Id) != null) throw new ArgumentException($"Container '{container.Id}' already exists.", nameof(container));
        if (container.Owner != null && !ReferenceEquals(container.Owner, this)) throw new ArgumentException($"Container '{container.Id}' already belongs to another inventory.", nameof(container));
        container.Owner = this;
        _containers.Add(container);
        return container;
    }

    public bool RemoveContainer(string id)
    {
        var c = GetContainer(id);
        if (c == null) return false;
        _containers.Remove(c);
        c.Owner = null;
        return true;
    }

    public ItemContainer? GetContainer(string id)
    {
        foreach (var c in _containers) if (c.Id == id) return c;
        return null;
    }
    /// <summary>Throws <see cref="KeyNotFoundException"/> when missing.</summary>
    public ItemContainer this[string id] => GetContainer(id) ?? throw new KeyNotFoundException($"No container '{id}'.");

    /// <summary>Finds a stack in any container.</summary>
    public ContainerEntry? Find(string instanceId, out ItemContainer? container)
    {
        foreach (var c in _containers)
        {
            var e = c.Find(instanceId);
            if (e != null) { container = c; return e; }
        }
        container = null;
        return null;
    }

    public int CountOf(string definitionId)
    {
        var n = 0;
        foreach (var c in _containers) n += c.CountOf(definitionId);
        return n;
    }
    /// <summary>Weight of the listed containers, or of all when none listed.</summary>
    public double TotalWeight(params string[] containerIds)
    {
        var w = 0.0;
        foreach (var c in _containers)
            if (containerIds == null || containerIds.Length == 0 || Array.IndexOf(containerIds, c.Id) >= 0) w += c.TotalWeight;
        return w;
    }

    public InventorySnapshot Snapshot()
    {
        var snap = new InventorySnapshot { Version = InventorySnapshot.CurrentVersion, Key = Key };
        foreach (var c in _containers) snap.Containers.Add(c.Snapshot());
        foreach (var kv in Wallet.Balances) snap.Wallet[kv.Key] = kv.Value;
        foreach (var kv in Meta) snap.Meta[kv.Key] = kv.Value;
        return snap;
    }

    /// <summary>
    /// Replaces contents, wallet and meta from a snapshot. Containers are matched by id; snapshot containers the
    /// inventory does not have, unknown items and entries that no longer fit are skipped and listed in the report.
    /// Constraints are not checked (a save made under older rules still loads).
    /// </summary>
    public RestoreReport Restore(InventorySnapshot snapshot)
    {
        var report = new RestoreReport();
        if (snapshot.Version > InventorySnapshot.CurrentVersion)
        {
            report.Add($"snapshot version {snapshot.Version} is newer than supported version {InventorySnapshot.CurrentVersion}");
            return report;
        }

        foreach (var cs in snapshot.Containers)
            if (GetContainer(cs.Id) == null) report.Add($"{cs.Id}: container not found");

        foreach (var c in _containers)
        {
            var cs = snapshot.Containers.FirstOrDefault(x => x.Id == c.Id) ?? new ContainerSnapshot { Id = c.Id };
            foreach (var p in c.Restore(cs).Problems) report.Add(p);
        }

        Wallet.Clear();
        foreach (var kv in snapshot.Wallet)
        {
            if (kv.Value < 0) { report.Add($"wallet: negative balance for '{kv.Key}'"); continue; }
            Wallet.Set(kv.Key, kv.Value);
        }

        Meta.Clear();
        foreach (var kv in snapshot.Meta)
        {
            try { Meta.Set(kv.Key, kv.Value); }
            catch (Exception ex) when (ex is ArgumentException)
            {
                report.Add($"meta: invalid value for '{kv.Key}'");
            }
        }
        return report;
    }

    internal void RaiseChanged(IReadOnlyList<InventoryChange> changes) => Changed?.Invoke(this, changes);
}

/// <summary>Problems found while restoring. Restoring never throws for content problems.</summary>
public sealed class RestoreReport
{
    public List<string> Problems { get; } = new();
    public bool Clean => Problems.Count == 0;
    public void Add(string problem) => Problems.Add(problem);
    public override string ToString() => Clean ? "clean" : string.Join("; ", Problems);
}
