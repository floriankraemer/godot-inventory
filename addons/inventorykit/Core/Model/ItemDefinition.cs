using System;
using System.Collections.Generic;

namespace InventoryKit;

/// <summary>Size of an item on a grid, in cells.</summary>
public readonly record struct GridSize(int Width, int Height)
{
    public static readonly GridSize One = new(1, 1);
    public GridSize Rotated => new(Height, Width);
    public int Area => Width * Height;
    // Explicit: the record's generated printer would recurse through Rotated forever.
    public override string ToString() => $"{Width}x{Height}";
}

/// <summary>
/// The static description of an item kind. Immutable; shared by every stack of that kind.
/// Every limit-related field has a neutral default so a game only sets what it uses.
/// </summary>
public sealed class ItemDefinition
{
    private static readonly HashSet<string> NoTags = new(StringComparer.Ordinal);

    public ItemDefinition(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Item id must not be empty.", nameof(id));
        Id = id;
    }

    public string Id { get; }

    private string? _name;
    /// <summary>Display name; falls back to <see cref="Id"/>.</summary>
    public string Name { get => _name ?? Id; init => _name = value; }

    public IReadOnlySet<string> Tags { get; init; } = NoTags;

    /// <summary>Weight of one unit. 0 = weightless.</summary>
    public double Weight { get; init; }

    /// <summary>Slots one stack uses in a <see cref="ListLayout"/>. Default 1.</summary>
    public int SlotCost { get; init; } = 1;

    /// <summary>Footprint in a <see cref="GridLayout"/>. Default 1x1.</summary>
    public GridSize Size { get; init; } = GridSize.One;

    /// <summary>May a grid layout place this item rotated by 90 degrees.</summary>
    public bool CanRotate { get; init; }

    /// <summary>Units per stack. 1 = does not stack, 0 = unlimited.</summary>
    public int MaxStack { get; init; } = 1;

    /// <summary>Game-specific data (price, stats, equipment slot, ...).</summary>
    public PropertyBag Props { get; init; } = new();

    public bool IsStackable => MaxStack != 1;
    public bool HasTag(string tag) => Tags.Contains(tag);

    /// <summary>How many more units fit on a stack that holds <paramref name="quantity"/>.</summary>
    public int StackRoom(int quantity) => MaxStack == 0 ? int.MaxValue - quantity : Math.Max(0, MaxStack - quantity);

    public override string ToString() => Id;
}
