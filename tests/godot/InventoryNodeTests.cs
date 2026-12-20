using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using InventoryKit.Godot;

namespace InventoryKit.GodotTests;

public sealed class InventoryNodeTests : GodotTestSuite
{
    public override async Task Run(TestContext t)
    {
        await t.CaseAsync("contents signal", async () =>
        {
            var hero = GodotFx.Hero();
            var node = new InventoryNode { Inventory = hero };
            var ids = new List<string>();
            node.ContentsChanged += id => ids.Add(id);
            t.Host.AddChild(node);
            await t.Frames(1);

            hero["backpack"].Add("potion");
            t.Equal(1, ids.Count, "one signal for one change");
            t.Equal("backpack", ids[0], "container id");
            hero["spells"].Add("frost");
            t.Equal("spells", ids[^1], "second container");
            node.QueueFree();
        });

        await t.CaseAsync("moves announce both containers", async () =>
        {
            var hero = GodotFx.Hero();
            var node = new InventoryNode { Inventory = hero };
            var ids = new List<string>();
            node.ContentsChanged += id => ids.Add(id);
            t.Host.AddChild(node);
            var sword = hero["backpack"].Add("sword").InstanceId!;
            ids.Clear();
            var result = InventoryOps.TryMove(hero["backpack"], sword, hero["equipment"], Placement.Slot("weapon"));
            t.True(result.Ok, "move succeeded");
            t.True(ids.Contains("backpack") && ids.Contains("equipment"), "both containers were announced: " + string.Join(",", ids));
            node.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("wallet signal", async () =>
        {
            var hero = GodotFx.Hero(gold: 0);
            var node = new InventoryNode { Inventory = hero };
            var seen = new List<(string, long)>();
            node.WalletChanged += (currency, amount) => seen.Add((currency, amount));
            t.Host.AddChild(node);
            hero.Wallet.Add("gold", 25);
            hero.Wallet.TryPay("gold", 5);
            t.Equal(2, seen.Count, "two wallet signals");
            t.True(seen[0] == ("gold", 25L) && seen[1] == ("gold", 20L), "currency and balance are passed on");
            node.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("no signals while outside the tree, resumes when re-entered", async () =>
        {
            var hero = GodotFx.Hero();
            var node = new InventoryNode { Inventory = hero };
            var count = 0;
            node.ContentsChanged += _ => count++;
            t.Host.AddChild(node);
            hero["backpack"].Add("potion");
            t.Equal(1, count, "while in the tree");
            t.Host.RemoveChild(node);
            hero["backpack"].Add("potion");
            t.Equal(1, count, "after leaving the tree");
            t.Host.AddChild(node);
            hero["backpack"].Add("potion");
            t.Equal(2, count, "after re-entering the tree");
            node.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("replacing or clearing the inventory", async () =>
        {
            var first = GodotFx.Hero();
            var second = GodotFx.Hero(key: "other");
            var node = new InventoryNode { Inventory = first };
            var ids = new List<string>();
            node.ContentsChanged += id => ids.Add(id);
            t.Host.AddChild(node);
            node.Inventory = second;
            first["backpack"].Add("potion");
            t.Equal(0, ids.Count, "old inventory is no longer observed");
            second["backpack"].Add("potion");
            t.Equal(1, ids.Count, "new inventory is observed");
            node.Inventory = null;
            second["backpack"].Add("potion");
            t.Equal(1, ids.Count, "cleared inventory is not observed");
            t.True(node.Inventory == null, "property reads back null");
            node.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("failed operations raise nothing", async () =>
        {
            var hero = GodotFx.Hero();
            var node = new InventoryNode { Inventory = hero };
            var count = 0;
            node.ContentsChanged += _ => count++;
            t.Host.AddChild(node);
            hero["spells"].Add("potion", 1, Placement.AtIndex(-1));
            hero["backpack"].Add("nope");
            t.Equal(0, count, "no signals");
            node.QueueFree();
            await t.Frames(1);
        });
    }
}
