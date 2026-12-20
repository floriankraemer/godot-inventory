namespace InventoryKit.Tests.Constraints;

public class MaxWeightConstraintTests
{
    [Fact]
    public void Allows_UpToTheLimit_AndRejectsBeyond()
    {
        var bag = Fx.List(constraints: new MaxWeightConstraint(10));
        Assert.True(bag.Add("brick").Ok);
        Assert.True(bag.Add("brick").Ok);                 // exactly 10
        var r = bag.Add("brick");
        Assert.Equal(InventoryError.Overweight, r.Error);
        Assert.Equal("Too heavy: 15 / 10.", r.Detail);
        Assert.Equal(2, bag.Entries.Count);
    }

    [Fact]
    public void FractionalWeights_AreSummed()
    {
        var bag = Fx.List(constraints: new MaxWeightConstraint(2.5));
        Assert.True(bag.Add("potion", 5).Ok);             // 2.5
        Assert.Equal(InventoryError.Overweight, bag.Add("potion").Error);
    }

    [Fact]
    public void WeightUsesQuantity()
    {
        var bag = Fx.List(constraints: new MaxWeightConstraint(4));
        Assert.Equal(InventoryError.Overweight, bag.Add("potion", 9).Error);   // 4.5
        Assert.True(bag.Add("potion", 8).Ok);                                  // 4.0
    }

    [Fact]
    public void ZeroMax_AllowsOnlyWeightlessItems()
    {
        var bag = Fx.List(constraints: new MaxWeightConstraint(0));
        Assert.Equal(InventoryError.Overweight, bag.Add("brick").Error);
        Assert.True(bag.Add("ghost").Ok);
        Assert.True(bag.Add("ring").Ok);
    }

    [Fact]
    public void NoConstraint_MeansNoLimit()
    {
        var bag = Fx.List();
        Assert.True(bag.Add("brick", 500).Ok);
        Assert.Equal(2500, bag.TotalWeight);
    }

    [Fact]
    public void OnlyObjectsToWhatGetsWorse_RemovalFromOverLimitContainerIsAllowed()
    {
        var bag = Fx.List();
        var a = bag.Add("brick").Id();
        bag.Add("brick");
        bag.Add("brick");                                 // 15
        bag.Constraints.Add(new MaxWeightConstraint(5));  // now far over the limit
        Assert.Equal(InventoryError.Overweight, bag.Add("brick").Error);
        Assert.True(bag.Remove(a).Ok);                    // 10, still over, but better
        Assert.Equal(2, bag.Entries.Count);
    }

    [Fact]
    public void OverLimit_WeightlessAdditionsAreAllowed()
    {
        var bag = Fx.List();
        bag.Add("brick", 3);
        bag.Constraints.Add(new MaxWeightConstraint(5));
        Assert.True(bag.Add("ghost").Ok);
        Assert.Equal(InventoryError.Overweight, bag.Add("potion").Error);
    }

    [Fact]
    public void OverLimit_RearrangingAndSwappingInsideTheContainerIsAllowed()
    {
        var bag = Fx.List(constraints: new MaxWeightConstraint(100));
        var heavy = bag.Add("brick", 1, Placement.AtIndex(0)).Id();
        var light = bag.Add("potion", 1, Placement.AtIndex(1)).Id();
        bag.Constraints.Clear();
        bag.Constraints.Add(new MaxWeightConstraint(1));           // 5.5 now, over
        Assert.True(InventoryOps.TryMove(bag, heavy, bag, Placement.AtIndex(1)).Ok);   // same weight, rearranged
        Assert.Equal(Placement.AtIndex(1), bag.Find(heavy)!.Placement);
        Assert.Equal(Placement.AtIndex(0), bag.Find(light)!.Placement);
    }
}

public class MaxCountConstraintTests
{
    [Fact]
    public void Stacks_CountsStacksNotUnits()
    {
        var bag = Fx.List(constraints: new MaxCountConstraint(2));
        Assert.True(bag.Add("sword").Ok);
        Assert.True(bag.Add("sword").Ok);
        Assert.Equal(InventoryError.NoSpace, bag.Add("sword").Error);
    }

    [Fact]
    public void Stacks_MergingIntoAnExistingStackIsFree()
    {
        var bag = Fx.List(constraints: new MaxCountConstraint(1));
        Assert.True(bag.Add("potion", 3).Ok);
        Assert.True(bag.Add("potion", 2).Ok);              // merges, still one stack
        Assert.Equal(InventoryError.NoSpace, bag.Add("potion", 1).Error);   // full stack -> second stack
        Assert.Equal(5, bag.CountOf("potion"));
    }

