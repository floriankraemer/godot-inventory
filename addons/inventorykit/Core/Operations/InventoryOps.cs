using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryKit;

/// <summary>Options for <see cref="InventoryOps.TryMove"/>.</summary>
public sealed class MoveOptions
{
    public static readonly MoveOptions Default = new();

    /// <summary>Swap with the single stack that blocks an explicit target placement, if legal both ways. Default true.</summary>
    public bool AllowSwap { get; init; } = true;
    /// <summary>Merge into a stack of the same kind at the target placement (or anywhere, for Auto). Default true.</summary>
    public bool AllowMerge { get; init; } = true;
    /// <summary>
    /// Wallet handed to the rules as <see cref="TransferContext.Wallet"/>. <see cref="ShopTransferRule"/> uses it as the
    /// buyer's wallet when buying and the seller's wallet when selling; without it, the Owner inventory's wallet of the
    /// container on the other side of the shop is used (no wallet at all vetoes the trade).
    /// </summary>
    public Wallet? Wallet { get; init; }
    /// <summary>Rules applied in addition to the containers' own <see cref="ItemContainer.TransferRules"/>.</summary>
    public IReadOnlyList<ITransferRule>? ExtraRules { get; init; }
}

/// <summary>
/// All state-changing operations. Each is atomic: it builds a <see cref="ChangeSet"/>, checks layouts,
/// container constraints, inventory constraints and transfer rules, and only then mutates and raises events.
/// A failed result means nothing changed. Every Try* has a Can* twin that runs the same checks without mutating.
/// </summary>
public static class InventoryOps
{
    // ------------------------------------------------------------------ add

    /// <summary>
    /// Adds <paramref name="quantity"/> units of a definition. Merges into existing stacks first (when the item stacks
    /// and placement is Auto, or the explicit placement holds a stack of the same kind), then creates new stacks of at
    /// most MaxStack units each. With <paramref name="allowPartial"/> it adds what fits and reports the rest in
    /// <see cref="InventoryResult.Remaining"/>; otherwise all or nothing.
    /// </summary>
    public static InventoryResult TryAdd(ItemContainer container, string definitionId, int quantity = 1, Placement placement = default, bool allowPartial = false, PropertyBag? data = null) =>
        AddCore(container, definitionId, quantity, placement, allowPartial, null, data ?? new PropertyBag(), true);
    public static InventoryResult CanAdd(ItemContainer container, string definitionId, int quantity = 1, Placement placement = default, bool allowPartial = false) =>
        AddCore(container, definitionId, quantity, placement, allowPartial, null, new PropertyBag(), false);

    /// <summary>Adds an existing stack (keeps its instance id unless it is merged into another stack).</summary>
    public static InventoryResult TryAdd(ItemContainer container, ItemStack stack, Placement placement = default, bool allowPartial = false) =>
        AddCore(container, stack.DefinitionId, stack.Quantity, placement, allowPartial, stack, stack.Data, true);
    public static InventoryResult CanAdd(ItemContainer container, ItemStack stack, Placement placement = default, bool allowPartial = false) =>
        AddCore(container, stack.DefinitionId, stack.Quantity, placement, allowPartial, stack, stack.Data, false);

    private static InventoryResult AddCore(ItemContainer container, string definitionId, int quantity, Placement placement, bool allowPartial, ItemStack? template, PropertyBag data, bool commit)
    {
        if (quantity < 1) return InventoryResult.Fail(InventoryError.InvalidArgument, "Quantity must be at least 1.");
        if (!container.Catalog.TryGet(definitionId, out var def)) return InventoryResult.Fail(InventoryError.UnknownItem, $"Unknown item '{definitionId}'.");
        if (template != null && container.Find(template.InstanceId) != null)
            return InventoryResult.Fail(InventoryError.InvalidArgument, "This stack is already in the container.");

        var plan = new Plan();
        var outcome = OpsPlanner.PlanAdd(plan, container, def, quantity, placement, allowPartial, template, data, true, null);
        if (!outcome.Ok) return outcome.Fail!;
        if (allowPartial && !OpsPlanner.Validate(plan).Ok)
        {
            // The layout allows `outcome.Placed` units but a constraint objects: find the largest quantity that passes all of them.
            var best = LargestPassing(container, def, outcome.Placed, placement, template, data, out var bestPlan, out var bestOutcome, out var oneFail);
            if (best == 0) return oneFail!;
            return OpsPlanner.Finish(bestPlan!, commit, best, quantity - best, bestOutcome!.FirstId, null);
        }
        return OpsPlanner.Finish(plan, commit, outcome.Placed, quantity - outcome.Placed, outcome.FirstId, null);
    }

