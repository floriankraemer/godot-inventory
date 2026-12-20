using System;
using System.Collections.Generic;
using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>Shows a <see cref="SlotLayout"/> container as one labeled box per slot. A drop on a box targets that slot.</summary>
public partial class EquipmentView : ContainerView
{
    private const float LabelHeight = 18;
    private float _boxSize = 56;
    private int _columns = 3;

    public float BoxSize { get => _boxSize; set { _boxSize = Math.Max(24, value); OnContainerAssigned(); QueueRebuild(); } }
    public int Columns { get => _columns; set { _columns = Math.Max(1, value); OnContainerAssigned(); QueueRebuild(); } }

    private SlotLayout? Layout => Container?.Layout as SlotLayout;

    private Rect2 BoxRect(int index)
    {
        int col = index % _columns, row = index / _columns;
        float pad = 6;
        return new Rect2(pad + col * (_boxSize + pad), row * (_boxSize + LabelHeight + pad) + LabelHeight, _boxSize, _boxSize);
    }

    protected override void OnContainerAssigned()
    {
        var l = Layout;
        if (l == null) { CustomMinimumSize = Vector2.Zero; return; }
        int rows = (l.Slots.Count + _columns - 1) / _columns;
        CustomMinimumSize = new Vector2(6 + _columns * (_boxSize + 6), rows * (_boxSize + LabelHeight + 6));
        QueueRedraw();
    }

    protected override void Rebuild()
    {
        ClearTiles();
        var l = Layout;
        if (Container == null || l == null) return;
        foreach (var entry in Container.Entries)
        {
            int index = IndexOfSlot(l, entry.Placement.SlotId);
            if (index < 0) continue;
            var rect = BoxRect(index);
            var tile = AddTile(entry);
            tile.Position = rect.Position;
            tile.Size = rect.Size;
        }
    }

    private static int IndexOfSlot(SlotLayout l, string? id)
    {
        for (int i = 0; i < l.Slots.Count; i++) if (l.Slots[i].Id == id) return i;
        return -1;
    }

    public override void _Draw()
    {
        var l = Layout;
        if (l == null) return;
        var font = ThemeDB.FallbackFont;
        for (int i = 0; i < l.Slots.Count; i++)
        {
            var r = BoxRect(i);
            DrawRect(r, new Color(0.1f, 0.1f, 0.12f, 0.9f));
            DrawRect(r, new Color(1, 1, 1, 0.25f), false, 1.5f);
            DrawString(font, new Vector2(r.Position.X, r.Position.Y - 4), l.Slots[i].Label, HorizontalAlignment.Left, _boxSize, ThemeDB.FallbackFontSize - 2, new Color(1, 1, 1, 0.8f));
        }
    }

    private int SlotIndexAt(Vector2 p)
    {
        var l = Layout;
        if (l == null) return -1;
        for (int i = 0; i < l.Slots.Count; i++) if (BoxRect(i).HasPoint(p)) return i;
        return -1;
    }

    protected override Placement PlacementAt(Vector2 p, DragPayload payload)
    {
        int i = SlotIndexAt(p);
        return i < 0 ? Placement.Auto : Placement.Slot(Layout!.Slots[i].Id);
    }

    protected override Rect2 HighlightRect(Vector2 p, Placement placement, DragPayload payload)
    {
        var l = Layout;
        if (l == null) return new Rect2();
        int i = placement.Kind == PlacementKind.Slot ? IndexOfSlot(l, placement.SlotId) : -1;
        return i < 0 ? new Rect2(0, 0, Size.X, Size.Y) : BoxRect(i);
    }
}