    [Fact]
    public void Units_CountsQuantities()
    {
        var bag = Fx.List(constraints: new MaxCountConstraint(5, CountMode.Units));
        Assert.Equal(InventoryError.NoSpace, bag.Add("potion", 6).Error);
        Assert.True(bag.Add("potion", 5).Ok);
        Assert.Equal(InventoryError.NoSpace, bag.Add("potion", 1).Error);
        Assert.Equal(InventoryError.NoSpace, bag.Add("sword").Error);
    }

    [Fact]
    public void Units_AcrossDifferentItems()
    {
        var bag = Fx.List(constraints: new MaxCountConstraint(3, CountMode.Units));
        Assert.True(bag.Add("sword").Ok);
        Assert.True(bag.Add("potion", 2).Ok);
        Assert.Equal(InventoryError.NoSpace, bag.Add("ring").Error);
    }

    [Fact]
    public void RemovalFromOverLimitContainer_IsAllowed()
    {
        var bag = Fx.List();
        var ids = Enumerable.Range(0, 4).Select(_ => bag.Add("sword").Id()).ToList();
        bag.Constraints.Add(new MaxCountConstraint(2));
        Assert.Equal(InventoryError.NoSpace, bag.Add("sword").Error);
        Assert.True(bag.Remove(ids[0]).Ok);
        Assert.Equal(3, bag.Entries.Count);
    }

    [Fact]
    public void NoConstraint_MeansUnlimited()
    {
        var bag = Fx.List();
        Assert.True(bag.Add("arrow", 100_000).Ok);
        Assert.True(bag.Add("sword", 200).Ok);
    }

    [Fact]
    public void ExposesConfiguration()
    {
        var c = new MaxCountConstraint(7, CountMode.Units);
        Assert.Equal((7, CountMode.Units, "max_count"), (c.Max, c.Mode, c.Type));
        Assert.Equal(CountMode.Stacks, new MaxCountConstraint(1).Mode);
    }
}

public class AllowedIdsConstraintTests
{
    [Fact]
    public void OnlyListedIdsMayEnter()
    {
        var book = Fx.List(3, constraints: new AllowedIdsConstraint(new[] { "firebolt", "frost" }));
        Assert.True(book.Add("firebolt").Ok);
        Assert.True(book.Add("frost").Ok);
        var r = book.Add("mend");
        Assert.Equal(InventoryError.ConstraintFailed, r.Error);
        Assert.Equal(2, book.Entries.Count);
    }

    [Fact]
    public void EmptyIdList_AllowsNothing()
    {
        Assert.Equal(InventoryError.ConstraintFailed, Fx.List(constraints: new AllowedIdsConstraint(Array.Empty<string>())).Add("frost").Error);
    }

    [Fact]
    public void NoConstraint_AllowsEverything()
    {
        Assert.True(Fx.List().Add("mend").Ok);
    }

    [Fact]
    public void RemovingAndRearrangingNeverFails()
    {
        var book = Fx.List(constraints: new AllowedIdsConstraint(new[] { "frost" }));
        var id = book.Add("frost").Id();
        book.Constraints.Clear();
        book.Add("mend");
        book.Constraints.Add(new AllowedIdsConstraint(new[] { "frost" }));
        Assert.True(InventoryOps.TryMove(book, id, book, Placement.AtIndex(9)).Ok);
        Assert.True(book.Remove(book.Entries.First(e => e.DefinitionId == "mend").InstanceId).Ok);
    }

    [Fact]
    public void MovingAnIllegalItemInIsRejected()
    {
        var all = Fx.List(id: "all");
        var book = Fx.List(id: "book", constraints: new AllowedIdsConstraint(new[] { "frost" }));
        var mend = all.Add("mend").Id();
        var r = InventoryOps.TryMove(all, mend, book);
        Assert.Equal(InventoryError.ConstraintFailed, r.Error);
        Assert.Single(all.Entries);
        Assert.True(book.IsEmpty);
    }
}

public class TagFilterConstraintTests
{
    [Fact]
    public void RequireAny()
    {
        var bag = Fx.List(constraints: new TagFilterConstraint(requireAny: new[] { "weapon", "armor" }));
        Assert.True(bag.Add("sword").Ok);
        Assert.True(bag.Add("leather").Ok);
        Assert.Equal(InventoryError.ConstraintFailed, bag.Add("potion").Error);
    }

    [Fact]
    public void RequireAll()
    {
        var bag = Fx.List(constraints: new TagFilterConstraint(requireAll: new[] { "gear", "weapon" }));
        Assert.True(bag.Add("sword").Ok);
        Assert.Equal(InventoryError.ConstraintFailed, bag.Add("leather").Error);   // gear but not weapon
    }

    [Fact]
    public void Forbid()
    {
        var bag = Fx.List(constraints: new TagFilterConstraint(forbid: new[] { "consumable" }));
        Assert.True(bag.Add("sword").Ok);
        Assert.Equal(InventoryError.ConstraintFailed, bag.Add("potion").Error);
    }

