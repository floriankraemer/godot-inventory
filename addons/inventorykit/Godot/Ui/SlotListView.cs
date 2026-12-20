using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>
/// Shows a <see cref="ListLayout"/> container as vertical rows. A bounded list shows MaxSlots rows, an unbounded
/// one shows its stacks plus one empty row. Rows are sorted by index (indices may be sparse). Dropping on a filled row targets that entry's placement, on an empty row it lets
/// the layout choose (Auto).
/// </summary>
public partial class SlotListView : ContainerView
{
    private float _rowHeight = 34;
    private int _rows;
    private int _filled;
    private List<ContainerEntry> _rowEntries = new();

    public float RowHeight
    {
        get => _rowHeight;
        set { _rowHeight = Math.Max(16, value); QueueRebuild(); }
    }

    protected override void OnContainerAssigned() => UpdateSize();

    private void UpdateSize()
    {
        int count = Container?.Entries.Count ?? 0;
        var max = (Container?.Layout as ListLayout)?.MaxSlots;
        _rows = Math.Max(max ?? (count + 1), count);
        CustomMinimumSize = new Vector2(CustomMinimumSize.X == 0 ? 180 : CustomMinimumSize.X, _rows * _rowHeight);
    }

    protected override void Rebuild()
    {
        ClearTiles();
        if (Container == null) return;
        UpdateSize();
        var entries = Container.Entries.OrderBy(e => e.Placement.Index).ToList();
        _rowEntries = entries;
        _filled = entries.Count;
        _rows = Math.Max(_rows, entries.Count);
        CustomMinimumSize = new Vector2(CustomMinimumSize.X, _rows * _rowHeight);
        for (int i = 0; i < entries.Count; i++)
        {
            var tile = AddTile(entries[i]);
            tile.ShowName = true;
            tile.Position = new Vector2(0, i * _rowHeight);
            tile.Size = new Vector2(Size.X, _rowHeight);
        }
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what == NotificationResized) QueueRebuild();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _rows; i++)
        {
            var r = new Rect2(0, i * _rowHeight, Size.X, _rowHeight).Grow(-1);
            DrawRect(r, i < _filled ? new Color(0, 0, 0, 0) : new Color(0.1f, 0.1f, 0.12f, 0.9f));
            DrawRect(r, new Color(1, 1, 1, 0.15f), false);
        }
    }

    protected override Placement PlacementAt(Vector2 p, DragPayload payload)
    {
        int row = (int)Math.Floor(p.Y / _rowHeight);
        // Indices can be sparse after removals, so use the placement of the entry the row shows (enables swap).
        return row >= 0 && row < _rowEntries.Count ? _rowEntries[row].Placement : Placement.Auto;
    }

    protected override Rect2 HighlightRect(Vector2 p, Placement placement, DragPayload payload)
    {
        int row = Math.Clamp((int)Math.Floor(p.Y / _rowHeight), 0, Math.Max(0, _rows - 1));
        return new Rect2(0, row * _rowHeight, Size.X, _rowHeight);
    }
}
