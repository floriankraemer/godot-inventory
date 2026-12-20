using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryKit;

/// <summary>
/// Holds stacks under the spatial rules of an <see cref="ILayout"/> and any number of
/// <see cref="IContainerConstraint"/>s. Use <see cref="InventoryOps"/> (or the shortcuts here) to change it;
/// the internal mutators skip all checks and exist for the operations and for restore.
/// </summary>
public sealed class ItemContainer
{
    private readonly List<ContainerEntry> _entries = new();

    public ItemContainer(string id, ILayout layout, IItemCatalog catalog, IEnumerable<IContainerConstraint>? constraints = null)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Container id must not be empty.", nameof(id));
        Id = id; Layout = layout; Catalog = catalog;
        if (constraints != null) Constraints.AddRange(constraints);
    }

    public string Id { get; }
    public ILayout Layout { get; }
    public IItemCatalog Catalog { get; }
    public List<IContainerConstraint> Constraints { get; } = new();
    /// <summary>Rules consulted when stacks move into or out of this container (see <see cref="ITransferRule"/>).</summary>
    public List<ITransferRule> TransferRules { get; } = new();
    /// <summary>The inventory this container belongs to, if any. Set by <see cref="Inventory.AddContainer"/>.</summary>
    public Inventory? Owner { get; internal set; }
    /// <summary>Free-form data for the game (display name, owner id, ...). Not saved in snapshots.</summary>
    public PropertyBag Meta { get; } = new();

    public IReadOnlyList<ContainerEntry> Entries => _entries;
    public bool IsEmpty => _entries.Count == 0;

    /// <summary>Raised after every successful change, with the changes for this container only.</summary>
    public event Action<ItemContainer, IReadOnlyList<InventoryChange>>? Changed;

    public ContainerEntry? Find(string instanceId)
    {
        foreach (var e in _entries) if (e.InstanceId == instanceId) return e;
        return null;
    }
    /// <summary>The entry at an exact resolved placement, or (grid) covering that cell.</summary>
    public ContainerEntry? At(Placement placement)
    {
        if (placement.Kind == PlacementKind.Grid && Layout is GridLayout grid)
        {
            var id = grid.OccupantAt(_entries, Catalog, placement.X, placement.Y);
            return id == null ? null : Find(id);
        }
        foreach (var e in _entries) if (e.Placement.Equals(placement)) return e;
        return null;
    }

    public IEnumerable<ContainerEntry> OfDefinition(string definitionId) => _entries.Where(e => e.DefinitionId == definitionId);

    public int CountOf(string definitionId)
    {
        var n = 0;
        foreach (var e in _entries) if (e.DefinitionId == definitionId) n += e.Quantity;
        return n;
    }

    public bool Contains(string definitionId) => _entries.Any(e => e.DefinitionId == definitionId);
    /// <summary>Sum of unit weight times quantity (unknown definitions weigh 0).</summary>
    public double TotalWeight
    {
        get
        {
            var w = 0.0;
            foreach (var e in _entries) if (Catalog.TryGet(e.DefinitionId, out var d)) w += d.Weight * e.Quantity;
            return w;
        }
    }

    // ---- shortcuts to InventoryOps
    public InventoryResult Add(string definitionId, int quantity = 1, Placement placement = default) => InventoryOps.TryAdd(this, definitionId, quantity, placement);
    public InventoryResult Add(ItemStack stack, Placement placement = default) => InventoryOps.TryAdd(this, stack, placement);
    public InventoryResult Remove(string instanceId, int? quantity = null) => InventoryOps.TryRemove(this, instanceId, quantity);
    public InventoryResult RemoveDefinition(string definitionId, int quantity) => InventoryOps.TryRemoveDefinition(this, definitionId, quantity);

    // ---- persistence
    public ContainerSnapshot Snapshot()
    {
        var snap = new ContainerSnapshot { Id = Id };
        foreach (var e in _entries)
        {
            var data = new Dictionary<string, object>();
            foreach (var kv in e.Stack.Data) data[kv.Key] = kv.Value;
            snap.Entries.Add(new EntrySnapshot
            {
                InstanceId = e.InstanceId,
                DefinitionId = e.DefinitionId,
                Quantity = e.Quantity,
                Placement = PlacementSnapshot.From(e.Placement),
                Data = data,
            });
        }
        return snap;
    }
    /// <summary>Clears and refills from a snapshot without running constraints; entries that are unknown or do not fit the layout are skipped and reported.</summary>
    public RestoreReport Restore(ContainerSnapshot snapshot)
    {
        var report = new RestoreReport();
        _entries.Clear();
        var changes = new List<InventoryChange>();
        foreach (var es in snapshot.Entries)
        {
            if (!Catalog.TryGet(es.DefinitionId, out var def))
            {
                report.Add($"{Id}: unknown item '{es.DefinitionId}'");
                continue;
            }
            var requested = es.Placement?.ToPlacement() ?? Placement.Auto;
            if (!string.IsNullOrEmpty(es.InstanceId) && Find(es.InstanceId) != null)
            {
                report.Add($"{Id}: duplicate instance '{es.InstanceId}'");
                continue;
            }
            var resolved = Layout.Resolve(new LayoutRequest(_entries, Catalog, def, requested));
            if (!resolved.Ok)
            {
                report.Add($"{Id}: '{es.DefinitionId}' does not fit at {requested}");
                continue;
            }
            PropertyBag bag;
            try { bag = new PropertyBag(es.Data ?? new Dictionary<string, object>()); }
            catch (Exception ex) when (ex is ArgumentException)
            {
                report.Add($"{Id}: '{es.DefinitionId}' has invalid data ({ex.Message})");
                bag = new PropertyBag();
            }
            var stack = new ItemStack(es.DefinitionId, Math.Max(1, es.Quantity), es.InstanceId, bag);
            _entries.Add(new ContainerEntry(stack, resolved.Placement));
            changes.Add(new InventoryChange(ChangeKind.Added, Id, stack.InstanceId, stack.DefinitionId, stack.Quantity, stack.Quantity, resolved.Placement));
        }
        if (changes.Count > 0) RaiseChanged(changes);
        return report;
    }

    // ---- unchecked mutators (operations and restore only); they do not raise events
    internal void InsertEntry(ItemStack stack, Placement placement) => _entries.Add(new ContainerEntry(stack, placement));

    internal ContainerEntry RemoveEntry(string instanceId)
    {
        var i = _entries.FindIndex(e => e.InstanceId == instanceId);
        if (i < 0) throw new KeyNotFoundException($"No stack '{instanceId}' in '{Id}'.");
        var entry = _entries[i];
        _entries.RemoveAt(i);
        return entry;
    }

    internal void SetQuantity(string instanceId, int quantity) =>
        (Find(instanceId) ?? throw new KeyNotFoundException($"No stack '{instanceId}' in '{Id}'.")).Stack.Quantity = quantity;

    internal void SetPlacement(string instanceId, Placement placement) =>
        (Find(instanceId) ?? throw new KeyNotFoundException($"No stack '{instanceId}' in '{Id}'.")).Placement = placement;
    internal void ClearEntries() => _entries.Clear();

    /// <summary>Raises <see cref="Changed"/> and forwards to the owner inventory.</summary>
    internal void RaiseChanged(IReadOnlyList<InventoryChange> changes)
    {
        Changed?.Invoke(this, changes);
        Owner?.RaiseChanged(changes);
    }

    public override string ToString() => $"{Id} ({Layout.Type}, {_entries.Count} stacks)";
}
