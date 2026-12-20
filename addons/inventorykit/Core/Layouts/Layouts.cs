using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryKit;

/// <summary>
/// A simple ordered list. Each stack uses <see cref="ItemDefinition.SlotCost"/> slots; the sum may not exceed
/// <see cref="MaxSlots"/> (null = unlimited). Placements are <see cref="PlacementKind.Index"/>; indices are unique
/// per entry and Auto picks the lowest free index. An explicit index taken by another entry reports that entry
/// as occupant.
/// </summary>
public sealed class ListLayout : ILayout
{
    public ListLayout(int? maxSlots = null)
    {
        if (maxSlots < 0) throw new ArgumentOutOfRangeException(nameof(maxSlots));
        MaxSlots = maxSlots;
    }

    public string Type => "list";
    public int? MaxSlots { get; }

    /// <summary>Slots used by <paramref name="entries"/> (skipping ignored ids).</summary>
    public int UsedSlots(IReadOnlyList<ContainerEntry> entries, IItemCatalog catalog, IReadOnlySet<string>? ignore = null)
    {
        var used = 0;
        foreach (var e in entries)
        {
            if (ignore != null && ignore.Contains(e.InstanceId)) continue;
            used += catalog.TryGet(e.DefinitionId, out var d) ? Math.Max(0, d.SlotCost) : 1;
        }
        return used;
    }

    public PlacementResult Resolve(LayoutRequest request)
    {
        var requested = request.Requested;
        if (requested.Kind != PlacementKind.Auto && requested.Kind != PlacementKind.Index)
            return PlacementResult.Fail(InventoryError.InvalidArgument, "Not a list placement.");

        var live = new List<ContainerEntry>();
        foreach (var e in request.Entries) if (!request.Ignore.Contains(e.InstanceId)) live.Add(e);

        int index;
        if (requested.IsAuto)
        {
            var taken = new HashSet<int>();
            foreach (var e in live) if (e.Placement.Kind == PlacementKind.Index) taken.Add(e.Placement.Index);
            index = 0;
            while (taken.Contains(index)) index++;
        }
        else
        {
            index = requested.Index;
            if (index < 0) return PlacementResult.Fail(InventoryError.InvalidArgument, "Negative index.");
            var occupants = new List<string>();
            foreach (var e in live) if (e.Placement.Kind == PlacementKind.Index && e.Placement.Index == index) occupants.Add(e.InstanceId);
            if (occupants.Count > 0) return PlacementResult.Fail(InventoryError.NoSpace, "Slot is taken.", occupants);
        }

        if (MaxSlots != null && UsedSlots(live, request.Catalog) + Math.Max(0, request.Definition.SlotCost) > MaxSlots)
            return PlacementResult.Fail(InventoryError.NoSpace, "No free slot.");
        return PlacementResult.Success(Placement.AtIndex(index));
    }

    public bool Accepts(ItemDefinition definition, Placement placement) => placement.Kind == PlacementKind.Index && placement.Index >= 0;
}

/// <summary>
/// A Width x Height grid. Stacks cover <see cref="ItemDefinition.Size"/> cells (rotated if the placement says so and
/// both <see cref="AllowRotation"/> and <see cref="ItemDefinition.CanRotate"/> are set). Auto scans rows top-down,
/// columns left-right, unrotated first, then rotated.
/// </summary>
public sealed class GridLayout : ILayout
{
    public GridLayout(int width, int height, bool allowRotation = true)
    {
        if (width < 1) throw new ArgumentOutOfRangeException(nameof(width));
        if (height < 1) throw new ArgumentOutOfRangeException(nameof(height));
        Width = width; Height = height; AllowRotation = allowRotation;
    }

    public string Type => "grid";
    public int Width { get; }
    public int Height { get; }
    public bool AllowRotation { get; }

    /// <summary>Footprint of a definition at a placement (applies rotation).</summary>
    public static GridSize Footprint(ItemDefinition definition, Placement placement) =>
        placement.Rotated ? definition.Size.Rotated : definition.Size;

