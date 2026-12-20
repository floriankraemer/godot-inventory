namespace InventoryKit.Tests.Operations;

public class MoveTests
{
    // ------------------------------------------------------------------ within one container

    [Fact]
    public void Rearrange_InsideAList_KeepsTheInstance()
    {
        var bag = Fx.List();
        var id = bag.Add("sword").Id();
        var r = InventoryOps.TryMove(bag, id, bag, Placement.AtIndex(5));
        Assert.True(r.Ok);
        Assert.Equal(id, r.InstanceId);
        Assert.Equal(Placement.AtIndex(5), bag.Find(id)!.Placement);
        Assert.Single(bag.Entries);
        var change = Assert.Single(r.Changes);
        Assert.Equal(ChangeKind.Moved, change.Kind);
        Assert.Equal(Placement.AtIndex(0), change.FromPlacement);
        Assert.Equal("bag", change.FromContainerId);
    }

    [Fact]
    public void Rearrange_InsideAGrid_CanOverlapItsOwnOldCells()
    {
        var grid = Fx.Grid(4, 3);
        var id = grid.Add("leather", 1, Placement.Grid(0, 0)).Id();
        Assert.True(InventoryOps.TryMove(grid, id, grid, Placement.Grid(1, 0)).Ok);   // overlaps itself only
        Assert.Equal(Placement.Grid(1, 0), grid.Find(id)!.Placement);
    }

    [Fact]
    public void Rearrange_IntoBlockedAndOutOfBoundsCells_Fails()
    {
        var grid = Fx.Grid(4, 3);
        var a = grid.Add("buckler", 1, Placement.Grid(0, 0)).Id();
        var b = grid.Add("leather", 1, Placement.Grid(2, 0)).Id();
        var before = Fx.State(grid);
        Assert.False(InventoryOps.TryMove(grid, a, grid, Placement.Grid(3, 0)).Ok);   // out of bounds, no single occupant swap fits
        Assert.Equal(before, Fx.State(grid));
        Assert.NotNull(grid.Find(b));
    }

    // ------------------------------------------------------------------ between containers

    [Fact]
    public void Move_BetweenContainers_KeepsTheInstanceId()
    {
        var from = Fx.List(id: "from");
        var to = Fx.Grid();
        var id = from.Add("sword").Id();
        var r = InventoryOps.TryMove(from, id, to);
        Assert.True(r.Ok);
        Assert.Equal(id, r.InstanceId);
        Assert.True(from.IsEmpty);
        Assert.NotNull(to.Find(id));
        Assert.Equal(1, r.Moved);
        var change = Assert.Single(r.Changes);
        Assert.Equal((ChangeKind.Moved, "grid", "from"), (change.Kind, change.ContainerId, change.FromContainerId));
    }

    [Fact]
    public void Move_ToExplicitPlacement()
    {
        var from = Fx.List(id: "from");
        var to = Fx.Grid();
        var id = from.Add("buckler").Id();
        Assert.True(InventoryOps.TryMove(from, id, to, Placement.Grid(2, 1)).Ok);
        Assert.Equal(Placement.Grid(2, 1), to.Find(id)!.Placement);
    }

    [Fact]
    public void Move_ToSlotThatRejects_FailsAndChangesNothing()
    {
        var bag = Fx.List(id: "from");
        var eq = Fx.Equip();
        var id = bag.Add("buckler").Id();
        var before = Fx.State(bag, eq);
        var r = InventoryOps.TryMove(bag, id, eq, Placement.Slot("weapon"));
        Assert.Equal(InventoryError.SlotRejected, r.Error);
        Assert.Equal(before, Fx.State(bag, eq));
    }

