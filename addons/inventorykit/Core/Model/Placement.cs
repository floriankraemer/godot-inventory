namespace InventoryKit;

public enum PlacementKind
{
    /// <summary>Let the layout choose (merge into a stack first, then the first free space).</summary>
    Auto = 0,
    /// <summary>A position in a <see cref="ListLayout"/>.</summary>
    Index = 1,
    /// <summary>A top-left cell in a <see cref="GridLayout"/>, optionally rotated.</summary>
    Grid = 2,
    /// <summary>A named slot in a <see cref="SlotLayout"/>.</summary>
    Slot = 3,
}

/// <summary>Where a stack sits inside a container. <c>default</c> is <see cref="Auto"/>.</summary>
public readonly record struct Placement(PlacementKind Kind, int Index, int X, int Y, bool Rotated, string? SlotId)
{
    public static Placement Auto => default;
    public static Placement AtIndex(int index) => new(PlacementKind.Index, index, 0, 0, false, null);
    public static Placement Grid(int x, int y, bool rotated = false) => new(PlacementKind.Grid, 0, x, y, rotated, null);
    public static Placement Slot(string slotId) => new(PlacementKind.Slot, 0, 0, 0, false, slotId);

    public bool IsAuto => Kind == PlacementKind.Auto;

    public override string ToString() => Kind switch
    {
        PlacementKind.Index => $"index {Index}",
        PlacementKind.Grid => Rotated ? $"grid {X},{Y} rotated" : $"grid {X},{Y}",
        PlacementKind.Slot => $"slot {SlotId}",
        _ => "auto",
    };
}
