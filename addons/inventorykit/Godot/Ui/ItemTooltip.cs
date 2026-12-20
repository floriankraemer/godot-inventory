using System.Linq;

namespace InventoryKit.Godot.Ui;

/// <summary>Builds tooltip text. <see cref="DefaultItemVisuals"/> uses it too.</summary>
public static class ItemTooltip
{
    public static string Build(ItemDefinition definition, ItemStack? stack = null, string? extra = null)
    {
        var text = definition.Name;
        if (stack != null && stack.Quantity > 1) text += $" x{stack.Quantity}";
        if (definition.Weight > 0) text += $"\nWeight: {definition.Weight:0.##}";
        if (definition.Tags.Count > 0) text += "\nTags: " + string.Join(", ", definition.Tags.OrderBy(t => t, System.StringComparer.Ordinal));
        if (!string.IsNullOrEmpty(extra)) text += "\n" + extra;
        return text;
    }
}