    /// <summary>
    /// Binary search for the largest quantity in [1, <paramref name="upper"/>] whose planned add places every unit
    /// and passes container and inventory constraints. Constraints only get stricter with quantity, so the predicate is monotonic.
    /// Returns 0 (with the failure of the one-unit attempt) when even one unit does not pass.
    /// </summary>
    private static int LargestPassing(ItemContainer container, ItemDefinition def, int upper, Placement placement, ItemStack? template, PropertyBag data,
        out Plan? bestPlan, out AddOutcome? bestOutcome, out InventoryResult? oneFail)
    {
        Plan? plan = null; AddOutcome? outcome = null; InventoryResult? fail = null;
        bool Try(int q)
        {
            var p = new Plan();
            var o = OpsPlanner.PlanAdd(p, container, def, q, placement, true, template, data, true, null);
            if (!o.Ok || o.Placed != q) { fail = o.Fail ?? InventoryResult.Fail(InventoryError.NoSpace, "No room."); return false; }
            var v = OpsPlanner.Validate(p);
            if (!v.Ok) { fail = v; return false; }
            plan = p; outcome = o;
            return true;
        }

        bestPlan = null; bestOutcome = null; oneFail = null;
        if (upper < 1 || !Try(1)) { oneFail = fail ?? InventoryResult.Fail(InventoryError.NoSpace, "No room."); return 0; }
        int lo = 1, hi = upper - 1;
        while (lo < hi)
        {
            var mid = lo + (hi - lo + 1) / 2;
            if (Try(mid)) lo = mid; else hi = mid - 1;
        }
        if (!Try(lo)) { oneFail = fail; return 0; } // rebuild the plan of the winner (the last probe may have failed)
        bestPlan = plan; bestOutcome = outcome;
        return lo;
    }

    // ------------------------------------------------------------------ remove

    /// <summary>Removes a stack, or <paramref name="quantity"/> units of it. <see cref="InventoryResult.Removed"/> holds what was taken (a new instance id when partial).</summary>
    public static InventoryResult TryRemove(ItemContainer container, string instanceId, int? quantity = null) => RemoveCore(container, instanceId, quantity, true);
    public static InventoryResult CanRemove(ItemContainer container, string instanceId, int? quantity = null) => RemoveCore(container, instanceId, quantity, false);

    private static InventoryResult RemoveCore(ItemContainer container, string instanceId, int? quantity, bool commit)
    {
        var entry = container.Find(instanceId);
        if (entry == null) return InventoryResult.Fail(InventoryError.NotFound, $"No stack '{instanceId}'.");
        if (!container.Catalog.TryGet(entry.DefinitionId, out var def)) return InventoryResult.Fail(InventoryError.UnknownItem, $"Unknown item '{entry.DefinitionId}'.");
        var qty = quantity ?? entry.Quantity;
        if (qty < 1) return InventoryResult.Fail(InventoryError.InvalidArgument, "Quantity must be at least 1.");
        if (qty > entry.Quantity) return InventoryResult.Fail(InventoryError.NotEnoughQuantity, $"Only {entry.Quantity} available.");

        var removed = qty == entry.Quantity ? entry.Stack : entry.Stack.CloneWithNewId(qty);
        var plan = new Plan();
        OpsPlanner.PlanRemove(plan, container, def, entry, qty);
        return OpsPlanner.Finish(plan, commit, qty, 0, instanceId, removed);
    }

    /// <summary>Removes units of a definition across stacks (smallest stacks first). All or nothing.</summary>
    public static InventoryResult TryRemoveDefinition(ItemContainer container, string definitionId, int quantity)
    {
        if (quantity < 1) return InventoryResult.Fail(InventoryError.InvalidArgument, "Quantity must be at least 1.");
        if (!container.Catalog.TryGet(definitionId, out var def)) return InventoryResult.Fail(InventoryError.UnknownItem, $"Unknown item '{definitionId}'.");
        var stacks = container.OfDefinition(definitionId).OrderBy(e => e.Quantity).ToList();
        var total = 0;
        foreach (var e in stacks) total += e.Quantity;
        if (total < quantity) return InventoryResult.Fail(InventoryError.NotEnoughQuantity, $"Only {total} available.");

        var plan = new Plan();
        var left = quantity;
        foreach (var e in stacks)
        {
            if (left == 0) break;
            var take = Math.Min(left, e.Quantity);
            OpsPlanner.PlanRemove(plan, container, def, e, take);
            left -= take;
        }
        var removed = new ItemStack(definitionId, quantity, null, stacks[0].Stack.Data.Clone());
        return OpsPlanner.Finish(plan, true, quantity, 0, stacks[0].InstanceId, removed);
    }

