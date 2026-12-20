namespace InventoryKit.Tests.Operations;

public class AtomicityTests
{
    private static (Inventory hero, Shop shop, string swordInStock) Scene()
    {
        var cat = Fx.Catalog();
        var hero = Fx.Hero(catalog: cat, gold: 30);
        hero.Constraints.Add(new TotalWeightConstraint(8));
        var stock = new ItemContainer("stock", new ListLayout(), cat);
        var shop = new Shop("smith", stock);
        var sword = stock.Add("sword").Id();
        stock.Add("leather");
        return (hero, shop, sword);
    }

    [Fact]
    public void FailedOperations_LeaveEntriesQuantitiesPlacementsAndWalletUntouched()
    {
        var (hero, shop, swordInStock) = Scene();
        hero["backpack"].Add("potion", 4);
        hero["backpack"].Add("brick");                       // 7 of 8 weight
        var potion = hero["backpack"].Entries.First(e => e.DefinitionId == "potion").InstanceId;
        var brick = hero["backpack"].Entries.First(e => e.DefinitionId == "brick").InstanceId;
        var containers = hero.Containers.Concat(new[] { shop.Stock }).ToArray();

        string Snap() => Fx.State(containers, hero.Wallet);
        var before = Snap();

        var failing = new (string name, Func<InventoryResult> run)[]
        {
            ("add overweight", () => hero["backpack"].Add("brick")),
            ("add unknown", () => hero["backpack"].Add("nope")),
            ("add bad qty", () => hero["backpack"].Add("sword", 0)),
            ("add partial none", () => InventoryOps.TryAdd(hero["backpack"], "leather", 1, allowPartial: true)),
            ("add slot rejected", () => hero["equipment"].Add("potion")),
            ("remove missing", () => hero["backpack"].Remove("ghost")),
            ("remove too many", () => hero["backpack"].Remove(potion, 99)),
            ("removeDef too many", () => hero["backpack"].RemoveDefinition("potion", 99)),
            ("move missing", () => InventoryOps.TryMove(hero["backpack"], "ghost", hero["equipment"])),
            ("move slot rejected", () => InventoryOps.TryMove(hero["backpack"], potion, hero["equipment"], Placement.Slot("weapon"))),
            ("move too many", () => InventoryOps.TryMove(hero["backpack"], potion, hero["spells"], default, 9)),
            ("move overweight into hero", () => InventoryOps.TryMove(shop.Stock, shop.Stock.Entries.First(e => e.DefinitionId == "leather").InstanceId, hero["backpack"])),
            ("buy without funds", () => InventoryOps.TryMove(shop.Stock, swordInStock, hero["backpack"])),
            ("buy with an empty wallet", () => TradeService.TryBuy(shop, swordInStock, hero["backpack"], 1, default, new Wallet())),
            ("split whole", () => InventoryOps.TrySplit(hero["backpack"], potion, 4)),
            ("merge self", () => InventoryOps.TryMerge(hero["backpack"], potion, hero["backpack"], potion)),
            ("merge different", () => InventoryOps.TryMerge(hero["backpack"], potion, hero["backpack"], brick)),
            ("sell unwanted", () => { shop.Buys = _ => false; return TradeService.TrySell(shop, hero["backpack"], brick); }),
        };

        foreach (var (name, run) in failing)
        {
            var r = run();
            Assert.False(r.Ok, $"{name} should have failed but gave {r}");
            Assert.Empty(r.Changes);
            Assert.Equal(before, Snap());
        }
    }

    [Fact]
    public void FailedOperations_RaiseNoEvents()
    {
        var (hero, shop, swordInStock) = Scene();
        var heroRec = new Fx.Recorder(hero);
        var stockRec = new Fx.Recorder(shop.Stock);
        var walletEvents = 0;
        hero.Wallet.Changed += (_, _) => walletEvents++;
        Assert.False(InventoryOps.TryMove(shop.Stock, swordInStock, hero["backpack"]).Ok);   // 40 gold needed, 30 owned
        Assert.False(InventoryOps.TryMove(shop.Stock, swordInStock, hero["backpack"]).Ok);
        Assert.False(hero["backpack"].Add("nope").Ok);
        Assert.Equal(0, heroRec.Count);
        Assert.Equal(0, stockRec.Count);
        Assert.Equal(0, walletEvents);
    }
}

public class EventTests
{
    [Fact]
    public void Add_RaisesChangedOnce_WithAddedChanges()
    {
        var bag = Fx.List();
        var rec = new Fx.Recorder(bag);
        bag.Add("sword", 2);
        Assert.Equal(1, rec.Count);
        Assert.Equal(2, rec.Batches[0].Count);
        Assert.All(rec.Batches[0], c => Assert.Equal(ChangeKind.Added, c.Kind));
        Assert.All(rec.Batches[0], c => Assert.Equal("bag", c.ContainerId));
    }

    [Fact]
    public void Failure_RaisesNothing()
    {
        var bag = Fx.List(1);
        bag.Add("sword");
        var rec = new Fx.Recorder(bag);
        bag.Add("sword");
        bag.Remove("ghost");
        InventoryOps.TryMove(bag, "ghost", bag);
        Assert.Equal(0, rec.Count);
    }

    [Fact]
    public void CanMethods_RaiseNothing()
    {
        var bag = Fx.List();
        var rec = new Fx.Recorder(bag);
        var id = bag.Add("potion", 3).Id();
        rec.Batches.Clear();
        InventoryOps.CanAdd(bag, "potion", 1);
        InventoryOps.CanRemove(bag, id);
        InventoryOps.CanMove(bag, id, bag, Placement.AtIndex(4));
        Assert.Equal(0, rec.Count);
    }

