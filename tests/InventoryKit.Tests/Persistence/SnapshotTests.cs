namespace InventoryKit.Tests.Persistence;

internal static class Rich
{
    public static Inventory Build(string key = "hero")
    {
        var inv = Fx.Hero(key, gold: 77);
        inv.Wallet.Set("gems", 3);
        inv["equipment"].Add("axe");
        InventoryOps.TryAdd(inv["backpack"], "sword", 1, Placement.Grid(1, 0, true),
            data: new PropertyBag().Set("durability", 40).Set("ratio", 0.5).Set("label", "x").Set("cursed", true));
        inv["backpack"].Add("potion", 7);
        inv["spells"].Add("frost");
        inv.Meta.Set("level", 5).Set("xp", 12.5).Set("name", "Mira").Set("alive", true);
        return inv;
    }

    public static ContainerSnapshot Container(InventorySnapshot s, string id) => s.Containers.Single(c => c.Id == id);

    public static EntrySnapshot Entry(string instanceId, string definitionId, Placement placement, int quantity = 1) =>
        new() { InstanceId = instanceId, DefinitionId = definitionId, Quantity = quantity, Placement = PlacementSnapshot.From(placement) };
}

public class SnapshotTests
{
    [Fact]
    public void Snapshot_CapturesKeyContainersWalletAndMeta()
    {
        var snap = Rich.Build().Snapshot();
        Assert.Equal(InventorySnapshot.CurrentVersion, snap.Version);
        Assert.Equal("hero", snap.Key);
        Assert.Equal(new[] { "equipment", "backpack", "spells" }, snap.Containers.Select(c => c.Id).ToArray());
        Assert.Equal(77, snap.Wallet["gold"]);
        Assert.Equal(3, snap.Wallet["gems"]);
        Assert.Equal(5L, snap.Meta["level"]);
        Assert.Equal(3, Rich.Container(snap, "backpack").Entries.Count);   // sword + two potion stacks
    }

    [Fact]
    public void Snapshot_IsADeepCopy()
    {
        var inv = Rich.Build();
        var snap = inv.Snapshot();
        var sword = Rich.Container(snap, "backpack").Entries.Single(e => e.DefinitionId == "sword");
        sword.Data["durability"] = 1L;
        sword.Quantity = 9;
        snap.Wallet["gold"] = 0;
        snap.Meta["level"] = 99L;
        Assert.Equal(40, inv["backpack"].Entries.Single(e => e.DefinitionId == "sword").Stack.Data.GetInt("durability"));
        Assert.Equal(77, inv.Wallet.Get("gold"));
        Assert.Equal(5, inv.Meta.GetInt("level"));
    }

    [Fact]
    public void RoundTrip_RestoreIntoAFreshInventory_ReproducesEverything()
    {
        var src = Rich.Build();
        var dst = Fx.Hero(gold: 0);
        var report = dst.Restore(src.Snapshot());
        Assert.True(report.Clean, report.ToString());
        Assert.Equal(Fx.State(src), Fx.State(dst));
        Assert.Equal(src.Meta.ToDictionary(k => k.Key, k => k.Value), dst.Meta.ToDictionary(k => k.Key, k => k.Value));
        var sword = dst["backpack"].Entries.Single(e => e.DefinitionId == "sword");
        Assert.Equal(Placement.Grid(1, 0, true), sword.Placement);
        Assert.Equal(40L, sword.Stack.Data.Get("durability"));
        Assert.Equal(0.5, sword.Stack.Data.Get("ratio"));
        Assert.Equal("x", sword.Stack.Data.Get("label"));
        Assert.Equal(true, sword.Stack.Data.Get("cursed"));
    }

    [Fact]
    public void RoundTrip_ThroughJsonText()
    {
        var src = Rich.Build();
        var ser = new JsonInventorySerializer();
        var dst = Fx.Hero(gold: 0);
        var report = dst.Restore(ser.Deserialize(ser.Serialize(src.Snapshot())));
        Assert.True(report.Clean, report.ToString());
        Assert.Equal(Fx.State(src), Fx.State(dst));
        Assert.IsType<long>(dst.Meta.Get("level"));
        Assert.IsType<double>(dst.Meta.Get("xp"));
        Assert.IsType<string>(dst.Meta.Get("name"));
        Assert.IsType<bool>(dst.Meta.Get("alive"));
    }