    [Fact]
    public void Combined()
    {
        var bag = Fx.List(constraints: new TagFilterConstraint(new[] { "weapon", "armor" }, new[] { "gear" }, new[] { "armor" }));
        Assert.True(bag.Add("sword").Ok);
        Assert.Equal(InventoryError.ConstraintFailed, bag.Add("leather").Error);   // forbidden
        Assert.Equal(InventoryError.ConstraintFailed, bag.Add("ring").Error);      // none of requireAny
    }

    [Fact]
    public void NoRules_AllowEverything()
    {
        var c = new TagFilterConstraint();
        Assert.Empty(c.RequireAny);
        Assert.Empty(c.RequireAll);
        Assert.Empty(c.Forbid);
        Assert.True(Fx.List(constraints: c).Add("brick").Ok);
    }

    [Fact]
    public void ItemWithoutTags_FailsRequireAny()
    {
        Assert.Equal(InventoryError.ConstraintFailed, Fx.List(constraints: new TagFilterConstraint(requireAny: new[] { "gear" })).Add("brick").Error);
    }
}

public class MaxWithTagConstraintTests
{
    [Fact]
    public void LimitsTaggedStacks_NotOthers()
    {
        var bag = Fx.List(constraints: new MaxWithTagConstraint("ring", 2));
        Assert.True(bag.Add("ring").Ok);
        Assert.True(bag.Add("ring").Ok);
        var r = bag.Add("ring");
        Assert.Equal(InventoryError.ConstraintFailed, r.Error);
        Assert.Contains("ring", r.Detail);
        Assert.True(bag.Add("sword").Ok);
        Assert.True(bag.Add("potion", 9).Ok);
    }

    [Fact]
    public void UnitsMode_CountsQuantities()
    {
        var bag = Fx.List(constraints: new MaxWithTagConstraint("consumable", 6, CountMode.Units));
        Assert.True(bag.Add("potion", 5).Ok);
        Assert.Equal(InventoryError.ConstraintFailed, bag.Add("potion", 2).Error);
        Assert.True(bag.Add("potion", 1).Ok);
        Assert.Equal(6, bag.CountOf("potion"));
    }

    [Fact]
    public void StacksMode_MergingIsFree()
    {
        var bag = Fx.List(constraints: new MaxWithTagConstraint("consumable", 1));
        Assert.True(bag.Add("potion", 2).Ok);
        Assert.True(bag.Add("potion", 2).Ok);
    }

    [Fact]
    public void OverLimit_RemovalAllowed_AdditionNot()
    {
        var bag = Fx.List();
        var first = bag.Add("ring").Id();
        bag.Add("ring"); bag.Add("ring");
        bag.Constraints.Add(new MaxWithTagConstraint("ring", 1));
        Assert.Equal(InventoryError.ConstraintFailed, bag.Add("ring").Error);
        Assert.True(bag.Remove(first).Ok);
    }

    [Fact]
    public void NoConstraint_MeansUnlimited()
    {
        Assert.True(Fx.List().Add("ring", 50).Ok);
    }
}

public class PredicateConstraintTests
{
    [Fact]
    public void CustomRule_SeesIncomingDeltas()
    {
        var bag = Fx.List(constraints: new PredicateConstraint("only_potions", ctx =>
            ctx.Incoming.Any(d => d.Definition.Id != "potion")
                ? InventoryResult.Fail(InventoryError.ConstraintFailed, "Only potions.")
                : InventoryResult.Pass));
        Assert.True(bag.Add("potion").Ok);
        var r = bag.Add("sword");
        Assert.Equal(InventoryError.ConstraintFailed, r.Error);
        Assert.Equal("Only potions.", r.Detail);
        Assert.Equal("only_potions", bag.Constraints[0].Type);
    }

    [Fact]
    public void ContextExposesBeforeAndAfterNumbers()
    {
        var seen = new List<(double before, double after, int units, int stacks, int tagged)>();
        var bag = Fx.List(constraints: new PredicateConstraint("spy", ctx =>
        {
            seen.Add((ctx.WeightBefore, ctx.WeightAfter, ctx.CountAfter(CountMode.Units), ctx.CountAfter(CountMode.Stacks), ctx.CountWithTagAfter("consumable", CountMode.Units)));
            return InventoryResult.Pass;
        }));
        bag.Add("sword");
        bag.Add("potion", 3);
        Assert.Equal((0.0, 3.0, 1, 1, 0), seen[0]);
        Assert.Equal((3.0, 4.5, 4, 2, 3), seen[1]);
    }