    /// <summary>Instance id covering cell (x, y), or null.</summary>
    public string? OccupantAt(IReadOnlyList<ContainerEntry> entries, IItemCatalog catalog, int x, int y)
    {
        foreach (var e in entries)
        {
            if (e.Placement.Kind != PlacementKind.Grid) continue;
            var size = SizeOf(e, catalog);
            if (x >= e.Placement.X && x < e.Placement.X + size.Width && y >= e.Placement.Y && y < e.Placement.Y + size.Height) return e.InstanceId;
        }
        return null;
    }

    private static GridSize SizeOf(ContainerEntry e, IItemCatalog catalog) =>
        catalog.TryGet(e.DefinitionId, out var d) ? Footprint(d, e.Placement) : GridSize.One;

    private bool RotationOk(ItemDefinition definition, Placement placement) => !placement.Rotated || (AllowRotation && definition.CanRotate);

    private bool InBounds(GridSize size, int x, int y) => x >= 0 && y >= 0 && x + size.Width <= Width && y + size.Height <= Height;

    private static List<string> Overlapping(LayoutRequest r, int x, int y, GridSize size)
    {
        var found = new List<string>();
        foreach (var e in r.Entries)
        {
            if (e.Placement.Kind != PlacementKind.Grid || r.Ignore.Contains(e.InstanceId)) continue;
            var o = SizeOf(e, r.Catalog);
            if (x < e.Placement.X + o.Width && e.Placement.X < x + size.Width && y < e.Placement.Y + o.Height && e.Placement.Y < y + size.Height)
                found.Add(e.InstanceId);
        }
        return found;
    }

    public PlacementResult Resolve(LayoutRequest request)
    {
        var requested = request.Requested;
        var def = request.Definition;
        if (requested.Kind != PlacementKind.Auto && requested.Kind != PlacementKind.Grid)
            return PlacementResult.Fail(InventoryError.InvalidArgument, "Not a grid placement.");

        if (requested.IsAuto)
        {
            for (var pass = 0; pass < 2; pass++)
            {
                var rotated = pass == 1;
                if (rotated && !(AllowRotation && def.CanRotate && def.Size.Width != def.Size.Height)) continue;
                var size = rotated ? def.Size.Rotated : def.Size;
                for (var y = 0; y + size.Height <= Height; y++)
                    for (var x = 0; x + size.Width <= Width; x++)
                        if (Overlapping(request, x, y, size).Count == 0) return PlacementResult.Success(Placement.Grid(x, y, rotated));
            }
            return PlacementResult.Fail(InventoryError.NoSpace, "No room.");
        }

        if (!RotationOk(def, requested)) return PlacementResult.Fail(InventoryError.InvalidArgument, "This item cannot be rotated.");
        var fp = Footprint(def, requested);
        if (!InBounds(fp, requested.X, requested.Y)) return PlacementResult.Fail(InventoryError.NoSpace, "Outside the grid.");
        var occupants = Overlapping(request, requested.X, requested.Y, fp);
        if (occupants.Count > 0) return PlacementResult.Fail(InventoryError.NoSpace, "Occupied.", occupants);
        return PlacementResult.Success(requested);
    }

    public bool Accepts(ItemDefinition definition, Placement placement) =>
        placement.Kind == PlacementKind.Grid && RotationOk(definition, placement) && InBounds(Footprint(definition, placement), placement.X, placement.Y);
}

/// <summary>One named slot of a <see cref="SlotLayout"/>, e.g. "weapon". Holds at most one stack.</summary>
public sealed class SlotDefinition
{
    public SlotDefinition(string id, string? label = null) { Id = id; Label = label ?? id; }

    public string Id { get; }
    public string Label { get; }
    /// <summary>Item must carry at least one of these tags (empty = any).</summary>
    public IReadOnlySet<string> AcceptTags { get; init; } = new HashSet<string>();
    /// <summary>Item id must be one of these (empty = any).</summary>
    public IReadOnlySet<string> AcceptIds { get; init; } = new HashSet<string>();
    /// <summary>Extra custom test, combined with the sets above by AND.</summary>
    public Func<ItemDefinition, bool>? Predicate { get; init; }