    // ------------------------------------------------------------------ move

    /// <summary>
    /// Moves a stack (or part of it) to <paramref name="to"/> (which may equal <paramref name="from"/> to rearrange).
    /// Transfer rules of both containers run first and may veto, copy instead of move, or charge money.
    /// If an explicit placement is blocked by exactly one stack and swapping is legal both ways, swaps.
    /// </summary>
    public static InventoryResult TryMove(ItemContainer from, string instanceId, ItemContainer to, Placement placement = default, int? quantity = null, MoveOptions? options = null) =>
        MoveCore(from, instanceId, to, placement, quantity, options, true);
    public static InventoryResult CanMove(ItemContainer from, string instanceId, ItemContainer to, Placement placement = default, int? quantity = null, MoveOptions? options = null) =>
        MoveCore(from, instanceId, to, placement, quantity, options, false);

    private static List<ITransferRule> CollectRules(ItemContainer from, ItemContainer to, MoveOptions options)
    {
        var rules = new List<ITransferRule>();
        void AddAll(IEnumerable<ITransferRule>? src)
        {
            if (src == null) return;
            foreach (var r in src) if (!rules.Any(x => ReferenceEquals(x, r))) rules.Add(r);
        }
        AddAll(from.TransferRules);
        AddAll(to.TransferRules);
        AddAll(options.ExtraRules);
        return rules;
    }

    private static InventoryResult MoveCore(ItemContainer from, string instanceId, ItemContainer to, Placement placement, int? quantity, MoveOptions? options, bool commit)
    {
        options ??= MoveOptions.Default;
        var entry = from.Find(instanceId);
        if (entry == null) return InventoryResult.Fail(InventoryError.NotFound, $"No stack '{instanceId}'.");
        if (!from.Catalog.TryGet(entry.DefinitionId, out var def) || !to.Catalog.TryGet(entry.DefinitionId, out var targetDef))
            return InventoryResult.Fail(InventoryError.UnknownItem, $"Unknown item '{entry.DefinitionId}'.");
        var qty = quantity ?? entry.Quantity;
        if (qty < 1) return InventoryResult.Fail(InventoryError.InvalidArgument, "Quantity must be at least 1.");

        // Rules run before the quantity check: a rule may set CopyInsteadOfMove (infinite stock), in which case the
        // requested quantity is not limited by the source stack. Without copy, qty > stack still fails below.
        var rules = CollectRules(from, to, options);
        var ctx = new TransferContext(from, to, entry.Stack, def, qty, placement, options.Wallet);
        foreach (var rule in rules)
        {
            var r = rule.Check(ctx);
            if (!r.Ok) return r;
        }
        if (!ctx.CopyInsteadOfMove && qty > entry.Quantity) return InventoryResult.Fail(InventoryError.NotEnoughQuantity, $"Only {entry.Quantity} available.");

        var whole = qty == entry.Quantity;
        var copy = ctx.CopyInsteadOfMove;
        var consume = ctx.ConsumeAtTarget;
        var sameContainer = ReferenceEquals(from, to);
        var oldPlacement = entry.Placement;
        var moveId = !copy && !consume && whole;

        var plan = new Plan();
        if (moveId)
        {
            plan.MoveId = instanceId;
            plan.MoveFrom = from;
            plan.MoveOldPlacement = oldPlacement;
            plan.View(from).Remove(entry);
        }
        if (!copy) plan.Deltas.Add(new StackDelta(from, def, instanceId, -qty, false, whole));

        string? resultId = instanceId;
        if (!consume)
        {
            var outcome = OpsPlanner.PlanAdd(plan, to, targetDef, qty, placement, false, moveId ? entry.Stack : null, entry.Stack.Data,
                options.AllowMerge, sameContainer && !moveId ? instanceId : null);
            if (!outcome.Ok)
            {
                if (outcome.Blocked != null && moveId && options.AllowSwap && !placement.IsAuto && outcome.Blocked.Occupants.Count == 1)
                {
                    var swap = SwapCore(from, entry, to, placement, outcome.Blocked.Occupants[0], commit, rules, ctx, options);
                    if (swap != null) return swap;
                }
                return outcome.Fail!;
            }
            resultId = outcome.FirstId;
        }

        var rearrange = sameContainer && plan.Reinserted;
        if (rearrange) plan.Deltas.Clear();

        if (!copy)
        {
            var qtyNow = qty;
            plan.Steps.Add(j =>
            {
                if (whole)
                {
                    if (plan.Reinserted) { if (!sameContainer) from.RemoveEntry(instanceId); return; }
                    var old = from.RemoveEntry(instanceId);
                    j.Emit(new InventoryChange(ChangeKind.Removed, from.Id, instanceId, def.Id, 0, -qtyNow, old.Placement), from);
                }
                else
                {
                    var e = from.Find(instanceId)!;
                    from.SetQuantity(instanceId, e.Quantity - qtyNow);
                    j.Emit(new InventoryChange(ChangeKind.QuantityChanged, from.Id, instanceId, def.Id, e.Quantity, -qtyNow, e.Placement), from);
                }
            });
        }
        foreach (var rule in rules) { var r = rule; plan.AfterSteps.Add(() => r.Apply(ctx)); }
        return OpsPlanner.Finish(plan, commit, qty, 0, resultId, null);
    }

