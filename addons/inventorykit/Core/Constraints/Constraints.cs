using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryKit;

/// <summary>
/// One pending change to one stack, as seen by constraints before anything is mutated.
/// <see cref="Delta"/> &gt; 0 adds units (to an existing stack, or a new stack when <see cref="NewStack"/>),
/// &lt; 0 removes units (<see cref="RemovesStack"/> when the stack disappears).
/// </summary>
public sealed record StackDelta(ItemContainer Container, ItemDefinition Definition, string InstanceId, int Delta, bool NewStack, bool RemovesStack);

/// <summary>All pending deltas of one operation (a move touches two containers, a swap four stacks).</summary>
public sealed class ChangeSet
{
    public ChangeSet(IEnumerable<StackDelta> deltas) => Deltas = deltas.ToList();
    public IReadOnlyList<StackDelta> Deltas { get; }
    public IEnumerable<StackDelta> For(ItemContainer container) => Deltas.Where(d => ReferenceEquals(d.Container, container));
    public IEnumerable<ItemContainer> Containers => Deltas.Select(d => d.Container).Distinct();
}

/// <summary>Whether count limits count stacks or units.</summary>
public enum CountMode { Stacks, Units }

/// <summary>What a container constraint sees: the container as it is now plus the deltas that would apply to it.</summary>
public sealed class ConstraintContext
{
    public ConstraintContext(ItemContainer container, ChangeSet changes)
    {
        Container = container; Changes = changes; Deltas = changes.For(container).ToList();
    }

    public ItemContainer Container { get; }
    public IItemCatalog Catalog => Container.Catalog;
    /// <summary>The whole operation (other containers included).</summary>
    public ChangeSet Changes { get; }
    /// <summary>Deltas for <see cref="Container"/> only.</summary>
    public IReadOnlyList<StackDelta> Deltas { get; }
    public IEnumerable<StackDelta> Incoming => Deltas.Where(d => d.Delta > 0);

    /// <summary>Total weight now (unknown definitions weigh 0).</summary>
    public double WeightBefore => Container.TotalWeight;
    /// <summary>Total weight after the deltas.</summary>
    public double WeightAfter => Container.TotalWeight + DeltaWeight(Deltas);
    public int CountAfter(CountMode mode) => CountBefore(mode) + DeltaCount(Deltas, mode, null);
    /// <summary>Stacks or units carrying <paramref name="tag"/> after the deltas.</summary>
    public int CountWithTagAfter(string tag, CountMode mode) => CountWithTagBefore(tag, mode) + DeltaCount(Deltas, mode, tag);

    internal int CountBefore(CountMode mode)
    {
        if (mode == CountMode.Stacks) return Container.Entries.Count;
        var n = 0;
        foreach (var e in Container.Entries) n += e.Quantity;
        return n;
    }

    internal int CountWithTagBefore(string tag, CountMode mode)
    {
        var n = 0;
        foreach (var e in Container.Entries)
            if (Catalog.TryGet(e.DefinitionId, out var d) && d.HasTag(tag)) n += mode == CountMode.Stacks ? 1 : e.Quantity;
        return n;
    }

    internal static double DeltaWeight(IEnumerable<StackDelta> deltas)
    {
        var w = 0.0;
        foreach (var d in deltas) w += d.Definition.Weight * d.Delta;
        return w;
    }

    internal static int DeltaCount(IEnumerable<StackDelta> deltas, CountMode mode, string? tag)
    {
        var n = 0;
        foreach (var d in deltas)
        {
            if (tag != null && !d.Definition.HasTag(tag)) continue;
            if (mode == CountMode.Units) n += d.Delta;
            else if (d.NewStack) n++;
            else if (d.RemovesStack) n--;
        }
        return n;
    }

