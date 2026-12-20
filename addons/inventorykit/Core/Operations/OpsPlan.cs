using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryKit;

/// <summary>Collects the changes made while committing a plan, grouped per container for event raising.</summary>
internal sealed class Journal
{
    public List<InventoryChange> All { get; } = new();
    public List<ItemContainer> Order { get; } = new();
    private readonly Dictionary<ItemContainer, List<InventoryChange>> _per = new();

    public IReadOnlyList<InventoryChange> For(ItemContainer c) => _per[c];

    public void Emit(InventoryChange change, params ItemContainer[] notify)
    {
        All.Add(change);
        foreach (var c in notify)
        {
            if (!_per.TryGetValue(c, out var list)) { list = new List<InventoryChange>(); _per[c] = list; Order.Add(c); }
            if (!list.Contains(change)) list.Add(change);
        }
    }
}

/// <summary>A pending operation: deltas for the constraints, virtual container views for the layouts and the mutations to run on commit.</summary>
internal sealed class Plan
{
    private readonly Dictionary<ItemContainer, List<ContainerEntry>> _views = new();

    public List<StackDelta> Deltas { get; } = new();
    public List<Action<Journal>> Steps { get; } = new();
    public List<Action> AfterSteps { get; } = new();

    /// <summary>Instance id of a whole-stack move (it keeps its id at the target).</summary>
    public string? MoveId { get; set; }
    public ItemContainer? MoveFrom { get; set; }
    public Placement MoveOldPlacement { get; set; }
    /// <summary>True once the moved stack got its own entry at the target (rather than merging away).</summary>
    public bool Reinserted { get; set; }

    /// <summary>Entries of a container as they will be during planning (changes of this plan included).</summary>
    public List<ContainerEntry> View(ItemContainer c)
    {
        if (!_views.TryGetValue(c, out var v)) { v = new List<ContainerEntry>(c.Entries); _views[c] = v; }
        return v;
    }
}

internal sealed class AddOutcome
{
    public bool Ok { get; init; }
    public InventoryResult? Fail { get; init; }
    /// <summary>Set when an explicit placement was blocked by other entries (nothing was planned then).</summary>
    public PlacementResult? Blocked { get; init; }
    public int Placed { get; init; }
    public string? FirstId { get; init; }
}

internal static class OpsPlanner
{
    private static bool Mergeable(ContainerEntry e, ItemDefinition def, string? exclude) =>
        e.DefinitionId == def.Id && e.InstanceId != exclude && e.Stack.Data.Count == 0 && def.StackRoom(e.Quantity) > 0;