    [Fact]
    public void Move_WholeStack_MergesIntoMatchingStack()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(id: "b");
        var src = a.Add("potion", 3).Id();
        var dst = b.Add("potion", 2).Id();
        var r = InventoryOps.TryMove(a, src, b);
        Assert.True(r.Ok);
        Assert.Equal(dst, r.InstanceId);
        Assert.True(a.IsEmpty);
        Assert.Equal(5, b.Find(dst)!.Quantity);
        Assert.Single(b.Entries);
        Assert.Contains(r.Changes, c => c.Kind == ChangeKind.Removed && c.ContainerId == "a");
        Assert.Contains(r.Changes, c => c.Kind == ChangeKind.QuantityChanged && c.ContainerId == "b" && c.Delta == 3);
    }

    [Fact]
    public void Move_MergeThatOverflows_FillsThenOpensANewStack()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(id: "b");
        var src = a.Add("potion", 3).Id();
        var dst = b.Add("potion", 4).Id();
        Assert.True(InventoryOps.TryMove(a, src, b).Ok);
        Assert.Equal(5, b.Find(dst)!.Quantity);
        Assert.Equal(2, b.Entries.Count);
        Assert.Equal(7, b.CountOf("potion"));
        Assert.True(a.IsEmpty);
    }

    [Fact]
    public void Move_WithMergeDisallowed_CreatesASeparateStack()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(id: "b");
        var src = a.Add("potion", 3).Id();
        b.Add("potion", 2);
        var r = InventoryOps.TryMove(a, src, b, default, null, new MoveOptions { AllowMerge = false });
        Assert.True(r.Ok);
        Assert.Equal(2, b.Entries.Count);
        Assert.NotNull(b.Find(src));
    }

    [Fact]
    public void Move_Partial_CreatesANewStackWithANewId()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(id: "b");
        var src = a.Add("potion", 5).Id();
        var r = InventoryOps.TryMove(a, src, b, default, 2);
        Assert.True(r.Ok);
        Assert.Equal(2, r.Moved);
        Assert.Equal(3, a.Find(src)!.Quantity);
        var moved = Assert.Single(b.Entries);
        Assert.Equal(2, moved.Quantity);
        Assert.NotEqual(src, moved.InstanceId);
        Assert.Equal(moved.InstanceId, r.InstanceId);
    }

    [Fact]
    public void Move_Errors()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(id: "b");
        var id = a.Add("potion", 3).Id();
        Assert.Equal(InventoryError.NotFound, InventoryOps.TryMove(a, "ghost", b).Error);
        Assert.Equal(InventoryError.NotEnoughQuantity, InventoryOps.TryMove(a, id, b, default, 4).Error);
        Assert.Equal(InventoryError.InvalidArgument, InventoryOps.TryMove(a, id, b, default, 0).Error);
        Assert.Equal(InventoryError.InvalidArgument, InventoryOps.TryMove(a, id, b, default, -2).Error);
        Assert.Equal(3, a.Find(id)!.Quantity);
        Assert.True(b.IsEmpty);
    }

    [Fact]
    public void Move_ToContainerWithAnotherCatalog_IsUnknownItem()
    {
        var a = Fx.List(id: "a");
        var other = Fx.List(new ItemCatalog(new[] { new ItemDefinition("only_here") }), "b");
        var id = a.Add("sword").Id();
        Assert.Equal(InventoryError.UnknownItem, InventoryOps.TryMove(a, id, other).Error);
        Assert.NotNull(a.Find(id));
    }

    [Fact]
    public void Move_TargetFull_IsNoSpace_Atomically()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(1, id: "b");
        b.Add("sword");
        var id = a.Add("axe").Id();
        var before = Fx.State(a, b);
        Assert.Equal(InventoryError.NoSpace, InventoryOps.TryMove(a, id, b).Error);
        Assert.Equal(before, Fx.State(a, b));
    }

    [Fact]
    public void Move_TargetConstraint_IsAtomic()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(id: "b", constraints: new MaxWeightConstraint(2));
        var id = a.Add("brick").Id();
        var before = Fx.State(a, b);
        Assert.Equal(InventoryError.Overweight, InventoryOps.TryMove(a, id, b).Error);
        Assert.Equal(before, Fx.State(a, b));
    }

    // ------------------------------------------------------------------ swap

    [Fact]
    public void Swap_InsideAList()
    {
        var bag = Fx.List();
        var sword = bag.Add("sword", 1, Placement.AtIndex(0)).Id();
        var buckler = bag.Add("buckler", 1, Placement.AtIndex(1)).Id();
        var r = InventoryOps.TryMove(bag, buckler, bag, Placement.AtIndex(0));
        Assert.True(r.Ok);
        Assert.Equal(buckler, r.InstanceId);
        Assert.Equal(Placement.AtIndex(0), bag.Find(buckler)!.Placement);
        Assert.Equal(Placement.AtIndex(1), bag.Find(sword)!.Placement);
        Assert.Equal(2, r.Changes.Count);
    }

    [Fact]
    public void Swap_BetweenContainers_EquipReplacesAndReturnsTheOldItem()
    {
        var bag = Fx.List(id: "bag");
        var eq = Fx.Equip();
        var axe = eq.Add("axe").Id();
        var sword = bag.Add("sword").Id();
        var r = InventoryOps.TryMove(bag, sword, eq, Placement.Slot("weapon"));
        Assert.True(r.Ok);
        Assert.Equal(sword, eq.Find(sword)!.InstanceId);
        Assert.Equal(Placement.Slot("weapon"), eq.Find(sword)!.Placement);
        Assert.NotNull(bag.Find(axe));
        Assert.Null(bag.Find(sword));
        Assert.Null(eq.Find(axe));
    }

    [Fact]
    public void Swap_InAGrid_WithTheSingleStackThatBlocks()
    {
        var grid = Fx.Grid(4, 3);
        var buckler = grid.Add("buckler", 1, Placement.Grid(0, 0)).Id();
        var ring = grid.Add("ring", 1, Placement.Grid(3, 0)).Id();
        var r = InventoryOps.TryMove(grid, buckler, grid, Placement.Grid(2, 0));   // 2x2 lands on the ring's cell
        Assert.True(r.Ok);
        Assert.Equal(Placement.Grid(2, 0), grid.Find(buckler)!.Placement);
        Assert.Equal(Placement.Grid(0, 0), grid.Find(ring)!.Placement);
    }

    [Fact]
    public void Swap_InAGrid_FailsWhenTheDisplacedItemCannotTakeTheOldSpot()
    {
        var grid = Fx.Grid(4, 3);
        var buckler = grid.Add("buckler", 1, Placement.Grid(0, 0)).Id();
        var ring = grid.Add("ring", 1, Placement.Grid(3, 2)).Id();
        var before = Fx.State(grid);
        // the ring would land on the buckler, but the buckler cannot sit at (3,2): original error, nothing changes
        var r = InventoryOps.TryMove(grid, ring, grid, Placement.Grid(1, 1));
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Equal(before, Fx.State(grid));
        Assert.NotNull(grid.Find(buckler));
    }

    [Fact]
    public void Swap_IllegalOneWay_ReportsTheOriginalError()
    {
        // from: only weapons; to: any gear. Moving a weapon onto a buckler: the buckler cannot go back.
        var cat = Fx.Catalog();
        var from = new ItemContainer("from", new SlotLayout(SlotDefinition.WithTags("weapon", "weapon")), cat);
        var to = new ItemContainer("to", new SlotLayout(SlotDefinition.WithTags("main", "gear")), cat);
        var sword = from.Add("sword").Id();
        var buckler = to.Add("buckler").Id();
        var before = Fx.State(from, to);
        var r = InventoryOps.TryMove(from, sword, to, Placement.Slot("main"));
        Assert.False(r.Ok);
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Equal(before, Fx.State(from, to));
        Assert.NotNull(to.Find(buckler));
    }

    [Fact]
    public void Swap_CanBeSwitchedOff()
    {
        var bag = Fx.List(id: "bag");
        var eq = Fx.Equip();
        eq.Add("axe");
        var sword = bag.Add("sword").Id();
        var before = Fx.State(bag, eq);
        var r = InventoryOps.TryMove(bag, sword, eq, Placement.Slot("weapon"), null, new MoveOptions { AllowSwap = false });
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Equal(before, Fx.State(bag, eq));
    }

    [Fact]
    public void Swap_NotAttemptedWhenTwoStacksBlock()
    {
        var other = Fx.List(id: "other");
        var grid = Fx.Grid(4, 3);
        grid.Add("buckler", 1, Placement.Grid(0, 0));
        grid.Add("ring", 1, Placement.Grid(2, 0));
        var leather = other.Add("leather").Id();
        var before = Fx.State(other, grid);
        var r = InventoryOps.TryMove(other, leather, grid, Placement.Grid(1, 0));    // covers x=1..2: both stacks
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Equal(before, Fx.State(other, grid));
    }

    [Fact]
    public void Swap_BetweenContainers_RunsTheReverseTransferRule()
    {
        var bag = Fx.List(id: "bag");
        var eq = Fx.Equip();
        eq.Add("axe");
        var sword = bag.Add("sword").Id();
        var rule = new Spy { Veto = ctx => ctx.From.Id == "equipment" };
        var before = Fx.State(bag, eq);
        var r = InventoryOps.TryMove(bag, sword, eq, Placement.Slot("weapon"), null, new MoveOptions { ExtraRules = new[] { rule } });
        Assert.Equal(InventoryError.Vetoed, r.Error);
        Assert.Equal(before, Fx.State(bag, eq));
        Assert.Equal(0, rule.Applied);
        Assert.Equal(new[] { "bag>equipment", "equipment>bag" }, rule.Checked.ToArray());
    }

    [Fact]
    public void Swap_BetweenContainers_AppliesRulesForBothDirections()
    {
        var bag = Fx.List(id: "bag");
        var eq = Fx.Equip();
        eq.Add("axe");
        var sword = bag.Add("sword").Id();
        var rule = new Spy();
        var r = InventoryOps.TryMove(bag, sword, eq, Placement.Slot("weapon"), null, new MoveOptions { ExtraRules = new[] { rule } });
        Assert.True(r.Ok);
        Assert.Equal(2, rule.Applied);
    }

    [Fact]
    public void Swap_RefusedWhenARuleWantsToCopy()
    {
        var bag = Fx.List(id: "bag");
        var eq = Fx.Equip();
        eq.Add("axe");
        var sword = bag.Add("sword").Id();
        var rule = new Spy { Configure = ctx => ctx.CopyInsteadOfMove = true };
        var before = Fx.State(bag, eq);
        var r = InventoryOps.TryMove(bag, sword, eq, Placement.Slot("weapon"), null, new MoveOptions { ExtraRules = new[] { rule } });
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Equal(before, Fx.State(bag, eq));
    }

    [Fact]
    public void SwapInsideOneContainer_ChecksOnlyTheForwardMove()
    {
        var bag = Fx.List();
        var sword = bag.Add("sword", 1, Placement.AtIndex(0)).Id();
        var buckler = bag.Add("buckler", 1, Placement.AtIndex(1)).Id();
        var rule = new Spy();
        var r = InventoryOps.TryMove(bag, buckler, bag, Placement.AtIndex(0), null, new MoveOptions { ExtraRules = new[] { rule } });
        Assert.True(r.Ok);
        Assert.Single(rule.Checked);
        Assert.Equal(1, rule.Applied);
        Assert.Equal(Placement.AtIndex(1), bag.Find(sword)!.Placement);
    }

    // ------------------------------------------------------------------ rules

    [Fact]
    public void ExtraRule_Apply_RunsOnceAfterSuccess_NeverOnFailure()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(1, id: "b");
        b.Add("sword");
        var rule = new Spy();
        var id = a.Add("axe").Id();
        InventoryOps.TryMove(a, id, b, default, null, new MoveOptions { ExtraRules = new[] { rule } });
        Assert.Equal(0, rule.Applied);
        var c = Fx.List(id: "c");
        Assert.True(InventoryOps.TryMove(a, id, c, default, null, new MoveOptions { ExtraRules = new[] { rule } }).Ok);
        Assert.Equal(1, rule.Applied);
    }

    [Fact]
    public void ContainerRules_AreCollectedFromBothSides_WithoutDuplicates()
    {
        var a = Fx.List(id: "a");
        var b = Fx.List(id: "b");
        var rule = new Spy();
        a.TransferRules.Add(rule);
        b.TransferRules.Add(rule);
        var id = a.Add("sword").Id();
        Assert.True(InventoryOps.TryMove(a, id, b, default, null, new MoveOptions { ExtraRules = new[] { rule } }).Ok);
        Assert.Equal(1, rule.Applied);
        Assert.Single(rule.Checked);
    }

    [Fact]
    public void CanMove_NeverMutates_AndMatchesTryMove()
    {
        var scenarios = new (string src, string dst, Placement p, int? qty)[]
        {
            ("sword", "grid", default, null), ("sword", "grid", Placement.Grid(3, 2), null), ("potion", "grid", default, 2),
            ("potion", "grid", default, 9), ("brick", "light", default, null), ("sword", "equip", Placement.Slot("armor"), null),
            ("sword", "equip", Placement.Slot("weapon"), null), ("buckler", "full", default, null), ("sword", "grid", default, 0),
        };
        foreach (var s in scenarios)
        {
            (ItemContainer from, ItemContainer to, string id, Wallet w) Make()
            {
                var from = Fx.List(id: "from");
                var grid = Fx.Grid(4, 3);
                var eq = Fx.Equip();
                eq.Add("axe");
                var light = Fx.List(id: "light", constraints: new MaxWeightConstraint(1));
                var full = Fx.List(1, id: "full");
                full.Add("axe");
                var id = from.Add(s.src, s.src == "potion" ? 5 : 1).Id();
                var to = s.dst switch { "grid" => grid, "equip" => eq, "light" => light, _ => full };
                return (from, to, id, new Wallet());
            }
            var probe = Make();
            var before = Fx.State(probe.from, probe.to);
            var can = InventoryOps.CanMove(probe.from, probe.id, probe.to, s.p, s.qty);
            Assert.Equal(before, Fx.State(probe.from, probe.to));
            Assert.Empty(can.Changes);

            var real = Make();
            var did = InventoryOps.TryMove(real.from, real.id, real.to, s.p, s.qty);
            Assert.True(can.Ok == did.Ok, $"{s}: {can} vs {did}");
            Assert.Equal(did.Error, can.Error);
            Assert.Equal(did.Moved, can.Moved);
        }
    }

    private sealed class Spy : ITransferRule
    {
        public Func<TransferContext, bool>? Veto { get; init; }
        public Action<TransferContext>? Configure { get; init; }
        public List<string> Checked { get; } = new();
        public int Applied { get; private set; }

        public InventoryResult Check(TransferContext context)
        {
            Checked.Add(context.From.Id + ">" + context.To.Id);
            Configure?.Invoke(context);
            return Veto != null && Veto(context) ? InventoryResult.Fail(InventoryError.Vetoed, "no") : InventoryResult.Pass;
        }

        public void Apply(TransferContext context) => Applied++;
    }
}