    /// <summary>Returns null when the swap is not possible (caller reports the original failure).</summary>
    private static InventoryResult? SwapCore(ItemContainer from, ContainerEntry moving, ItemContainer to, Placement placement, string occupantId, bool commit, List<ITransferRule> rules, TransferContext ctx, MoveOptions options)
    {
        var occ = to.Find(occupantId);
        if (occ == null) return null;
        if (!from.Catalog.TryGet(moving.DefinitionId, out var movingDef) || !to.Catalog.TryGet(moving.DefinitionId, out var movingTargetDef)) return null;
        if (!to.Catalog.TryGet(occ.DefinitionId, out var occDef) || !from.Catalog.TryGet(occ.DefinitionId, out var occSourceDef)) return null;

        var movingId = moving.InstanceId;
        var oldPlacement = moving.Placement;
        var occOld = occ.Placement;
        var same = ReferenceEquals(from, to);
        var plan = new Plan();

        // A swap between two containers is two transfers: run the rules for the reverse move (occupant back to `from`) too.
        TransferContext? reverse = null;
        if (!same)
        {
            if (ctx.CopyInsteadOfMove || ctx.ConsumeAtTarget) return InventoryResult.Fail(InventoryError.NoSpace, "Cannot swap here.");
            reverse = new TransferContext(to, from, occ.Stack, occDef, occ.Quantity, oldPlacement, options.Wallet);
            foreach (var rule in rules)
            {
                var rr = rule.Check(reverse);
                if (!rr.Ok) return rr;
            }
            if (reverse.CopyInsteadOfMove || reverse.ConsumeAtTarget) return InventoryResult.Fail(InventoryError.NoSpace, "Cannot swap here.");
        }

        List<ContainerEntry> toView = new(to.Entries);
        toView.RemoveAll(e => e.InstanceId == occupantId || (same && e.InstanceId == movingId));
        var r1 = to.Layout.Resolve(new LayoutRequest(toView, to.Catalog, movingTargetDef, placement));
        if (!r1.Ok) return null;
        List<ContainerEntry> fromView;
        if (same) { fromView = toView; fromView.Add(new ContainerEntry(moving.Stack, r1.Placement)); }
        else { fromView = new(from.Entries); fromView.RemoveAll(e => e.InstanceId == movingId); }
        var r2 = from.Layout.Resolve(new LayoutRequest(fromView, from.Catalog, occSourceDef, oldPlacement));
        if (!r2.Ok) return null;

        if (!same)
        {
            plan.Deltas.Add(new StackDelta(from, movingDef, movingId, -moving.Quantity, false, true));
            plan.Deltas.Add(new StackDelta(from, occSourceDef, occupantId, occ.Quantity, true, false));
            plan.Deltas.Add(new StackDelta(to, occDef, occupantId, -occ.Quantity, false, true));
            plan.Deltas.Add(new StackDelta(to, movingTargetDef, movingId, moving.Quantity, true, false));
        }
        var newMovingPlacement = r1.Placement;
        var newOccPlacement = r2.Placement;
        var movingQty = moving.Quantity;
        var occQty = occ.Quantity;
        plan.Steps.Add(j =>
        {
            if (same)
            {
                from.SetPlacement(movingId, newMovingPlacement);
                from.SetPlacement(occupantId, newOccPlacement);
            }
            else
            {
                var a = from.RemoveEntry(movingId);
                var b = to.RemoveEntry(occupantId);
                to.InsertEntry(a.Stack, newMovingPlacement);
                from.InsertEntry(b.Stack, newOccPlacement);
            }
            j.Emit(new InventoryChange(ChangeKind.Moved, to.Id, movingId, movingDef.Id, movingQty, movingQty, newMovingPlacement, from.Id, oldPlacement), from, to);
            j.Emit(new InventoryChange(ChangeKind.Moved, from.Id, occupantId, occDef.Id, occQty, occQty, newOccPlacement, to.Id, occOld), from, to);
        });
        foreach (var rule in rules)
        {
            var r = rule;
            plan.AfterSteps.Add(() => r.Apply(ctx));
            if (reverse != null) plan.AfterSteps.Add(() => r.Apply(reverse));
        }
        return OpsPlanner.Finish(plan, commit, movingQty, 0, movingId, null);
    }

