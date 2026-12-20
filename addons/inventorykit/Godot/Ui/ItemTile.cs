using System;
using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>One stack drawn as a tinted rectangle with icon or label and a quantity badge. Starts drags.</summary>
public partial class ItemTile : Control
{
    private ItemContainer? _container;
    private ItemDefinition? _definition;
    private ItemStack? _stack;
    private IItemVisuals _visuals = new DefaultItemVisuals();
    private bool _showName;
    private bool _preview;

    public ItemTile()
    {
        MouseFilter = MouseFilterEnum.Pass; // drops fall through to the view behind the tile
    }

    /// <summary>Wide tiles (list rows) draw the full name left-aligned instead of initials.</summary>
    public bool ShowName { get => _showName; set { _showName = value; QueueRedraw(); } }

    public ItemStack? Stack => _stack;

    public void Setup(ItemContainer container, ContainerEntry entry, ItemDefinition definition, IItemVisuals visuals,
        Func<ItemDefinition, ItemStack, string>? tooltipExtra)
    {
        _container = container;
        _definition = definition;
        _stack = entry.Stack;
        _visuals = visuals;
        var tip = visuals.Tooltip(definition, _stack);
        var extra = tooltipExtra?.Invoke(definition, _stack);
        TooltipText = string.IsNullOrEmpty(extra) ? tip : tip + "\n" + extra;
        QueueRedraw();
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (_container == null || _stack == null || _definition == null) return default;
        int quantity = _stack.Quantity;
        if (Input.IsKeyPressed(Key.Shift) && quantity > 1) quantity = (quantity + 1) / 2;
        else if (Input.IsKeyPressed(Key.Ctrl)) quantity = 1;

        var ghost = new ItemTile { _preview = true, _showName = _showName, Size = Size, Modulate = new Color(1, 1, 1, 0.75f) };
        ghost._definition = _definition; ghost._stack = _stack; ghost._visuals = _visuals;
        var holder = new Control();
        holder.AddChild(ghost);
        ghost.Position = -atPosition;
        SetDragPreview(holder);

        return Variant.From(new DragPayload(_container, _stack.InstanceId, quantity));
    }

    public override void _Draw()
    {
        if (_definition == null || _stack == null) return;
        var rect = new Rect2(Vector2.Zero, Size).Grow(-1);
        var tint = _visuals.Tint(_definition);
        DrawRect(rect, tint);
        DrawRect(rect, tint.Lightened(0.35f), false, 1.5f);

        var font = ThemeDB.FallbackFont;
        int fontSize = ThemeDB.FallbackFontSize;
        var icon = _visuals.Icon(_definition, _stack);
        if (icon != null && !_showName)
        {
            DrawTextureRect(icon, rect.Grow(-3), false);
        }
        else
        {
            var text = _showName ? _definition.Name : _visuals.Label(_definition, _stack);
            var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
            var pos = _showName
                ? new Vector2(6, (Size.Y + textSize.Y) / 2 - 4)
                : new Vector2((Size.X - textSize.X) / 2, (Size.Y + textSize.Y) / 2 - 4);
            DrawString(font, pos + new Vector2(1, 1), text, HorizontalAlignment.Left, Size.X - 8, fontSize, new Color(0, 0, 0, 0.6f));
            DrawString(font, pos, text, HorizontalAlignment.Left, Size.X - 8, fontSize, Colors.White);
        }

        if (_stack.Quantity > 1)
        {
            var q = "x" + _stack.Quantity;
            var qs = font.GetStringSize(q, HorizontalAlignment.Left, -1, fontSize - 2);
            var badge = new Rect2(Size.X - qs.X - 8, Size.Y - qs.Y - 3, qs.X + 6, qs.Y + 1);
            DrawRect(badge, new Color(0, 0, 0, 0.65f));
            DrawString(font, new Vector2(badge.Position.X + 3, badge.End.Y - 4), q, HorizontalAlignment.Left, -1, fontSize - 2, Colors.White);
        }
        if (_preview) DrawRect(rect, Colors.White, false, 2f);
    }
}
