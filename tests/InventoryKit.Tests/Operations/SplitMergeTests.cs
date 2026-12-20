namespace InventoryKit.Tests.Operations;

public class SplitMergeTests
{
    [Fact]
    public void Split_CreatesANewStackInTheSameContainer()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 5).Id();
        var r = InventoryOps.TrySplit(bag, id, 2);
        Assert.True(r.Ok);
        Assert.Equal(2, bag.Entries.Count);
        Assert.Equal(3, bag.Find(id)!.Quantity);
        var split = bag.Find(r.Id())!;
        Assert.Equal(2, split.Quantity);
        Assert.NotEqual(id, split.InstanceId);
        Assert.Equal(2, r.Moved);
        Assert.Contains(r.Changes, c => c.Kind == ChangeKind.QuantityChanged && c.InstanceId == id && c.Delta == -2);
        Assert.Contains(r.Changes, c => c.Kind == ChangeKind.Added && c.InstanceId == split.InstanceId && c.Delta == 2);
    }

    [Fact]
    public void Split_DoesNotMergeBackIntoTheSource()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 4).Id();
        InventoryOps.TrySplit(bag, id, 1);
        Assert.Equal(new[] { 1, 3 }, bag.Entries.Select(e => e.Quantity).OrderBy(q => q).ToArray());
    }

    [Fact]
    public void Split_ToAnExplicitPlacement()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 4).Id();
        var r = InventoryOps.TrySplit(bag, id, 1, Placement.AtIndex(7));
        Assert.True(r.Ok);
        Assert.Equal(Placement.AtIndex(7), bag.Find(r.Id())!.Placement);
    }

    [Fact]
    public void Split_IntoAGrid_UsesAFreeCell()
    {
        var grid = Fx.Grid(2, 1);
        var id = grid.Add("potion", 4).Id();
        var r = InventoryOps.TrySplit(grid, id, 2);
        Assert.True(r.Ok);
        Assert.Equal(Placement.Grid(1, 0), grid.Find(r.Id())!.Placement);
    }

    [Fact]
    public void Split_Errors_AreAtomic()
    {
        var bag = Fx.List(1);
        var id = bag.Add("potion", 5).Id();
        var before = Fx.State(bag);
        Assert.Equal(InventoryError.NotFound, InventoryOps.TrySplit(bag, "ghost", 1).Error);
        Assert.Equal(InventoryError.InvalidArgument, InventoryOps.TrySplit(bag, id, 0).Error);
        Assert.Equal(InventoryError.NotEnoughQuantity, InventoryOps.TrySplit(bag, id, 5).Error);
        Assert.Equal(InventoryError.NotEnoughQuantity, InventoryOps.TrySplit(bag, id, 6).Error);
        Assert.Equal(InventoryError.NoSpace, InventoryOps.TrySplit(bag, id, 2).Error);   // list has one slot only
        Assert.Equal(before, Fx.State(bag));
    }

    [Fact]
    public void Split_OfANonStackingItem_IsNotPossible()
    {
        var bag = Fx.List();
        var id = bag.Add("sword").Id();
        Assert.Equal(InventoryError.NotEnoughQuantity, InventoryOps.TrySplit(bag, id, 1).Error);
    }

    private static (ItemContainer bag, string a, string b) TwoStacks(int qa, int qb)
    {
        var bag = Fx.List();
        var a = bag.Add("potion", qa, Placement.AtIndex(0)).Id();
        var b = bag.Add("potion", qb, Placement.AtIndex(1)).Id();
        return (bag, a, b);
    }

    [Fact]
    public void Merge_MovesEverythingThatFits()
    {
        var (bag, a, b) = TwoStacks(3, 2);
        var r = InventoryOps.TryMerge(bag, b, bag, a);
        Assert.True(r.Ok);
        Assert.Equal(2, r.Moved);
        Assert.Equal(a, r.InstanceId);
        Assert.Equal(5, bag.Find(a)!.Quantity);
        Assert.Null(bag.Find(b));
    }

    [Fact]
    public void Merge_OnlyAsManyAsFit()
    {
        var (bag, a, b) = TwoStacks(4, 4);
        var r = InventoryOps.TryMerge(bag, b, bag, a);
        Assert.True(r.Ok);
        Assert.Equal(1, r.Moved);
        Assert.Equal(5, bag.Find(a)!.Quantity);
        Assert.Equal(3, bag.Find(b)!.Quantity);
    }

    [Fact]
    public void Merge_AcrossContainers()
    {
        var x = Fx.List(id: "x");
        var y = Fx.List(id: "y");
        var a = x.Add("potion", 2).Id();
        var b = y.Add("potion", 1).Id();
        Assert.True(InventoryOps.TryMerge(x, a, y, b).Ok);
        Assert.True(x.IsEmpty);
        Assert.Equal(3, y.Find(b)!.Quantity);
    }

    [Fact]
    public void Merge_Errors_AreAtomic()
    {
        var (bag, a, b) = TwoStacks(5, 2);
        var sword = bag.Add("sword").Id();
        var before = Fx.State(bag);
        Assert.Equal(InventoryError.NoSpace, InventoryOps.TryMerge(bag, b, bag, a).Error);              // target full
        Assert.Equal(InventoryError.InvalidArgument, InventoryOps.TryMerge(bag, a, bag, a).Error);      // itself
        Assert.Equal(InventoryError.InvalidArgument, InventoryOps.TryMerge(bag, b, bag, sword).Error);  // different items
        Assert.Equal(InventoryError.NotFound, InventoryOps.TryMerge(bag, "x", bag, a).Error);
        Assert.Equal(InventoryError.NotFound, InventoryOps.TryMerge(bag, a, bag, "x").Error);
        Assert.Equal(before, Fx.State(bag));
    }

    [Fact]
    public void Merge_StacksWithInstanceData_AreRefused()
    {
        var bag = Fx.List();
        var a = InventoryOps.TryAdd(bag, "potion", 1, data: new PropertyBag().Set("label", "x")).Id();
        var b = bag.Add("potion", 1).Id();
        Assert.Equal(InventoryError.InvalidArgument, InventoryOps.TryMerge(bag, b, bag, a).Error);
        Assert.Equal(InventoryError.InvalidArgument, InventoryOps.TryMerge(bag, a, bag, b).Error);
    }

    [Fact]
    public void Merge_RespectsTransferRulesOfTheContainers()
    {
        var x = Fx.List(id: "x");
        var y = Fx.List(id: "y");
        y.TransferRules.Add(new RefuseAll());
        var a = x.Add("potion", 2).Id();
        var b = y.Add("potion", 1).Id();
        var before = Fx.State(x, y);
        Assert.Equal(InventoryError.Vetoed, InventoryOps.TryMerge(x, a, y, b).Error);
        Assert.Equal(before, Fx.State(x, y));
    }

    private sealed class RefuseAll : ITransferRule
    {
        public InventoryResult Check(TransferContext context) => InventoryResult.Fail(InventoryError.Vetoed, "no");
        public void Apply(TransferContext context) { }
    }
}