    public static AddOutcome PlanAdd(Plan plan, ItemContainer c, ItemDefinition def, int qty, Placement placement, bool allowPartial,
        ItemStack? template, PropertyBag data, bool allowMerge, string? excludeMergeId)
    {
        var view = plan.View(c);
        var remaining = qty;
        string? first = null;
        InventoryResult? lastFail = null;
        PlacementResult? blocked = null;
        var templateUsed = false;
        var canMerge = allowMerge && def.IsStackable && data.Count == 0;

        void Merge(ContainerEntry e, int take)
        {
            var id = e.InstanceId;
            plan.Deltas.Add(new StackDelta(c, def, id, take, false, false));
            plan.Steps.Add(j =>
            {
                var entry = c.Find(id)!;
                c.SetQuantity(id, entry.Quantity + take);
                j.Emit(new InventoryChange(ChangeKind.QuantityChanged, c.Id, id, def.Id, entry.Quantity, take, entry.Placement), c);
            });
            first ??= id;
            remaining -= take;
        }

        void AddNew(int n, Placement at)
        {
            ItemStack stack;
            if (template != null && !templateUsed)
            {
                stack = new ItemStack(def.Id, n, template.InstanceId, data.Clone());
                templateUsed = true;
                if (plan.MoveId != null && stack.InstanceId == plan.MoveId) plan.Reinserted = true;
            }
            else stack = new ItemStack(def.Id, n, null, data.Clone());
            view.Add(new ContainerEntry(stack, at));
            plan.Deltas.Add(new StackDelta(c, def, stack.InstanceId, n, true, false));
            plan.Steps.Add(j =>
            {
                var id = stack.InstanceId;
                if (plan.MoveId == id && plan.MoveFrom != null)
                {
                    if (c.Find(id) != null) c.SetPlacement(id, at); else c.InsertEntry(stack, at);
                    j.Emit(new InventoryChange(ChangeKind.Moved, c.Id, id, def.Id, stack.Quantity, stack.Quantity, at, plan.MoveFrom.Id, plan.MoveOldPlacement), c, plan.MoveFrom);
                }
                else
                {
                    c.InsertEntry(stack, at);
                    j.Emit(new InventoryChange(ChangeKind.Added, c.Id, id, def.Id, stack.Quantity, stack.Quantity, at), c);
                }
            });
            first ??= stack.InstanceId;
            remaining -= n;
        }

        if (placement.IsAuto)
        {
            if (canMerge)
            {
                foreach (var e in view.ToList())
                {
                    if (remaining == 0) break;
                    if (!Mergeable(e, def, excludeMergeId)) continue;
                    Merge(e, Math.Min(def.StackRoom(e.Quantity), remaining));
                }
            }
            while (remaining > 0)
            {
                var r = c.Layout.Resolve(new LayoutRequest(view, c.Catalog, def, Placement.Auto));
                if (!r.Ok) { lastFail = InventoryResult.Fail(r.Error, r.Detail); break; }
                AddNew(def.MaxStack == 0 ? remaining : Math.Min(def.MaxStack, remaining), r.Placement);
            }
        }
        else
        {
            var r = c.Layout.Resolve(new LayoutRequest(view, c.Catalog, def, placement));
            if (r.Ok)
            {
                var n = def.MaxStack == 0 ? remaining : Math.Min(def.MaxStack, remaining);
                if (n < remaining && !allowPartial)
                    return new AddOutcome { Fail = InventoryResult.Fail(InventoryError.NoSpace, "Does not fit on one stack.") };
                AddNew(n, r.Placement);
            }
            else
            {
                ContainerEntry? occupant = r.Occupants.Count == 1 ? view.FirstOrDefault(e => e.InstanceId == r.Occupants[0]) : null;
                if (canMerge && occupant != null && Mergeable(occupant, def, excludeMergeId))
                    Merge(occupant, Math.Min(def.StackRoom(occupant.Quantity), remaining));
                else
                {
                    blocked = r;
                    lastFail = InventoryResult.Fail(r.Error, r.Detail);
                }
            }
        }

        var placed = qty - remaining;
        if (remaining > 0 && (!allowPartial || placed == 0))
            return new AddOutcome { Fail = lastFail ?? InventoryResult.Fail(InventoryError.NoSpace, "No room."), Blocked = placed == 0 ? blocked : null, Placed = placed };
        return new AddOutcome { Ok = true, Placed = placed, FirstId = first };
    }

    /// <summary>Runs container constraints of every touched container and inventory constraints of their owners.</summary>
    public static InventoryResult Validate(Plan plan)
    {
        if (plan.Deltas.Count == 0) return InventoryResult.Pass;
        var cs = new ChangeSet(plan.Deltas);
        var containers = cs.Containers.ToList();
        foreach (var c in containers)
        {
            foreach (var constraint in c.Constraints)
            {
                var r = constraint.Check(new ConstraintContext(c, cs));
                if (!r.Ok) return r;
            }
        }
        var owners = new List<Inventory>();
        foreach (var c in containers) if (c.Owner != null && !owners.Contains(c.Owner)) owners.Add(c.Owner);
        foreach (var inv in owners)
        {
            foreach (var constraint in inv.Constraints)
            {
                var r = constraint.Check(new InventoryConstraintContext(inv, cs));
                if (!r.Ok) return r;
            }
        }
        return InventoryResult.Pass;
    }

    /// <summary>Validates and, when <paramref name="commit"/>, mutates, applies and raises events.</summary>
    public static InventoryResult Finish(Plan plan, bool commit, int moved, int remaining, string? instanceId, ItemStack? removed)
    {
        var v = Validate(plan);
        if (!v.Ok) return v;
        if (!commit) return InventoryResult.Success(null, moved, remaining, instanceId, removed);

        var journal = new Journal();
        foreach (var step in plan.Steps) step(journal);
        foreach (var a in plan.AfterSteps) a();
        foreach (var c in journal.Order) c.RaiseChanged(journal.For(c));
        return InventoryResult.Success(journal.All, moved, remaining, instanceId, removed);
    }

    public static void PlanRemove(Plan plan, ItemContainer c, ItemDefinition def, ContainerEntry entry, int qty)
    {
        var id = entry.InstanceId;
        var whole = qty >= entry.Quantity;
        plan.Deltas.Add(new StackDelta(c, def, id, -qty, false, whole));
        plan.Steps.Add(j =>
        {
            var e = c.Find(id)!;
            if (whole)
            {
                var old = e.Placement;
                c.RemoveEntry(id);
                j.Emit(new InventoryChange(ChangeKind.Removed, c.Id, id, def.Id, 0, -qty, old), c);
            }
            else
            {
                c.SetQuantity(id, e.Quantity - qty);
                j.Emit(new InventoryChange(ChangeKind.QuantityChanged, c.Id, id, def.Id, e.Quantity, -qty, e.Placement), c);
            }
        });
    }
}