    [Fact]
    public void FailingConstraintBlocksRemovalToo_AndLeavesStateUntouched()
    {
        var bag = Fx.List();
        var id = bag.Add("sword").Id();
        bag.Constraints.Add(new PredicateConstraint("frozen", ctx =>
            ctx.Deltas.Any(d => d.Delta < 0) ? InventoryResult.Fail(InventoryError.ConstraintFailed, "Frozen.") : InventoryResult.Pass));
        var before = Fx.State(bag);
        Assert.Equal(InventoryError.ConstraintFailed, bag.Remove(id).Error);
        Assert.Equal(before, Fx.State(bag));
    }

    [Fact]
    public void ConstraintsRunInOrder_FirstFailureWins()
    {
        var bag = Fx.List(constraints: new IContainerConstraint[]
        {
            new PredicateConstraint("a", _ => InventoryResult.Fail(InventoryError.NoSpace, "first")),
            new PredicateConstraint("b", _ => InventoryResult.Fail(InventoryError.Overweight, "second")),
        });
        Assert.Equal("first", bag.Add("sword").Detail);
    }
}

public class TotalWeightConstraintTests
{
    private static Inventory Build(double max, params string[] ids)
    {
        var cat = Fx.Catalog();
        var inv = new Inventory("hero", cat);
        inv.AddContainer(new ItemContainer("a", new ListLayout(), cat));
        inv.AddContainer(new ItemContainer("b", new ListLayout(), cat));
        inv.AddContainer(new ItemContainer("c", new ListLayout(), cat));
        inv.Constraints.Add(new TotalWeightConstraint(max, ids));
        return inv;
    }

    [Fact]
    public void SumsAcrossAllContainers_WhenNoneListed()
    {
        var inv = Build(10);
        Assert.True(inv["a"].Add("brick").Ok);
        Assert.True(inv["b"].Add("brick").Ok);                    // 10
        var r = inv["c"].Add("potion");
        Assert.Equal(InventoryError.Overweight, r.Error);
        Assert.Equal("Too heavy: 10.5 / 10.", r.Detail);
        Assert.True(inv["c"].IsEmpty);
    }

    [Fact]
    public void OnlyListedContainersCount()
    {
        var inv = Build(10, "a", "b");
        Assert.True(inv["c"].Add("brick", 20).Ok);                // c is not counted
        Assert.True(inv["a"].Add("brick", 2).Ok);
        Assert.Equal(InventoryError.Overweight, inv["b"].Add("potion").Error);
    }

    [Fact]
    public void MovingBetweenCountedContainers_AtTheLimit_Passes()
    {
        var inv = Build(10, "a", "b");
        var id = inv["a"].Add("brick", 2).Id();
        Assert.True(inv["a"].Entries.Count == 2);
        var moved = InventoryOps.TryMove(inv["a"], inv["a"].Entries[0].InstanceId, inv["b"]);
        Assert.True(moved.Ok);
        Assert.Equal(5, inv["b"].TotalWeight);
        Assert.NotNull(id);
    }

    [Fact]
    public void MovingFromUncountedIntoCountedContainer_IsChecked()
    {
        var inv = Build(10, "a");
        inv["a"].Add("brick", 2);
        var heavy = inv["c"].Add("brick").Id();
        var r = InventoryOps.TryMove(inv["c"], heavy, inv["a"]);
        Assert.Equal(InventoryError.Overweight, r.Error);
        Assert.Single(inv["c"].Entries);
    }

    [Fact]
    public void OverLimit_RemovalAllowed()
    {
        var inv = Build(100);
        var id = inv["a"].Add("brick").Id();
        inv["b"].Add("brick");
        inv.Constraints.Clear();
        inv.Constraints.Add(new TotalWeightConstraint(1));
        Assert.Equal(InventoryError.Overweight, inv["a"].Add("potion").Error);
        Assert.True(inv["a"].Remove(id).Ok);
    }

    [Fact]
    public void NoInventoryConstraint_MeansUnlimited()
    {
        var inv = new Inventory("x", Fx.Catalog());
        inv.AddContainer(new ItemContainer("a", new ListLayout(), inv.Catalog));
        Assert.True(inv["a"].Add("brick", 1000).Ok);
    }

    [Fact]
    public void ContainerOutsideAnInventory_IsNotSubjectToInventoryConstraints()
    {
        var inv = Build(1);
        var loose = Fx.List();
        Assert.True(loose.Add("brick").Ok);
        Assert.True(inv["a"].IsEmpty);
    }

    [Fact]
    public void ExposesConfiguration()
    {
        var c = new TotalWeightConstraint(12, "a", "b");
        Assert.Equal(12, c.Max);
        Assert.Equal(new[] { "a", "b" }, c.ContainerIds.ToArray());
        Assert.Equal("total_weight", c.Type);
        Assert.Empty(new TotalWeightConstraint(1).ContainerIds);
    }
}
