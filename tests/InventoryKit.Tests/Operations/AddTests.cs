namespace InventoryKit.Tests.Operations;

public class AddTests
{
    [Fact]
    public void NonStackable_QuantityBecomesSeparateStacks()
    {
        var bag = Fx.List();
        var r = bag.Add("sword", 3);
        Assert.True(r.Ok);
        Assert.Equal(3, r.Moved);
        Assert.Equal(0, r.Remaining);
        Assert.Equal(3, bag.Entries.Count);
        Assert.All(bag.Entries, e => Assert.Equal(1, e.Quantity));
        Assert.Equal(3, r.Changes.Count(c => c.Kind == ChangeKind.Added));
    }

    [Fact]
    public void LimitedStacks_FillStackThenOpenNext()
    {
        var bag = Fx.List();
        var r = bag.Add("potion", 7);
        Assert.True(r.Ok);
        Assert.Equal(new[] { 2, 5 }, bag.Entries.Select(e => e.Quantity).OrderBy(q => q).ToArray());
        Assert.Equal(7, bag.CountOf("potion"));
    }

    [Fact]
    public void LimitedStacks_TopUpExistingStacksFirst()
    {
        var bag = Fx.List();
        bag.Add("potion", 7);                               // [5, 2]
        var r = bag.Add("potion", 3);                       // tops the 2 up to 5
        Assert.True(r.Ok);
        Assert.Equal(2, bag.Entries.Count);
        Assert.All(bag.Entries, e => Assert.Equal(5, e.Quantity));
        Assert.Single(r.Changes);
        Assert.Equal(ChangeKind.QuantityChanged, r.Changes[0].Kind);
        Assert.Equal(3, r.Changes[0].Delta);
        Assert.Equal(5, r.Changes[0].Quantity);
    }

    [Fact]
    public void UnlimitedStacks_NeverSplit()
    {
        var bag = Fx.List();
        var id = bag.Add("arrow", 1000).Id();
        Assert.Single(bag.Entries);
        var r = bag.Add("arrow", 500);
        Assert.True(r.Ok);
        Assert.Single(bag.Entries);
        Assert.Equal(1500, bag.Find(id)!.Quantity);
        Assert.Equal(id, r.InstanceId);
    }

    [Fact]
    public void ResultInstanceId_IsTheFirstStackTouched()
    {
        var bag = Fx.List();
        var first = bag.Add("potion", 2).Id();
        var r = bag.Add("potion", 6);                      // tops up `first`, then a new stack
        Assert.Equal(first, r.InstanceId);
    }

    [Fact]
    public void AllOrNothing_ByDefault_WhenLayoutRunsOut()
    {
        var bag = Fx.List(2);
        var r = bag.Add("sword", 5);
        Assert.False(r.Ok);
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.True(bag.IsEmpty);
    }

    [Fact]
    public void Partial_TrimmedByLayout()
    {
        var bag = Fx.List(2);
        var r = InventoryOps.TryAdd(bag, "sword", 5, allowPartial: true);
        Assert.True(r.Ok);
        Assert.Equal(2, r.Moved);
        Assert.Equal(3, r.Remaining);
        Assert.Equal(2, bag.Entries.Count);
    }

    [Fact]
    public void Partial_NothingFits_Fails()
    {
        var bag = Fx.List(1);
        bag.Add("sword");
        var r = InventoryOps.TryAdd(bag, "sword", 2, allowPartial: true);
        Assert.False(r.Ok);
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Single(bag.Entries);
    }

    [Fact]
    public void Partial_TrimmedByWeight()
    {
        var bag = Fx.List(constraints: new MaxWeightConstraint(4.5));
        var r = InventoryOps.TryAdd(bag, "potion", 14, allowPartial: true);
        Assert.True(r.Ok);
        Assert.Equal(9, r.Moved);
        Assert.Equal(5, r.Remaining);
        Assert.Equal(9, bag.CountOf("potion"));
        Assert.Equal(4.5, bag.TotalWeight);
    }

