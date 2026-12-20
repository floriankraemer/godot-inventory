using System;
using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>
/// Shows a <see cref="GridLayout"/> container as a grid of cells. A drop targets the cell under the pointer
/// (clamped so the item stays inside). While dragging, press R or the right mouse button to rotate the item if
/// the item and the layout allow it.
/// </summary>
public partial class GridView : ContainerView
{
    private float _cellSize = 48;
    private bool _rotateDrop;

    public float CellSize
    {
        get => _cellSize;
        set { _cellSize = Math.Max(8, value); OnContainerAssigned(); QueueRebuild(); }
    }

    private GridLayout? Layout => Container?.Layout as GridLayout;

    protected override void OnContainerAssigned()
    {
        var l = Layout;
        CustomMinimumSize = l == null ? Vector2.Zero : new Vector2(l.Width * _cellSize, l.Height * _cellSize);
        QueueRedraw();
    }

    protected override void Rebuild()
    {
        ClearTiles();
        if (Container == null || Layout == null) return;
        foreach (var entry in Container.Entries)
        {
            if (!Container.Catalog.TryGet(entry.DefinitionId, out var def)) continue;
            var size = GridLayout.Footprint(def, entry.Placement);
            var tile = AddTile(entry);
            tile.Position = new Vector2(entry.Placement.X * _cellSize, entry.Placement.Y * _cellSize);
            tile.Size = new Vector2(size.Width * _cellSize, size.Height * _cellSize);
        }
    }

    public override void _Draw()
    {
        var l = Layout;
        if (l == null) return;
        var w = l.Width * _cellSize;
        var h = l.Height * _cellSize;
        DrawRect(new Rect2(0, 0, w, h), new Color(0.1f, 0.1f, 0.12f, 0.9f));
        var line = new Color(1, 1, 1, 0.15f);
        for (int x = 0; x <= l.Width; x++) DrawLine(new Vector2(x * _cellSize, 0), new Vector2(x * _cellSize, h), line);
        for (int y = 0; y <= l.Height; y++) DrawLine(new Vector2(0, y * _cellSize), new Vector2(w, y * _cellSize), line);
    }

    public override void _Input(InputEvent @event)
    {
        if (!GetViewport().GuiIsDragging()) return;
        bool toggle = @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.R }
            || @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right };
        if (toggle) _rotateDrop = !_rotateDrop;
    }

    protected override void OnDragEnded() => _rotateDrop = false;

    private GridSize FootprintOf(DragPayload payload, bool rotated)
    {
        var def = Container != null && payload.Entry is { } e && Container.Catalog.TryGet(e.DefinitionId, out var d) ? d : null;
        if (def == null) return GridSize.One;
        return GridLayout.Footprint(def, Placement.Grid(0, 0, rotated));
    }

    private bool CanRotate(DragPayload payload)
    {
        var l = Layout;
        return l != null && l.AllowRotation && payload.Entry is { } e && Container!.Catalog.TryGet(e.DefinitionId, out var d) && d.CanRotate;
    }

    protected override Placement PlacementAt(Vector2 p, DragPayload payload)
    {
        var l = Layout;
        if (l == null) return Placement.Auto;
        bool rotated = _rotateDrop && CanRotate(payload);
        var fp = FootprintOf(payload, rotated);
        int x = Math.Clamp((int)Math.Floor(p.X / _cellSize), 0, Math.Max(0, l.Width - fp.Width));
        int y = Math.Clamp((int)Math.Floor(p.Y / _cellSize), 0, Math.Max(0, l.Height - fp.Height));
        return Placement.Grid(x, y, rotated);
    }

    protected override Rect2 HighlightRect(Vector2 p, Placement placement, DragPayload payload)
    {
        var fp = FootprintOf(payload, placement.Rotated);
        return new Rect2(placement.X * _cellSize, placement.Y * _cellSize, fp.Width * _cellSize, fp.Height * _cellSize);
    }
}
