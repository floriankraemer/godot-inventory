using System;
using System.Collections.Generic;
using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>
/// Base for widgets that show one <see cref="ItemContainer"/> and accept drops onto it. Subclasses decide how
/// entries are laid out and which <see cref="Placement"/> a mouse position means. All state changes go through
/// <see cref="DropRouter.Handler"/>.
/// <para>Godot only calls the drop callback when the drop is allowed, so a refused drop is reported when the
/// drag ends over the view: <see cref="DropRouter.Rejected"/> fires with the last refusal seen.</para>
/// </summary>
public abstract partial class ContainerView : Control
{
    private ItemContainer? _container;
    private bool _subscribed;
    private bool _rebuildQueued;
    private Control? _hover;
    private InventoryResult? _lastRefusal;
    private bool _pointerInside;

    /// <summary>Holds the tiles. Created by the base class.</summary>
    protected Control Tiles { get; }
    private readonly HighlightLayer _overlay = new();

    protected ContainerView()
    {
        Tiles = new Control { MouseFilter = MouseFilterEnum.Ignore };
        Tiles.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(Tiles);
        _overlay.MouseFilter = MouseFilterEnum.Ignore;
        _overlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_overlay);
        MouseFilter = MouseFilterEnum.Stop;
    }

    public ItemContainer? Container
    {
        get => _container;
        set
        {
            if (ReferenceEquals(_container, value)) return;
            Unsubscribe();
            _container = value;
            if (IsInsideTree()) Subscribe();
            OnContainerAssigned();
            QueueRebuild();
        }
    }

    public IItemVisuals Visuals { get; set; } = new DefaultItemVisuals();
    public DropRouter Router { get; set; } = new DropRouter();
    /// <summary>Extra tooltip line per tile (for example a price).</summary>
    public Func<ItemDefinition, ItemStack, string>? TooltipExtra { get; set; }

    // ---- subclass contract

    /// <summary>Called after <see cref="Container"/> changed, before the rebuild (resize, etc.).</summary>
    protected virtual void OnContainerAssigned() { }
    /// <summary>Remove and recreate tiles for the current container state.</summary>
    protected abstract void Rebuild();
    /// <summary>The placement a drop at <paramref name="localPosition"/> means.</summary>
    protected abstract Placement PlacementAt(Vector2 localPosition, DragPayload payload);
    /// <summary>Area to highlight for a drop with this placement (local coordinates).</summary>
    protected abstract Rect2 HighlightRect(Vector2 localPosition, Placement placement, DragPayload payload);

    // ---- lifecycle

    public override void _EnterTree() => Subscribe();
    public override void _ExitTree() => Unsubscribe();

    private void Subscribe()
    {
        if (_subscribed || _container == null) return;
        _container.Changed += OnContainerChanged;
        _subscribed = true;
        _subscribedTo = _container;
        QueueRebuild();
    }

    private ItemContainer? _subscribedTo;

    private void Unsubscribe()
    {
        if (!_subscribed || _subscribedTo == null) return;
        _subscribedTo.Changed -= OnContainerChanged;
        _subscribed = false;
        _subscribedTo = null;
    }

    private void OnContainerChanged(ItemContainer container, IReadOnlyList<InventoryChange> changes) => QueueRebuild();

    protected void QueueRebuild()
    {
        if (_rebuildQueued) return;
        _rebuildQueued = true;
        Callable.From(DoRebuild).CallDeferred();
    }

    private void DoRebuild()
    {
        _rebuildQueued = false;
        if (!IsInstanceValid(this)) return;
        Rebuild();
        QueueRedraw();
    }

    /// <summary>Frees all tiles. Call at the start of <see cref="Rebuild"/>.</summary>
    protected void ClearTiles()
    {
        foreach (var child in Tiles.GetChildren())
        {
            Tiles.RemoveChild(child);
            child.QueueFree();
        }
    }

    /// <summary>Creates a tile for an entry, adds it and returns it (caller sets position and size).</summary>
    protected ItemTile AddTile(ContainerEntry entry)
    {
        var tile = new ItemTile();
        if (_container!.Catalog.TryGet(entry.DefinitionId, out var def))
            tile.Setup(_container, entry, def, Visuals, TooltipExtra);
        Tiles.AddChild(tile);
        return tile;
    }

    // ---- drag and drop

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        if (_container == null || data.Obj is not DragPayload payload) return false;
        var placement = PlacementAt(atPosition, payload);
        var result = Router.Handler.CanDrop(payload, _container, placement);
        _pointerInside = true;
        _overlay.Mark(HighlightRect(atPosition, placement, payload), result.Ok);
        if (result.Ok)
        {
            _lastRefusal = null;
            TooltipText = "";
        }
        else
        {
            _lastRefusal = result;
            TooltipText = result.Detail;
        }
        return result.Ok;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (_container == null || data.Obj is not DragPayload payload) return;
        var placement = PlacementAt(atPosition, payload);
        var result = Router.Handler.Drop(payload, _container, placement);
        if (result.Ok) Router.RaiseDropped(result); else Router.RaiseRejected(result);
        _lastRefusal = null;
        ClearHover();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationDragEnd)
        {
            // The drag finished. If it ended over this view and was refused, say why.
            if (_pointerInside && _lastRefusal != null && !GetViewport().GuiIsDragSuccessful())
                Router.RaiseRejected(_lastRefusal);
            _lastRefusal = null;
            ClearHover();
            OnDragEnded();
        }
        else if (what == NotificationMouseExit)
        {
            _pointerInside = false;
            _lastRefusal = null;
            ClearHover();
        }
    }

    protected virtual void OnDragEnded() { }

    private void ClearHover()
    {
        _pointerInside = false;
        TooltipText = "";
        _overlay.Clear();
    }

    private partial class HighlightLayer : Control
    {
        private Rect2? _rect;
        private bool _ok;

        public void Mark(Rect2 rect, bool ok) { _rect = rect; _ok = ok; QueueRedraw(); }
        public void Clear() { if (_rect != null) { _rect = null; QueueRedraw(); } }

        public override void _Draw()
        {
            if (_rect is not Rect2 r) return;
            var fill = _ok ? new Color(0.2f, 0.9f, 0.3f, 0.30f) : new Color(0.95f, 0.2f, 0.2f, 0.30f);
            var line = _ok ? new Color(0.3f, 1f, 0.4f, 0.9f) : new Color(1f, 0.3f, 0.3f, 0.9f);
            DrawRect(r, fill);
            DrawRect(r, line, false, 2f);
        }
    }
}