    [Fact]
    public void Partial_TrimmedByWeight_AlreadyCarrying()
    {
        var bag = Fx.List(constraints: new MaxWeightConstraint(10));
        bag.Add("brick");
        var r = InventoryOps.TryAdd(bag, "brick", 4, allowPartial: true);
        Assert.Equal((1, 3), (r.Moved, r.Remaining));
        Assert.Equal(2, bag.Entries.Count);
    }

    [Fact]
    public void Partial_NotEvenOneUnitFits_FailsWithTheConstraintError()
    {
        var bag = Fx.List(constraints: new MaxWeightConstraint(5));
        var r = InventoryOps.TryAdd(bag, "leather", 2, allowPartial: true);
        Assert.False(r.Ok);
        Assert.Equal(InventoryError.Overweight, r.Error);
        Assert.True(bag.IsEmpty);
    }

    [Fact]
    public void Partial_TrimmedByInventoryConstraint()
    {
        var inv = Fx.Hero();
        inv.Constraints.Add(new TotalWeightConstraint(10));
        inv["spells"].Constraints.Clear();
        var r = InventoryOps.TryAdd(inv["backpack"], "brick", 5, allowPartial: true);
        Assert.Equal((2, 3), (r.Moved, r.Remaining));
    }

    [Fact]
    public void Partial_TrimmedByCountConstraint()
    {
        var bag = Fx.List(constraints: new MaxCountConstraint(7, CountMode.Units));
        var r = InventoryOps.TryAdd(bag, "potion", 10, allowPartial: true);
        Assert.Equal((7, 3), (r.Moved, r.Remaining));
    }

    [Fact]
    public void Partial_WithAllowedIds_RejectingEverything_Fails()
    {
        var bag = Fx.List(constraints: new AllowedIdsConstraint(new[] { "frost" }));
        var r = InventoryOps.TryAdd(bag, "mend", 3, allowPartial: true);
        Assert.False(r.Ok);
        Assert.Equal(InventoryError.ConstraintFailed, r.Error);
    }

    [Fact]
    public void Partial_ExplicitPlacementOverflowsOneStack()
    {
        var bag = Fx.List();
        var r = InventoryOps.TryAdd(bag, "potion", 7, Placement.AtIndex(3), allowPartial: true);
        Assert.Equal((5, 2), (r.Moved, r.Remaining));
        Assert.Equal(Placement.AtIndex(3), bag.Entries.Single().Placement);
        var strict = Fx.List().Add("potion", 7, Placement.AtIndex(3));
        Assert.Equal(InventoryError.NoSpace, strict.Error);
    }

    [Fact]
    public void UnknownItem_AndInvalidQuantity()
    {
        var bag = Fx.List();
        Assert.Equal(InventoryError.UnknownItem, bag.Add("nope").Error);
        Assert.Equal(InventoryError.InvalidArgument, bag.Add("sword", 0).Error);
        Assert.Equal(InventoryError.InvalidArgument, bag.Add("sword", -3).Error);
        Assert.True(bag.IsEmpty);
    }

    [Fact]
    public void AddStack_KeepsItsInstanceId()
    {
        var bag = Fx.List();
        var r = bag.Add(new ItemStack("sword", 1, "my-sword"));
        Assert.True(r.Ok);
        Assert.Equal("my-sword", r.InstanceId);
        Assert.NotNull(bag.Find("my-sword"));
    }

    [Fact]
    public void AddStack_AlreadyInContainer_IsInvalid()
    {
        var bag = Fx.List();
        bag.Add(new ItemStack("sword", 1, "dup"));
        Assert.Equal(InventoryError.InvalidArgument, bag.Add(new ItemStack("sword", 1, "dup")).Error);
        Assert.Single(bag.Entries);
    }

    [Fact]
    public void AddStack_MergesIntoExisting_UsingExistingId()
    {
        var bag = Fx.List();
        var existing = bag.Add("potion", 2).Id();
        var r = bag.Add(new ItemStack("potion", 2, "incoming"));
        Assert.True(r.Ok);
        Assert.Equal(existing, r.InstanceId);
        Assert.Null(bag.Find("incoming"));
        Assert.Equal(4, bag.Find(existing)!.Quantity);
    }