    [Fact]
    public void Restore_ReplacesExistingContents_WalletAndMeta()
    {
        var src = Rich.Build();
        var dst = Fx.Hero(gold: 5);
        dst["backpack"].Add("brick");
        dst["spells"].Add("mend");
        dst.Wallet.Set("rubies", 9);
        dst.Meta.Set("old", 1);
        Assert.True(dst.Restore(src.Snapshot()).Clean);
        Assert.Equal(Fx.State(src), Fx.State(dst));
        Assert.False(dst.Meta.Contains("old"));
        Assert.Equal(0, dst.Wallet.Get("rubies"));
    }

    [Fact]
    public void Restore_ContainersMissingFromTheSnapshot_AreEmptied()
    {
        var dst = Fx.Hero();
        dst["spells"].Add("mend");
        var snap = new InventorySnapshot { Key = "hero" };
        Assert.True(dst.Restore(snap).Clean);
        Assert.True(dst["spells"].IsEmpty);
        Assert.Equal(0, dst.Wallet.Get("gold"));
    }

    [Fact]
    public void Restore_RaisesChangedEvents()
    {
        var src = Rich.Build();
        var dst = Fx.Hero(gold: 0);
        var rec = new Fx.Recorder(dst);
        dst.Restore(src.Snapshot());
        Assert.Equal(3, rec.Count);
        Assert.All(rec.All, c => Assert.Equal(ChangeKind.Added, c.Kind));
    }

    [Fact]
    public void Restore_UnknownDefinition_IsReported_OthersLoad()
    {
        var snap = Rich.Build().Snapshot();
        Rich.Container(snap, "spells").Entries.Add(Rich.Entry("z", "vanished", Placement.AtIndex(1)));
        var dst = Fx.Hero(gold: 0);
        var report = dst.Restore(snap);
        Assert.False(report.Clean);
        Assert.Contains(report.Problems, p => p.Contains("vanished"));
        Assert.Single(dst["spells"].Entries);
        Assert.Equal(3, dst["backpack"].Entries.Count);
    }

    [Fact]
    public void Restore_EntryThatNoLongerFits_IsReported()
    {
        var snap = new InventorySnapshot { Key = "hero" };
        var spells = new ContainerSnapshot { Id = "spells" };
        for (var i = 0; i < 4; i++) spells.Entries.Add(Rich.Entry("s" + i, "frost", Placement.AtIndex(i)));
        snap.Containers.Add(spells);
        var equipment = new ContainerSnapshot { Id = "equipment" };
        equipment.Entries.Add(Rich.Entry("p", "potion", Placement.Slot("weapon")));
        snap.Containers.Add(equipment);
        var dst = Fx.Hero();
        var report = dst.Restore(snap);
        Assert.Equal(3, dst["spells"].Entries.Count);
        Assert.True(dst["equipment"].IsEmpty);
        Assert.Equal(2, report.Problems.Count);
        Assert.All(report.Problems, p => Assert.Contains("does not fit", p));
    }

    [Fact]
    public void Restore_OverlappingGridEntries_SecondIsReported()
    {
        var snap = new InventorySnapshot();
        var grid = new ContainerSnapshot { Id = "backpack" };
        grid.Entries.Add(Rich.Entry("a", "buckler", Placement.Grid(0, 0)));
        grid.Entries.Add(Rich.Entry("b", "buckler", Placement.Grid(1, 1)));
        snap.Containers.Add(grid);
        var dst = Fx.Hero();
        var report = dst.Restore(snap);
        Assert.Single(dst["backpack"].Entries);
        Assert.False(report.Clean);
    }

    [Fact]
    public void Restore_MissingContainer_IsReported_NotThrown()
    {
        var snap = Rich.Build().Snapshot();
        snap.Containers.Add(new ContainerSnapshot { Id = "ghosts" });
        var report = Fx.Hero(gold: 0).Restore(snap);
        Assert.Contains("ghosts: container not found", report.Problems);
        Assert.Single(report.Problems);
    }

    [Fact]
    public void Restore_NewerVersion_ChangesNothing_AndIsReported()
    {
        var dst = Fx.Hero(gold: 12);
        dst["spells"].Add("mend");
        var before = Fx.State(dst);
        var snap = Rich.Build().Snapshot();
        snap.Version = InventorySnapshot.CurrentVersion + 1;
        var report = dst.Restore(snap);
        Assert.False(report.Clean);
        Assert.Contains("newer", report.ToString());
        Assert.Equal(before, Fx.State(dst));
    }

