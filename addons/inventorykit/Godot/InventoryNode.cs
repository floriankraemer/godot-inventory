using System;
using System.Collections.Generic;
using Godot;

namespace InventoryKit.Godot;

/// <summary>
/// Holds an <see cref="InventoryKit.Inventory"/> and turns its C# events into Godot signals, so scenes and
/// GDScript can connect to them. Changes are expected on the main thread.
/// </summary>
[GlobalClass]
public partial class InventoryNode : Node
{
    [Signal] public delegate void ContentsChangedEventHandler(string containerId);
    [Signal] public delegate void WalletChangedEventHandler(string currency, long amount);

    private Inventory? _inventory;

    public Inventory? Inventory
    {
        get => _inventory;
        set
        {
            if (ReferenceEquals(_inventory, value)) return;
            Unsubscribe();
            _inventory = value;
            Subscribe();
        }
    }

    public override void _ExitTree() => Unsubscribe();

    public override void _EnterTree() => Subscribe();

    private bool _subscribed;

    private void Subscribe()
    {
        if (_subscribed || _inventory == null) return;
        _inventory.Changed += OnInventoryChanged;
        _inventory.Wallet.Changed += OnWalletChanged;
        _subscribed = true;
        _subscribedTo = _inventory;
    }

    private Inventory? _subscribedTo;

    private void Unsubscribe()
    {
        if (!_subscribed || _subscribedTo == null) return;
        _subscribedTo.Changed -= OnInventoryChanged;
        _subscribedTo.Wallet.Changed -= OnWalletChanged;
        _subscribed = false;
        _subscribedTo = null;
    }

    private void OnInventoryChanged(Inventory inventory, IReadOnlyList<InventoryChange> changes)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            if (seen.Add(change.ContainerId)) EmitSignal(SignalName.ContentsChanged, change.ContainerId);
            if (change.FromContainerId != null && seen.Add(change.FromContainerId))
                EmitSignal(SignalName.ContentsChanged, change.FromContainerId);
        }
    }

    private void OnWalletChanged(string currency, long amount) => EmitSignal(SignalName.WalletChanged, currency, amount);
}
