using System;
using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>
/// The only path from the widgets to inventory state. Drop targets ask <see cref="CanDrop"/> while the pointer
/// moves and call <see cref="Drop"/> on release. A game with an authoritative rules engine implements this to send
/// a command instead of touching the containers, and returns the engine's result.
/// </summary>
public interface IDropHandler
{
    InventoryResult CanDrop(DragPayload payload, ItemContainer target, Placement placement);
    InventoryResult Drop(DragPayload payload, ItemContainer target, Placement placement);
}

/// <summary>Moves items directly with <see cref="InventoryOps"/>.</summary>
public class DirectDropHandler : IDropHandler
{
    /// <summary>Passed to every move, e.g. <c>new MoveOptions { Wallet = hero.Wallet }</c> so shop rules know who pays.</summary>
    public MoveOptions? Options { get; set; }

    public InventoryResult CanDrop(DragPayload payload, ItemContainer target, Placement placement) =>
        InventoryOps.CanMove(payload.Source, payload.InstanceId, target, placement, payload.Quantity, Options);

    public InventoryResult Drop(DragPayload payload, ItemContainer target, Placement placement) =>
        InventoryOps.TryMove(payload.Source, payload.InstanceId, target, placement, payload.Quantity, Options);
}

/// <summary>Shared by all views of one UI: holds the handler and reports outcomes.</summary>
public class DropRouter
{
    public IDropHandler Handler { get; set; } = new DirectDropHandler();

    /// <summary>A drop succeeded.</summary>
    public event Action<InventoryResult>? Dropped;
    /// <summary>A drop was refused (the pointer was released over a target that would not take the item).</summary>
    public event Action<InventoryResult>? Rejected;

    public void RaiseDropped(InventoryResult result) => Dropped?.Invoke(result);
    public void RaiseRejected(InventoryResult result) => Rejected?.Invoke(result);
}
