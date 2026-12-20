using System;
using System.Collections.Generic;

namespace InventoryKit.GodotTests;

/// <summary>Shared fixtures of the Godot tests: a catalog and a hero inventory.</summary>
public static class GodotFx
{
    public static ItemCatalog Catalog() => ItemCatalogJson.Parse("""
        { "items": [
          { "id": "sword", "name": "Short sword", "tags": ["gear", "weapon"], "weight": 3, "size": [1, 3], "can_rotate": true, "price": 40 },
          { "id": "axe", "name": "Axe", "tags": ["gear", "weapon"], "weight": 4, "size": [1, 2], "can_rotate": true, "price": 30 },
          { "id": "buckler", "name": "Buckler", "tags": ["gear", "offhand"], "weight": 2, "size": [2, 2], "price": 25 },
          { "id": "ring", "name": "Ring", "tags": ["gear", "ring"], "price": 100 },
          { "id": "potion", "name": "Potion", "tags": ["consumable"], "weight": 1, "max_stack": 5, "price": 10 },
          { "id": "frost", "name": "Frost", "tags": ["spell"] }
        ] }
        """);

    /// <summary>Equipment slots, a 5x4 grid backpack and a list of three spells.</summary>
    public static Inventory Hero(ItemCatalog? catalog = null, long gold = 100, string key = "hero")
    {
        var cat = catalog ?? Catalog();
        var inv = new Inventory(key, cat);
        inv.AddContainer(new ItemContainer("equipment", new SlotLayout(
            SlotDefinition.WithTags("weapon", "weapon"),
            SlotDefinition.WithTags("offhand", "offhand"),
            SlotDefinition.WithTags("ring1", "ring")), cat));
        inv.AddContainer(new ItemContainer("backpack", new GridLayout(5, 4), cat));
        inv.AddContainer(new ItemContainer("spells", new ListLayout(3), cat));
        if (gold > 0) inv.Wallet.Set("gold", gold);
        return inv;
    }

    /// <summary>A hero with gear, stacks, instance data, wallet and meta in every container.</summary>
    public static Inventory RichHero()
    {
        var inv = Hero(gold: 77);
        inv.Wallet.Set("gems", 5_000_000_000L);
        inv["equipment"].Add("axe");
        InventoryOps.TryAdd(inv["backpack"], "sword", 1, Placement.Grid(1, 0, true),
            data: new PropertyBag().Set("durability", 40).Set("ratio", 0.5).Set("label", "x").Set("cursed", true));
        inv["backpack"].Add("potion", 7);
        inv["spells"].Add("frost");
        inv.Meta.Set("level", 5).Set("xp", 12.5).Set("name", "Mira").Set("alive", true);
        return inv;
    }

    /// <summary>Serialized form of a snapshot, for comparing two of them.</summary>
    public static string Text(InventorySnapshot snapshot) => new JsonInventorySerializer(false).Serialize(snapshot);
}
