using System;
using System.Linq;
using Godot;

namespace InventoryKit.Godot.Ui;

/// <summary>How the widgets show an item. Games implement this to supply icons, colors, localized text.</summary>
public interface IItemVisuals
{
    /// <summary>Icon texture, or null to draw a tinted tile with <see cref="Label"/>.</summary>
    Texture2D? Icon(ItemDefinition definition, ItemStack? stack);
    Color Tint(ItemDefinition definition);
    /// <summary>Short text drawn on the tile when there is no icon.</summary>
    string Label(ItemDefinition definition, ItemStack? stack);
    /// <summary>Hover text (may be multi-line).</summary>
    string Tooltip(ItemDefinition definition, ItemStack? stack);
}

/// <summary>No icons; tint comes from a hash of the item id, label is the initials of the name.</summary>
public class DefaultItemVisuals : IItemVisuals
{
    public virtual Texture2D? Icon(ItemDefinition definition, ItemStack? stack) => null;

    public virtual Color Tint(ItemDefinition definition)
    {
        uint h = 2166136261;
        foreach (var c in definition.Id) h = (h ^ c) * 16777619;
        float hue = (h % 360) / 360f;
        return Color.FromHsv(hue, 0.45f, 0.65f);
    }

    public virtual string Label(ItemDefinition definition, ItemStack? stack)
    {
        var words = definition.Name.Split(new[] { ' ', '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "?";
        var initials = new string(words.Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray());
        return words.Length == 1 && words[0].Length > 1 ? words[0].Substring(0, 2) : initials;
    }

    public virtual string Tooltip(ItemDefinition definition, ItemStack? stack)
    {
        var text = definition.Name;
        if (definition.Weight > 0) text += $"\nWeight: {definition.Weight:0.##}";
        if (definition.Tags.Count > 0) text += "\nTags: " + string.Join(", ", definition.Tags.OrderBy(t => t, StringComparer.Ordinal));
        return text;
    }
}
