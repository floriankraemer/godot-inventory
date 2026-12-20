using System.Collections.Generic;
using System.Linq;
using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>
/// Shows how full a container is: weight against its <see cref="MaxWeightConstraint"/> (or "unlimited") and,
/// for a <see cref="ListLayout"/> with a slot limit, slots used against MaxSlots.
/// </summary>
public partial class CapacityBar : VBoxContainer
{
    private readonly Label _weightLabel = new();
    private readonly ProgressBar _weightBar = new() { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10) };
    private readonly Label _slotLabel = new();
    private readonly ProgressBar _slotBar = new() { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10) };
    private ItemContainer? _container;
    private ItemContainer? _subscribedTo;

    public CapacityBar()
    {
        AddChild(_weightLabel); AddChild(_weightBar); AddChild(_slotLabel); AddChild(_slotBar);
    }

    public ItemContainer? Container
    {
        get => _container;
        set
        {
            Unsubscribe();
            _container = value;
            if (IsInsideTree()) Subscribe();
            Refresh();
        }
    }

    public override void _EnterTree() => Subscribe();
    public override void _ExitTree() => Unsubscribe();

    private void Subscribe()
    {
        if (_subscribedTo != null || _container == null) return;
        _subscribedTo = _container;
        _subscribedTo.Changed += OnChanged;
        Refresh();
    }

    private void Unsubscribe()
    {
        if (_subscribedTo == null) return;
        _subscribedTo.Changed -= OnChanged;
        _subscribedTo = null;
    }

    private void OnChanged(ItemContainer c, IReadOnlyList<InventoryChange> changes) => Refresh();

    public void Refresh()
    {
        if (_container == null)
        {
            _weightLabel.Text = ""; _weightBar.Visible = false; _slotLabel.Visible = false; _slotBar.Visible = false;
            return;
        }
        double weight = _container.TotalWeight;
        var max = _container.Constraints.OfType<MaxWeightConstraint>().FirstOrDefault();
        if (max != null)
        {
            _weightLabel.Text = $"Weight {weight:0.##} / {max.Max:0.##}";
            _weightBar.Visible = true;
            _weightBar.MaxValue = max.Max;
            _weightBar.Value = weight;
        }
        else
        {
            _weightLabel.Text = $"Weight {weight:0.##} (unlimited)";
            _weightBar.Visible = false;
        }

        if (_container.Layout is ListLayout { MaxSlots: int maxSlots } list)
        {
            int used = list.UsedSlots(_container.Entries, _container.Catalog);
            _slotLabel.Text = $"Slots {used} / {maxSlots}";
            _slotLabel.Visible = _slotBar.Visible = true;
            _slotBar.MaxValue = maxSlots;
            _slotBar.Value = used;
        }
        else
        {
            _slotLabel.Visible = _slotBar.Visible = false;
        }
    }
}