    [Fact]
    public void StacksWithInstanceData_NeverMerge()
    {
        var bag = Fx.List();
        bag.Add("potion", 2);
        var data = new PropertyBag().Set("label", "special");
        var r = InventoryOps.TryAdd(bag, "potion", 1, data: data);
        Assert.True(r.Ok);
        Assert.Equal(2, bag.Entries.Count);
        Assert.Equal("special", bag.Find(r.Id())!.Stack.Data.GetString("label"));
        // plain potions do not merge into the data stack either
        bag.Add("potion", 1);
        Assert.Equal(1, bag.Find(r.Id())!.Quantity);
    }

    [Fact]
    public void AddWithData_CopiesDataPerStack()
    {
        var bag = Fx.List();
        var data = new PropertyBag().Set("durability", 40);
        var r = InventoryOps.TryAdd(bag, "sword", 2, data: data);
        Assert.True(r.Ok);
        var stacks = bag.Entries.Select(e => e.Stack).ToList();
        Assert.All(stacks, s => Assert.Equal(40, s.Data.GetInt("durability")));
        stacks[0].Data.Set("durability", 1);
        Assert.Equal(40, stacks[1].Data.GetInt("durability"));
    }

    [Fact]
    public void CanAdd_NeverMutates_AndMatchesTryAdd()
    {
        var scenarios = new (string def, int qty, Placement placement, bool partial)[]
        {
            ("sword", 1, default, false), ("sword", 5, default, false), ("sword", 5, default, true),
            ("potion", 14, default, false), ("potion", 14, default, true), ("potion", 7, Placement.AtIndex(1), false),
            ("potion", 7, Placement.AtIndex(1), true), ("brick", 3, default, false), ("brick", 3, default, true),
            ("leather", 1, default, false), ("nope", 1, default, false), ("sword", 0, default, false),
            ("sword", 1, Placement.Grid(0, 0), false), ("sword", 1, Placement.AtIndex(0), false), ("arrow", 100, default, false),
        };
        foreach (var s in scenarios)
        {
            ItemContainer Make()
            {
                var c = Fx.List(4, constraints: new MaxWeightConstraint(9));
                c.Add("potion", 3);
                c.Add("sword", 1, Placement.AtIndex(1));
                return c;
            }
            var probe = Make();
            var before = Fx.State(probe);
            var can = InventoryOps.CanAdd(probe, s.def, s.qty, s.placement, s.partial);
            Assert.Equal(before, Fx.State(probe));
            Assert.Empty(can.Changes);

            var real = Make();
            var did = InventoryOps.TryAdd(real, s.def, s.qty, s.placement, s.partial);
            Assert.True(can.Ok == did.Ok, $"{s}: Ok differs ({can} vs {did})");
            Assert.Equal(did.Error, can.Error);
            Assert.Equal(did.Moved, can.Moved);
            Assert.Equal(did.Remaining, can.Remaining);
        }
    }

    [Fact]
    public void CanAdd_Stack_NeverMutates()
    {
        var bag = Fx.List(1);
        bag.Add("sword");
        var before = Fx.State(bag);
        var stack = new ItemStack("sword", 1, "x");
        Assert.Equal(InventoryError.NoSpace, InventoryOps.CanAdd(bag, stack).Error);
        Assert.Equal(before, Fx.State(bag));
        Assert.True(InventoryOps.CanAdd(Fx.List(), stack).Ok);
    }

    [Fact]
    public void Add_IntoGridWithExplicitPlacement_AndRemainingOnSuccessIsZero()
    {
        var grid = Fx.Grid();
        var r = grid.Add("buckler", 1, Placement.Grid(1, 1));
        Assert.True(r.Ok);
        Assert.Equal(0, r.Remaining);
        Assert.Equal(1, r.Moved);
    }
}
