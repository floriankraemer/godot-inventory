using System;
using System.Collections.Generic;

namespace InventoryKit;

/// <summary>A stack inside a container together with its resolved (never Auto) placement.</summary>
public sealed class ContainerEntry
{
    public ContainerEntry(ItemStack stack, Placement placement) { Stack = stack; Placement = placement; }
    public ItemStack Stack { get; }
    public Placement Placement { get; internal set; }
    public string InstanceId => Stack.InstanceId;
    public string DefinitionId => Stack.DefinitionId;
    public int Quantity => Stack.Quantity;
    public override string ToString() => $"{Stack} @ {Placement}";
}

/// <summary>Input for <see cref="ILayout.Resolve"/>.</summary>
public sealed class LayoutRequest
{
    private static readonly IReadOnlySet<string> Nothing = new HashSet<string>();

    public LayoutRequest(IReadOnlyList<ContainerEntry> entries, IItemCatalog catalog, ItemDefinition definition, Placement requested, IReadOnlySet<string>? ignore = null)
    {
        Entries = entries; Catalog = catalog; Definition = definition; Requested = requested; Ignore = ignore ?? Nothing;
    }

    /// <summary>Current entries of the container.</summary>
    public IReadOnlyList<ContainerEntry> Entries { get; }
    public IItemCatalog Catalog { get; }
    /// <summary>Definition of the stack that needs a place.</summary>
    public ItemDefinition Definition { get; }
    public Placement Requested { get; }
    /// <summary>Instance ids to treat as absent (they are leaving in the same operation, e.g. the moved stack or a swap partner).</summary>
    public IReadOnlySet<string> Ignore { get; }
}

/// <summary>Result of <see cref="ILayout.Resolve"/>.</summary>
public sealed class PlacementResult
{
    private static readonly IReadOnlyList<string> None = Array.Empty<string>();

    private PlacementResult(bool ok, Placement placement, InventoryError error, string detail, IReadOnlyList<string> occupants)
    {
        Ok = ok; Placement = placement; Error = error; Detail = detail; Occupants = occupants;
    }

    public bool Ok { get; }
    /// <summary>The resolved placement (never Auto) when <see cref="Ok"/>.</summary>
    public Placement Placement { get; }
    public InventoryError Error { get; }
    public string Detail { get; }
    /// <summary>
    /// On failure for an explicit placement: instance ids of the entries that block it (not in Ignore).
    /// <see cref="InventoryOps.TryMove"/> uses this to attempt a swap when exactly one entry blocks.
    /// </summary>
    public IReadOnlyList<string> Occupants { get; }

    public static PlacementResult Success(Placement placement) => new(true, placement, InventoryError.None, "", None);
    public static PlacementResult Fail(InventoryError error, string detail, IReadOnlyList<string>? occupants = null) =>
        new(false, default, error, detail, occupants ?? None);
}

/// <summary>
/// Owns the spatial rules of a container: where a new stack may go. Layouts are stateless; the container's entries
/// are passed in. Merging into existing stacks is done by <see cref="InventoryOps"/>, not by layouts.
/// </summary>
public interface ILayout
{
    /// <summary>"list", "grid", "slots" or a custom id.</summary>
    string Type { get; }

    /// <summary>
    /// Finds a place for one new stack of <see cref="LayoutRequest.Definition"/>.
    /// Auto picks the first free spot; an explicit placement is checked as given.
    /// A placement of the wrong kind for this layout fails with <see cref="InventoryError.InvalidArgument"/>.
    /// </summary>
    PlacementResult Resolve(LayoutRequest request);

    /// <summary>True if <paramref name="placement"/> (of this layout's kind) is valid for the definition, ignoring occupancy.</summary>
    bool Accepts(ItemDefinition definition, Placement placement);
}
