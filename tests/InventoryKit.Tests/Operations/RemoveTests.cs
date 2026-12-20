namespace InventoryKit.Tests.Operations;

public class RemoveTests
{
    [Fact]
    public void RemoveWholeStack()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 3).Id();
        var r = bag.Remove(id);
        Assert.True(r.Ok);
        Assert.True(bag.IsEmpty);
        Assert.Equal(3, r.Moved);
        Assert.Equal(id, r.Removed!.InstanceId);
        Assert.Equal(3, r.Removed.Quantity);
        var change = Assert.Single(r.Changes);
        Assert.Equal((ChangeKind.Removed, 0, -3), (change.Kind, change.Quantity, change.Delta));
    }

    [Fact]
    public void RemoveWholeStack_ByExplicitFullQuantity()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 3).Id();
        Assert.True(bag.Remove(id, 3).Ok);
        Assert.True(bag.IsEmpty);
    }

    [Fact]
    public void RemovePartial_GivesANewInstanceIdToTheRemovedPart()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 5, Placement.AtIndex(0)).Id();
        var r = bag.Remove(id, 2);
        Assert.True(r.Ok);
        Assert.Equal(2, r.Removed!.Quantity);
        Assert.NotEqual(id, r.Removed.InstanceId);
        Assert.Equal("potion", r.Removed.DefinitionId);
        Assert.Equal(3, bag.Find(id)!.Quantity);
        var change = Assert.Single(r.Changes);
        Assert.Equal((ChangeKind.QuantityChanged, 3, -2), (change.Kind, change.Quantity, change.Delta));
    }

    [Fact]
    public void RemovePartial_CopiesInstanceData()
    {
        var bag = Fx.List();
        var id = InventoryOps.TryAdd(bag, "potion", 4, data: new PropertyBag().Set("label", "x")).Id();
        var r = bag.Remove(id, 1);
        Assert.Equal("x", r.Removed!.Data.GetString("label"));
        Assert.NotSame(bag.Find(id)!.Stack.Data, r.Removed.Data);
    }

    [Fact]
    public void Errors_NotFound_TooMany_Invalid()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 3).Id();
        Assert.Equal(InventoryError.NotFound, bag.Remove("ghost").Error);
        Assert.Equal(InventoryError.NotEnoughQuantity, bag.Remove(id, 4).Error);
        Assert.Equal(InventoryError.InvalidArgument, bag.Remove(id, 0).Error);
        Assert.Equal(InventoryError.InvalidArgument, bag.Remove(id, -1).Error);
        Assert.Equal(3, bag.Find(id)!.Quantity);
    }

    [Fact]
    public void CanRemove_DoesNotMutate_AndMatches()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 3).Id();
        var before = Fx.State(bag);
        foreach (var q in new int?[] { null, 1, 3, 4, 0 })
        {
            var can = InventoryOps.CanRemove(bag, id, q);
            Assert.Equal(before, Fx.State(bag));
            var probe = Fx.List();
            var pid = probe.Add("potion", 3).Id();
            var did = InventoryOps.TryRemove(probe, pid, q);
            Assert.Equal((did.Ok, did.Error, did.Moved), (can.Ok, can.Error, can.Moved));
        }
        Assert.Equal(InventoryError.NotFound, InventoryOps.CanRemove(bag, "zzz").Error);
    }

    [Fact]
    public void RemoveDefinition_TakesSmallestStacksFirst()
    {
        var bag = Fx.List();
        bag.Add("potion", 7);                                 // [5, 2]
        var big = bag.Entries.First(e => e.Quantity == 5).InstanceId;
        var r = bag.RemoveDefinition("potion", 3);
        Assert.True(r.Ok);
        Assert.Equal(3, r.Moved);
        Assert.Equal(3, r.Removed!.Quantity);
        Assert.Equal("potion", r.Removed.DefinitionId);
        Assert.Single(bag.Entries);
        Assert.Equal(big, bag.Entries[0].InstanceId);
        Assert.Equal(4, bag.Entries[0].Quantity);
        Assert.Equal(2, r.Changes.Count);
    }

    [Fact]
    public void RemoveDefinition_AllOfIt()
    {
        var bag = Fx.List();
        bag.Add("potion", 7);
        Assert.True(bag.RemoveDefinition("potion", 7).Ok);
        Assert.True(bag.IsEmpty);
    }

    [Fact]
    public void RemoveDefinition_Errors_AreAtomic()
    {
        var bag = Fx.List();
        bag.Add("potion", 7);
        bag.Add("sword");
        var before = Fx.State(bag);
        Assert.Equal(InventoryError.NotEnoughQuantity, bag.RemoveDefinition("potion", 8).Error);
        Assert.Equal(InventoryError.NotEnoughQuantity, bag.RemoveDefinition("ring", 1).Error);
        Assert.Equal(InventoryError.InvalidArgument, bag.RemoveDefinition("potion", 0).Error);
        Assert.Equal(InventoryError.UnknownItem, bag.RemoveDefinition("nope", 1).Error);
        Assert.Equal(before, Fx.State(bag));
    }

    [Fact]
    public void RemoveDefinition_AcrossSeveralNonStackingStacks()
    {
        var bag = Fx.List();
        bag.Add("sword", 3);
        bag.Add("axe");
        var r = bag.RemoveDefinition("sword", 2);
        Assert.True(r.Ok);
        Assert.Equal(1, bag.CountOf("sword"));
        Assert.Equal(1, bag.CountOf("axe"));
    }

    [Fact]
    public void RemovalBlockedByACustomConstraint_ChangesNothing()
    {
        var bag = Fx.List();
        bag.Add("potion", 7);
        bag.Constraints.Add(new PredicateConstraint("frozen", c => c.Deltas.Any(d => d.Delta < 0)
            ? InventoryResult.Fail(InventoryError.ConstraintFailed, "no") : InventoryResult.Pass));
        var before = Fx.State(bag);
        Assert.False(bag.RemoveDefinition("potion", 3).Ok);
        Assert.Equal(before, Fx.State(bag));
    }
}
