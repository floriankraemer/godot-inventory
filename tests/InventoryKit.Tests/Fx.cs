using System.Text;

namespace InventoryKit.Tests;

/// <summary>Shared fixtures: a small catalog, container builders and a state fingerprint for atomicity checks.</summary>
internal static class Fx
{
    private static ItemDefinition D(string id, string[]? tags = null, double weight = 0, int w = 1, int h = 1, bool rotate = false,
        int maxStack = 1, int slotCost = 1, long price = 0, string? name = null)
    {
        var props = new PropertyBag();
        if (price != 0) props.Set("price", price);
        return new ItemDefinition(id)
        {
            Name = name ?? id,
            Tags = new HashSet<string>(tags ?? Array.Empty<string>()),
            Weight = weight, Size = new GridSize(w, h), CanRotate = rotate, MaxStack = maxStack, SlotCost = slotCost, Props = props,
        };
    }

    public static ItemCatalog Catalog() => new(new[]
    {
        D("sword", new[] { "gear", "weapon" }, 3, 1, 3, true, price: 40, name: "Short sword"),
        D("axe", new[] { "gear", "weapon" }, 4, 1, 2, true, price: 30),
        D("buckler", new[] { "gear", "offhand" }, 2, 2, 2, false, price: 25),
        D("leather", new[] { "gear", "armor" }, 6, 2, 3, false, price: 60),
        D("ring", new[] { "gear", "ring" }, 0, price: 100),
        D("potion", new[] { "consumable" }, 0.5, maxStack: 5, price: 10),
        D("arrow", new[] { "ammo" }, 0.1, maxStack: 0, price: 1),
        D("brick", null, 5),
        D("ghost", null, 0),
        D("boulder", null, 1, slotCost: 2),
        D("firebolt", new[] { "spell" }, price: 80),
        D("frost", new[] { "spell" }),
        D("mend", new[] { "spell" }),
    });

    public static ItemContainer List(int? maxSlots = null, ItemCatalog? catalog = null, string id = "bag", params IContainerConstraint[] constraints) =>
        new(id, new ListLayout(maxSlots), catalog ?? Catalog(), constraints);

    public static ItemContainer List(ItemCatalog catalog, string id, int? maxSlots = null, params IContainerConstraint[] constraints) =>
        new(id, new ListLayout(maxSlots), catalog, constraints);

    public static ItemContainer Grid(int w = 4, int h = 3, bool rotation = true, ItemCatalog? catalog = null, string id = "grid", params IContainerConstraint[] constraints) =>
        new(id, new GridLayout(w, h, rotation), catalog ?? Catalog(), constraints);

    public static SlotLayout EquipLayout() => new(
        SlotDefinition.WithTags("weapon", "weapon"),
        SlotDefinition.WithTags("offhand", "offhand"),
        SlotDefinition.WithTags("armor", "armor"),
        SlotDefinition.WithTags("ring1", "ring"),
        SlotDefinition.WithTags("ring2", "ring"));

    public static ItemContainer Equip(ItemCatalog? catalog = null, string id = "equipment", params IContainerConstraint[] constraints) =>
        new(id, EquipLayout(), catalog ?? Catalog(), constraints);

    /// <summary>A hero: equipment slots, a 5x4 grid backpack, a list of spells, 100 gold.</summary>
    public static Inventory Hero(string key = "hero", ItemCatalog? catalog = null, long gold = 100)
    {
        var cat = catalog ?? Catalog();
        var inv = new Inventory(key, cat);
        inv.AddContainer(new ItemContainer("equipment", EquipLayout(), cat));
        inv.AddContainer(new ItemContainer("backpack", new GridLayout(5, 4), cat));
        inv.AddContainer(new ItemContainer("spells", new ListLayout(3), cat));
        if (gold > 0) inv.Wallet.Set("gold", gold);
        return inv;
    }

    public static ItemDefinition Get(this IItemCatalog catalog, string id) =>
        catalog.TryGet(id, out var d) ? d : throw new KeyNotFoundException(id);

    public static string Id(this InventoryResult r) => r.InstanceId ?? throw new InvalidOperationException("result has no instance id: " + r);

    /// <summary>Everything observable about containers, as one comparable string.</summary>
    public static string State(params ItemContainer[] containers)
    {
        var sb = new StringBuilder();
        foreach (var c in containers)
        {
            sb.Append('[').Append(c.Id).Append(']');
            foreach (var e in c.Entries.OrderBy(e => e.InstanceId, StringComparer.Ordinal))
            {
                sb.Append(e.InstanceId).Append('|').Append(e.DefinitionId).Append('|').Append(e.Quantity).Append('|').Append(e.Placement).Append('|');
                foreach (var kv in e.Stack.Data.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(',');
                sb.Append(';');
            }
        }
        return sb.ToString();
    }

    public static string State(Inventory inv, params Wallet[] extraWallets)
    {
        var sb = new StringBuilder(State(inv.Containers.ToArray()));
        foreach (var w in new[] { inv.Wallet }.Concat(extraWallets))
        {
            sb.Append("{wallet:");
            foreach (var kv in w.Balances.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(',');
            sb.Append('}');
        }
        return sb.ToString();
    }

    public static string State(IEnumerable<ItemContainer> containers, params Wallet[] wallets)
    {
        var sb = new StringBuilder(State(containers.ToArray()));
        foreach (var w in wallets)
        {
            sb.Append("{wallet:");
            foreach (var kv in w.Balances.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(',');
            sb.Append('}');
        }
        return sb.ToString();
    }

    /// <summary>Counts <see cref="ItemContainer.Changed"/> raises and keeps the batches.</summary>
    public sealed class Recorder
    {
        public List<IReadOnlyList<InventoryChange>> Batches { get; } = new();
        public int Count => Batches.Count;
        public IEnumerable<InventoryChange> All => Batches.SelectMany(b => b);
        public Recorder(ItemContainer c) => c.Changed += (_, ch) => Batches.Add(ch);
        public Recorder(Inventory inv) => inv.Changed += (_, ch) => Batches.Add(ch);
    }
}