    internal static string Num(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// A rule on one container. Constraints must only object to what the change makes worse: removing items from an
/// over-full container is always allowed. Return <see cref="InventoryResult.Pass"/> to allow.
/// </summary>
public interface IContainerConstraint
{
    /// <summary>Id used in JSON specs and diagnostics, e.g. "max_weight".</summary>
    string Type { get; }
    InventoryResult Check(ConstraintContext context);
}

/// <summary>What an inventory-wide constraint sees.</summary>
public sealed class InventoryConstraintContext
{
    public InventoryConstraintContext(Inventory inventory, ChangeSet changes) { Inventory = inventory; Changes = changes; }
    public Inventory Inventory { get; }
    public ChangeSet Changes { get; }
    /// <summary>Weight of the listed containers (all of the inventory when null/empty) before / after the deltas.</summary>
    public double WeightBefore(IReadOnlyCollection<string>? containerIds = null)
    {
        var w = 0.0;
        foreach (var c in Selected(containerIds)) w += c.TotalWeight;
        return w;
    }

    public double WeightAfter(IReadOnlyCollection<string>? containerIds = null)
    {
        var selected = Selected(containerIds);
        var w = WeightBefore(containerIds);
        foreach (var d in Changes.Deltas)
            if (selected.Any(c => ReferenceEquals(c, d.Container))) w += d.Definition.Weight * d.Delta;
        return w;
    }

    private List<ItemContainer> Selected(IReadOnlyCollection<string>? ids) =>
        ids == null || ids.Count == 0 ? Inventory.Containers.ToList() : Inventory.Containers.Where(c => ids.Contains(c.Id)).ToList();
}

/// <summary>A rule across all containers of an <see cref="Inventory"/> (e.g. total carried weight).</summary>
public interface IInventoryConstraint
{
    string Type { get; }
    InventoryResult Check(InventoryConstraintContext context);
}

// ------------------------------------------------------------------------------------------------ built-ins

/// <summary>Total weight of the container may not exceed <see cref="Max"/>. Fails with <see cref="InventoryError.Overweight"/>.</summary>
public sealed class MaxWeightConstraint(double max) : IContainerConstraint
{
    public double Max { get; } = max;
    public string Type => "max_weight";
    public InventoryResult Check(ConstraintContext context)
    {
        var after = context.WeightAfter;
        return after > Max + 1e-9 && after > context.WeightBefore + 1e-9
            ? InventoryResult.Fail(InventoryError.Overweight, $"Too heavy: {ConstraintContext.Num(after)} / {ConstraintContext.Num(Max)}.")
            : InventoryResult.Pass;
    }
}

/// <summary>At most <see cref="Max"/> stacks or units. Fails with <see cref="InventoryError.NoSpace"/>.</summary>
public sealed class MaxCountConstraint(int max, CountMode mode = CountMode.Stacks) : IContainerConstraint
{
    public int Max { get; } = max;
    public CountMode Mode { get; } = mode;
    public string Type => "max_count";
    public InventoryResult Check(ConstraintContext context)
    {
        var after = context.CountAfter(Mode);
        return after > Max && after > context.CountBefore(Mode)
            ? InventoryResult.Fail(InventoryError.NoSpace, "No room.")
            : InventoryResult.Pass;
    }
}

/// <summary>Only these item ids may enter (e.g. the spells a character class can learn). Fails with <see cref="InventoryError.ConstraintFailed"/>.</summary>
public sealed class AllowedIdsConstraint(IEnumerable<string> ids) : IContainerConstraint
{
    public IReadOnlySet<string> Ids { get; } = new HashSet<string>(ids, StringComparer.Ordinal);
    public string Type => "allowed_ids";
    public InventoryResult Check(ConstraintContext context)
    {
        foreach (var d in context.Incoming)
            if (!Ids.Contains(d.Definition.Id)) return InventoryResult.Fail(InventoryError.ConstraintFailed, "Not allowed here.");
        return InventoryResult.Pass;
    }
}

/// <summary>
/// Tag rules for entering items: at least one of <see cref="RequireAny"/> (if any given), all of
/// <see cref="RequireAll"/>, none of <see cref="Forbid"/>. Fails with <see cref="InventoryError.ConstraintFailed"/>.
/// </summary>
public sealed class TagFilterConstraint(IEnumerable<string>? requireAny = null, IEnumerable<string>? requireAll = null, IEnumerable<string>? forbid = null) : IContainerConstraint
{
    public IReadOnlySet<string> RequireAny { get; } = new HashSet<string>(requireAny ?? []);
    public IReadOnlySet<string> RequireAll { get; } = new HashSet<string>(requireAll ?? []);
    public IReadOnlySet<string> Forbid { get; } = new HashSet<string>(forbid ?? []);
    public string Type => "tag_filter";
    public InventoryResult Check(ConstraintContext context)
    {
        foreach (var d in context.Incoming)
        {
            var def = d.Definition;
            if (RequireAny.Count > 0 && !RequireAny.Any(def.HasTag)) return InventoryResult.Fail(InventoryError.ConstraintFailed, "Not allowed here.");
            if (!RequireAll.All(def.HasTag)) return InventoryResult.Fail(InventoryError.ConstraintFailed, "Not allowed here.");
            if (Forbid.Any(def.HasTag)) return InventoryResult.Fail(InventoryError.ConstraintFailed, "Not allowed here.");
        }
        return InventoryResult.Pass;
    }
}

/// <summary>At most <see cref="Max"/> stacks/units with <see cref="Tag"/> (e.g. two rings). Fails with <see cref="InventoryError.ConstraintFailed"/>.</summary>
public sealed class MaxWithTagConstraint(string tag, int max, CountMode mode = CountMode.Stacks) : IContainerConstraint
{
    public string Tag { get; } = tag;
    public int Max { get; } = max;
    public CountMode Mode { get; } = mode;
    public string Type => "max_with_tag";
    public InventoryResult Check(ConstraintContext context)
    {
        var after = context.CountWithTagAfter(Tag, Mode);
        return after > Max && after > context.CountWithTagBefore(Tag, Mode)
            ? InventoryResult.Fail(InventoryError.ConstraintFailed, $"Too many '{Tag}' items.")
            : InventoryResult.Pass;
    }
}

/// <summary>Wraps a delegate, for one-off rules in code.</summary>
public sealed class PredicateConstraint(string type, Func<ConstraintContext, InventoryResult> check) : IContainerConstraint
{
    public string Type { get; } = type;
    public InventoryResult Check(ConstraintContext context) => check(context);
}

/// <summary>Weight summed over several containers of one inventory (all when none listed). Fails with <see cref="InventoryError.Overweight"/>.</summary>
public sealed class TotalWeightConstraint(double max, params string[] containerIds) : IInventoryConstraint
{
    public double Max { get; } = max;
    public IReadOnlyList<string> ContainerIds { get; } = containerIds;
    public string Type => "total_weight";
    public InventoryResult Check(InventoryConstraintContext context)
    {
        var after = context.WeightAfter(ContainerIds);
        return after > Max + 1e-9 && after > context.WeightBefore(ContainerIds) + 1e-9
            ? InventoryResult.Fail(InventoryError.Overweight, $"Too heavy: {ConstraintContext.Num(after)} / {ConstraintContext.Num(Max)}.")
            : InventoryResult.Pass;
    }
}