    [Fact]
    public void Kinds_AddedMergedRemovedAndPartialRemoved()
    {
        var bag = Fx.List();
        var rec = new Fx.Recorder(bag);
        var id = bag.Add("potion", 2).Id();
        bag.Add("potion", 1);
        bag.Remove(id, 1);
        bag.Remove(id);
        Assert.Equal(new[] { ChangeKind.Added, ChangeKind.QuantityChanged, ChangeKind.QuantityChanged, ChangeKind.Removed },
            rec.All.Select(c => c.Kind).ToArray());
        Assert.Equal(new[] { 2, 1, -1, -2 }, rec.All.Select(c => c.Delta).ToArray());
        Assert.Equal(new[] { 2, 3, 2, 0 }, rec.All.Select(c => c.Quantity).ToArray());
    }

    [Fact]
    public void Move_BetweenContainers_RaisesOncePerContainer_AndForwardsToTheInventory()
    {
        var hero = Fx.Hero();
        var backpack = new Fx.Recorder(hero["backpack"]);
        var equipment = new Fx.Recorder(hero["equipment"]);
        var spells = new Fx.Recorder(hero["spells"]);
        var inv = new Fx.Recorder(hero);
        var id = hero["backpack"].Add("sword").Id();
        backpack.Batches.Clear(); inv.Batches.Clear();

        var r = InventoryOps.TryMove(hero["backpack"], id, hero["equipment"], Placement.Slot("weapon"));
        Assert.True(r.Ok);
        Assert.Equal(1, backpack.Count);
        Assert.Equal(1, equipment.Count);
        Assert.Equal(0, spells.Count);
        Assert.Equal(2, inv.Count);                       // once per touched container
        var change = Assert.Single(equipment.All);
        Assert.Equal(ChangeKind.Moved, change.Kind);
        Assert.Equal("equipment", change.ContainerId);
        Assert.Equal("backpack", change.FromContainerId);
        Assert.Equal(Placement.Slot("weapon"), change.Placement);
        Assert.NotNull(change.FromPlacement);
    }

    [Fact]
    public void Swap_RaisesMovedForBothStacks()
    {
        var hero = Fx.Hero();
        hero["equipment"].Add("axe");
        var sword = hero["backpack"].Add("sword").Id();
        var rec = new Fx.Recorder(hero);
        InventoryOps.TryMove(hero["backpack"], sword, hero["equipment"], Placement.Slot("weapon"));
        Assert.All(rec.All, c => Assert.Equal(ChangeKind.Moved, c.Kind));
        Assert.Equal(2, rec.All.Select(c => c.InstanceId).Distinct().Count());
    }

    [Fact]
    public void Inventory_Changed_ForwardsEveryContainerChange()
    {
        var hero = Fx.Hero();
        var inv = new Fx.Recorder(hero);
        hero["backpack"].Add("potion");
        hero["spells"].Add("frost");
        Assert.Equal(2, inv.Count);
        Assert.Equal(new[] { "backpack", "spells" }, inv.All.Select(c => c.ContainerId).ToArray());
    }

    [Fact]
    public void Events_FireAfterTheStateIsFinal()
    {
        var bag = Fx.List();
        var seen = new List<int>();
        bag.Changed += (c, _) => seen.Add(c.Entries.Count);
        bag.Add("sword", 3);
        Assert.Equal(new[] { 3 }, seen);
    }

    [Fact]
    public void ContainerChanged_ReportsItselfAsSender()
    {
        var bag = Fx.List();
        ItemContainer? sender = null;
        bag.Changed += (c, _) => sender = c;
        bag.Add("sword");
        Assert.Same(bag, sender);
    }

    [Fact]
    public void Split_AndMerge_RaiseEvents()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 4).Id();
        var rec = new Fx.Recorder(bag);
        var split = InventoryOps.TrySplit(bag, id, 2).Id();
        Assert.Equal(1, rec.Count);
        InventoryOps.TryMerge(bag, split, bag, id);
        Assert.Equal(2, rec.Count);
        Assert.Contains(rec.Batches[1], c => c.Kind == ChangeKind.QuantityChanged && c.InstanceId == id);
        Assert.Contains(rec.Batches[1], c => c.Kind == ChangeKind.Removed && c.InstanceId == split);
    }

    [Fact]
    public void Rearrange_RaisesMoved()
    {
        var bag = Fx.List();
        var id = bag.Add("sword").Id();
        var rec = new Fx.Recorder(bag);
        InventoryOps.TryMove(bag, id, bag, Placement.AtIndex(3));
        var c = Assert.Single(rec.All);
        Assert.Equal(ChangeKind.Moved, c.Kind);
        Assert.Equal(Placement.AtIndex(3), c.Placement);
        Assert.Equal(Placement.AtIndex(0), c.FromPlacement);
    }

    [Fact]
    public void Wallet_ChangedEvent_ReportsCurrencyAndBalance()
    {
        var w = new Wallet();
        var seen = new List<(string, long)>();
        w.Changed += (c, b) => seen.Add((c, b));
        w.Add("gold", 5);
        w.TryPay("gold", 2);
        w.Set("gems", 1);
        Assert.Equal(new[] { ("gold", 5L), ("gold", 3L), ("gems", 1L) }, seen.ToArray());
    }
}