    [Fact]
    public void Restore_NegativeWalletBalance_IsReported()
    {
        var snap = new InventorySnapshot();
        snap.Wallet["gold"] = -5;
        snap.Wallet["gems"] = 2;
        var dst = Fx.Hero(gold: 50);
        var report = dst.Restore(snap);
        Assert.Contains(report.Problems, p => p.Contains("negative"));
        Assert.Equal(0, dst.Wallet.Get("gold"));
        Assert.Equal(2, dst.Wallet.Get("gems"));
    }

    [Fact]
    public void Restore_DuplicateInstanceIds_AreReported()
    {
        var snap = new InventorySnapshot();
        var spells = new ContainerSnapshot { Id = "spells" };
        spells.Entries.Add(Rich.Entry("same", "frost", Placement.AtIndex(0)));
        spells.Entries.Add(Rich.Entry("same", "mend", Placement.AtIndex(1)));
        snap.Containers.Add(spells);
        var dst = Fx.Hero();
        var report = dst.Restore(snap);
        Assert.Single(dst["spells"].Entries);
        Assert.Contains(report.Problems, p => p.Contains("duplicate"));
    }

    [Fact]
    public void Restore_InvalidEntryDataAndMeta_AreReported_EntryStillLoads()
    {
        var snap = new InventorySnapshot();
        var spells = new ContainerSnapshot { Id = "spells" };
        var entry = Rich.Entry("e", "frost", Placement.AtIndex(0));
        entry.Data["fine"] = 1L;
        entry.Data["broken"] = new object();
        spells.Entries.Add(entry);
        snap.Containers.Add(spells);
        snap.Meta["bad"] = new object();
        snap.Meta["good"] = 1L;
        var dst = Fx.Hero();
        var report = dst.Restore(snap);
        Assert.Contains(report.Problems, p => p.Contains("invalid data"));
        Assert.Contains(report.Problems, p => p.Contains("meta") && p.Contains("bad"));
        Assert.Single(dst["spells"].Entries);
        Assert.Equal(1, dst.Meta.GetInt("good"));
        Assert.False(dst.Meta.Contains("bad"));
    }

    [Fact]
    public void Restore_DoesNotCheckConstraints()
    {
        var src = Fx.Hero();
        src["backpack"].Add("brick", 3);
        var dst = Fx.Hero();
        dst["backpack"].Constraints.Add(new MaxWeightConstraint(1));
        dst.Constraints.Add(new TotalWeightConstraint(1));
        var report = dst.Restore(src.Snapshot());
        Assert.True(report.Clean, report.ToString());
        Assert.Equal(3, dst["backpack"].Entries.Count);
    }

    [Fact]
    public void Restore_ToleratesAutoPlacementQuantityZeroAndMissingInstanceId()
    {
        var snap = new InventorySnapshot();
        var spells = new ContainerSnapshot { Id = "spells" };
        spells.Entries.Add(new EntrySnapshot { DefinitionId = "frost", Quantity = 0, Placement = new PlacementSnapshot { Kind = "auto" } });
        snap.Containers.Add(spells);
        var dst = Fx.Hero();
        var report = dst.Restore(snap);
        Assert.True(report.Clean, report.ToString());
        var e = Assert.Single(dst["spells"].Entries);
        Assert.Equal(1, e.Quantity);
        Assert.Equal(32, e.InstanceId.Length);
        Assert.Equal(Placement.AtIndex(0), e.Placement);
    }

    [Fact]
    public void Container_Snapshot_And_Restore_Directly()
    {
        var a = Fx.List(id: "bag");
        a.Add("potion", 7);
        var b = Fx.List(id: "bag");
        var report = b.Restore(a.Snapshot());
        Assert.True(report.Clean);
        Assert.Equal(Fx.State(a), Fx.State(b));
        Assert.Equal("clean", report.ToString());
    }

    [Fact]
    public void RestoreReport_ToString_JoinsProblems()
    {
        var r = new RestoreReport();
        r.Add("a"); r.Add("b");
        Assert.False(r.Clean);
        Assert.Equal("a; b", r.ToString());
    }
}
