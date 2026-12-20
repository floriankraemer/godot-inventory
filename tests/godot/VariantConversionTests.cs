using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using InventoryKit.Godot;
using GodotArray = Godot.Collections.Array;
using GodotDictionary = Godot.Collections.Dictionary;

namespace InventoryKit.GodotTests;

public sealed class VariantConversionTests : GodotTestSuite
{
    public override Task Run(TestContext t)
    {
        t.Case("property bag keeps scalar types", () =>
        {
            var bag = new PropertyBag().Set("i", 5).Set("big", 5_000_000_000L).Set("d", 0.5).Set("s", "text").Set("b", true);
            var dict = VariantConversion.ToVariant(bag);
            t.Equal(Variant.Type.Int, dict["i"].VariantType, "int variant type");
            t.Equal(Variant.Type.Int, dict["big"].VariantType, "long variant type");
            t.Equal(Variant.Type.Float, dict["d"].VariantType, "double variant type");
            t.Equal(Variant.Type.String, dict["s"].VariantType, "string variant type");
            t.Equal(Variant.Type.Bool, dict["b"].VariantType, "bool variant type");
            t.Equal(5_000_000_000L, dict["big"].AsInt64(), "long value");

            var back = VariantConversion.PropertyBagFromVariant(dict);
            t.True(back.Get("i") is long, "int comes back as long");
            t.True(back.Get("big") is long l && l == 5_000_000_000L, "long value survives");
            t.True(back.Get("d") is double d && d == 0.5, "double stays double");
            t.True(back.Get("s") is string s && s == "text", "string stays string");
            t.True(back.Get("b") is bool b && b, "bool stays bool");
            t.Equal(5, back.Count, "no keys lost");
        });

        t.Case("whole numbers stay doubles", () =>
        {
            var bag = new PropertyBag().Set("ratio", 3.0);
            var back = VariantConversion.PropertyBagFromVariant(VariantConversion.ToVariant(bag));
            t.True(back.Get("ratio") is double, "3.0 is still a double");
        });

        t.Case("other variant types are skipped, string names become strings", () =>
        {
            var dict = new GodotDictionary { ["v"] = new Vector2(1, 2), ["sn"] = new StringName("name"), ["n"] = 4 };
            var bag = VariantConversion.BagFromVariant(dict);
            t.False(bag.ContainsKey("v"), "Vector2 skipped");
            t.Equal("name", (string)bag["sn"], "StringName converted");
            t.Equal(4L, (long)bag["n"], "int widened");
        });

        t.Case("dictionary overload", () =>
        {
            var dict = VariantConversion.ToVariant(new Dictionary<string, object> { ["a"] = 1L, ["b"] = "x", ["c"] = 2 });
            t.Equal(3, dict.Count, "entries");
            t.Equal(Variant.Type.Int, dict["c"].VariantType, "int widened");
        });

        t.Case("placements of every kind", () =>
        {
            foreach (var p in new[] { Placement.Auto, Placement.AtIndex(3), Placement.Grid(2, 1, true), Placement.Grid(0, 0), Placement.Slot("ring1") })
                t.Equal(p, VariantConversion.PlacementFromVariant(VariantConversion.ToVariant(p)), "placement " + p);
            var grid = VariantConversion.ToVariant(Placement.Grid(2, 1, true));
            t.Equal("grid", grid["kind"].AsString(), "kind key");
            t.Equal(2, grid["x"].AsInt32(), "x key");
            t.True(grid["rotated"].AsBool(), "rotated key");
            t.Equal("slot", VariantConversion.ToVariant(Placement.Slot("a"))["kind"].AsString(), "slot kind");
        });

        t.Case("snapshot round trip", () =>
        {
            var hero = GodotFx.RichHero();
            var snapshot = hero.Snapshot();
            var dict = VariantConversion.ToVariant(snapshot);
            t.Equal(3, dict["containers"].AsGodotArray().Count, "container count");
            t.Equal("hero", dict["key"].AsString(), "key");
            t.Equal(77L, dict["wallet"].AsGodotDictionary()["gold"].AsInt64(), "gold");
            t.Equal(5_000_000_000L, dict["wallet"].AsGodotDictionary()["gems"].AsInt64(), "gems beyond int range");
            t.Equal(Variant.Type.Float, dict["meta"].AsGodotDictionary()["xp"].VariantType, "meta double");

            var back = VariantConversion.SnapshotFromVariant(dict);
            t.Equal(GodotFx.Text(snapshot), GodotFx.Text(back), "snapshot text is identical after the conversion");
        });

        t.Case("restore after conversion", () =>
        {
            var hero = GodotFx.RichHero();
            var back = VariantConversion.SnapshotFromVariant(VariantConversion.ToVariant(hero.Snapshot()));
            var fresh = GodotFx.Hero(gold: 0);
            var report = fresh.Restore(back);
            t.True(report.Clean, "restore is clean: " + report);
            t.Equal(GodotFx.Text(hero.Snapshot()), GodotFx.Text(fresh.Snapshot()), "inventory equals the original");
            var sword = fresh["backpack"].Entries.First(e => e.DefinitionId == "sword");
            t.Equal(Placement.Grid(1, 0, true), sword.Placement, "rotated placement");
            t.Equal(40L, sword.Stack.Data.GetLong("durability"), "instance data");
            t.True(sword.Stack.Data.Get("cursed") is bool, "bool data");
        });

        t.Case("container snapshot round trip", () =>
        {
            var container = GodotFx.RichHero()["backpack"].Snapshot();
            var back = VariantConversion.ContainerFromVariant(VariantConversion.ToVariant(container));
            t.Equal("backpack", back.Id, "id");
            t.Equal(container.Entries.Count, back.Entries.Count, "entries");
            t.Equal(container.Entries[0].InstanceId, back.Entries[0].InstanceId, "instance id");
        });

        t.Case("missing keys fall back to defaults", () =>
        {
            var snapshot = VariantConversion.SnapshotFromVariant(new GodotDictionary());
            t.Equal(InventorySnapshot.CurrentVersion, snapshot.Version, "version");
            t.Equal(0, snapshot.Containers.Count, "containers");
            t.Equal(0, snapshot.Wallet.Count, "wallet");
            var container = VariantConversion.ContainerFromVariant(new GodotDictionary { ["id"] = "x" });
            t.Equal("x", container.Id, "container id");
            t.Equal(0, container.Entries.Count, "entries");
        });

        return Task.CompletedTask;
    }
}