    /// <summary>Splits <paramref name="quantity"/> units off into a new stack in the same container.</summary>
    public static InventoryResult TrySplit(ItemContainer container, string instanceId, int quantity, Placement placement = default)
    {
        var entry = container.Find(instanceId);
        if (entry == null) return InventoryResult.Fail(InventoryError.NotFound, $"No stack '{instanceId}'.");
        if (quantity < 1) return InventoryResult.Fail(InventoryError.InvalidArgument, "Quantity must be at least 1.");
        if (quantity >= entry.Quantity) return InventoryResult.Fail(InventoryError.NotEnoughQuantity, "Cannot split off the whole stack.");
        return MoveCore(container, instanceId, container, placement, quantity, new MoveOptions { AllowMerge = false, AllowSwap = false }, true);
    }

    /// <summary>Merges as many units as fit from one stack into another of the same kind (containers may differ).</summary>
    public static InventoryResult TryMerge(ItemContainer from, string sourceInstanceId, ItemContainer to, string targetInstanceId)
    {
        var src = from.Find(sourceInstanceId);
        var dst = to.Find(targetInstanceId);
        if (src == null) return InventoryResult.Fail(InventoryError.NotFound, $"No stack '{sourceInstanceId}'.");
        if (dst == null) return InventoryResult.Fail(InventoryError.NotFound, $"No stack '{targetInstanceId}'.");
        if (ReferenceEquals(src, dst)) return InventoryResult.Fail(InventoryError.InvalidArgument, "Cannot merge a stack into itself.");
        if (src.DefinitionId != dst.DefinitionId) return InventoryResult.Fail(InventoryError.InvalidArgument, "Different items.");
        if (!from.Catalog.TryGet(src.DefinitionId, out var def) || !to.Catalog.TryGet(dst.DefinitionId, out var targetDef))
            return InventoryResult.Fail(InventoryError.UnknownItem, $"Unknown item '{src.DefinitionId}'.");
        if (src.Stack.Data.Count > 0 || dst.Stack.Data.Count > 0) return InventoryResult.Fail(InventoryError.InvalidArgument, "Stacks carry different data.");

        var take = Math.Min(src.Quantity, targetDef.StackRoom(dst.Quantity));
        if (take < 1) return InventoryResult.Fail(InventoryError.NoSpace, "Target stack is full.");

        var rules = CollectRules(from, to, MoveOptions.Default);
        var ctx = new TransferContext(from, to, src.Stack, def, take, Placement.Auto, null);
        foreach (var rule in rules)
        {
            var r = rule.Check(ctx);
            if (!r.Ok) return r;
        }

        var plan = new Plan();
        if (!ctx.CopyInsteadOfMove) OpsPlanner.PlanRemove(plan, from, def, src, take);
        if (!ctx.ConsumeAtTarget)
        {
            var dstId = dst.InstanceId;
            plan.Deltas.Add(new StackDelta(to, targetDef, dstId, take, false, false));
            plan.Steps.Add(j =>
            {
                var e = to.Find(dstId)!;
                to.SetQuantity(dstId, e.Quantity + take);
                j.Emit(new InventoryChange(ChangeKind.QuantityChanged, to.Id, dstId, targetDef.Id, e.Quantity, take, e.Placement), to);
            });
        }
        foreach (var rule in rules) { var r = rule; plan.AfterSteps.Add(() => r.Apply(ctx)); }
        return OpsPlanner.Finish(plan, true, take, 0, targetInstanceId, null);
    }
}