    public bool Accepts(ItemDefinition definition) =>
        (AcceptTags.Count == 0 || AcceptTags.Any(definition.HasTag)) &&
        (AcceptIds.Count == 0 || AcceptIds.Contains(definition.Id)) &&
        (Predicate == null || Predicate(definition));

    public static SlotDefinition WithTags(string id, params string[] tags) => new(id) { AcceptTags = new HashSet<string>(tags) };
    public static SlotDefinition WithIds(string id, params string[] ids) => new(id) { AcceptIds = new HashSet<string>(ids) };
}

/// <summary>
/// Named slots (equipment, quick bar, ...). Each slot holds one stack and has its own accept filter.
/// Auto picks the first empty slot that accepts the item; a wrong slot fails with <see cref="InventoryError.SlotRejected"/>,
/// an occupied one with <see cref="InventoryError.NoSpace"/> and the occupant listed.
/// </summary>
public sealed class SlotLayout : ILayout
{
    public SlotLayout(IEnumerable<SlotDefinition> slots)
    {
        Slots = slots.ToList();
        if (Slots.Select(s => s.Id).Distinct().Count() != Slots.Count) throw new ArgumentException("Slot ids must be unique.", nameof(slots));
    }

    public SlotLayout(params SlotDefinition[] slots) : this((IEnumerable<SlotDefinition>)slots) { }

    public string Type => "slots";
    public IReadOnlyList<SlotDefinition> Slots { get; }

    public SlotDefinition? Find(string slotId) => Slots.FirstOrDefault(s => s.Id == slotId);

    /// <summary>Slots that accept the definition, in declaration order.</summary>
    public IEnumerable<SlotDefinition> SlotsFor(ItemDefinition definition) => Slots.Where(s => s.Accepts(definition));

    public PlacementResult Resolve(LayoutRequest request)
    {
        var requested = request.Requested;
        var def = request.Definition;
        if (requested.Kind != PlacementKind.Auto && requested.Kind != PlacementKind.Slot)
            return PlacementResult.Fail(InventoryError.InvalidArgument, "Not a slot placement.");

        string? OccupantOf(string slotId)
        {
            foreach (var e in request.Entries)
                if (!request.Ignore.Contains(e.InstanceId) && e.Placement.Kind == PlacementKind.Slot && e.Placement.SlotId == slotId) return e.InstanceId;
            return null;
        }

        if (!requested.IsAuto)
        {
            var slot = Find(requested.SlotId ?? "");
            if (slot == null) return PlacementResult.Fail(InventoryError.InvalidArgument, $"Unknown slot '{requested.SlotId}'.");
            if (!slot.Accepts(def)) return PlacementResult.Fail(InventoryError.SlotRejected, $"Does not fit the {slot.Label} slot.");
            var occupant = OccupantOf(slot.Id);
            if (occupant != null) return PlacementResult.Fail(InventoryError.NoSpace, "Slot is taken.", new[] { occupant });
            return PlacementResult.Success(Placement.Slot(slot.Id));
        }

        var anyAccepting = false;
        foreach (var slot in SlotsFor(def))
        {
            anyAccepting = true;
            if (OccupantOf(slot.Id) == null) return PlacementResult.Success(Placement.Slot(slot.Id));
        }
        return anyAccepting
            ? PlacementResult.Fail(InventoryError.NoSpace, "No free slot.")
            : PlacementResult.Fail(InventoryError.SlotRejected, "No slot accepts this item.");
    }

    public bool Accepts(ItemDefinition definition, Placement placement)
    {
        if (placement.Kind != PlacementKind.Slot) return false;
        var slot = Find(placement.SlotId ?? "");
        return slot != null && slot.Accepts(definition);
    }
}
