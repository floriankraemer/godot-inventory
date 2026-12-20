using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>
/// What a drag carries. It is a RefCounted so it fits in a Variant. <see cref="ItemTile"/> creates it with the
/// whole stack; holding Shift while starting the drag takes half the stack (rounded up), holding Ctrl takes one unit.
/// </summary>
public partial class DragPayload : RefCounted
{
    public DragPayload() { Source = null!; InstanceId = ""; }

    public DragPayload(ItemContainer source, string instanceId, int quantity)
    {
        Source = source; InstanceId = instanceId; Quantity = quantity;
    }

    public ItemContainer Source { get; set; }
    public string InstanceId { get; set; }
    public int Quantity { get; set; }

    /// <summary>The stack being dragged, or null if it no longer exists.</summary>
    public ContainerEntry? Entry => Source?.Find(InstanceId);
}
