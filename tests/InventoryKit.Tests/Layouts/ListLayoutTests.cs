namespace InventoryKit.Tests.Layouts;

public class ListLayoutTests
{
    [Fact]
    public void Unlimited_AcceptsManyStacks_WithConsecutiveIndices()
    {
        var bag = Fx.List();
        for (var i = 0; i < 100; i++) Assert.True(bag.Add("sword").Ok);
        Assert.Equal(100, bag.Entries.Count);
        Assert.Equal(Enumerable.Range(0, 100), bag.Entries.Select(e => e.Placement.Index).OrderBy(i => i));
    }

    [Fact]
    public void MaxSlots_LimitsStacks()
    {
        var bag = Fx.List(2);
        Assert.True(bag.Add("sword").Ok);
        Assert.True(bag.Add("sword").Ok);
        var r = bag.Add("sword");
        Assert.False(r.Ok);
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Equal(2, bag.Entries.Count);
    }

    [Fact]
    public void MaxSlotsZero_RejectsEverything()
    {
        var bag = Fx.List(0);
        Assert.Equal(0, ((ListLayout)bag.Layout).MaxSlots);
        Assert.Equal(InventoryError.NoSpace, bag.Add("sword").Error);
        Assert.Equal(InventoryError.NoSpace, bag.Add("potion").Error);
        Assert.True(bag.IsEmpty);
    }

    [Fact]
    public void NegativeMaxSlots_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ListLayout(-1));
    }

    [Fact]
    public void NullMaxSlots_MeansUnlimited()
    {
        Assert.Null(new ListLayout().MaxSlots);
        Assert.Null(new ListLayout(null).MaxSlots);
    }

    [Fact]
    public void SlotCost_CountsAgainstMaxSlots()
    {
        var bag = Fx.List(3);
        Assert.True(bag.Add("boulder").Ok);                  // 2 of 3
        Assert.Equal(InventoryError.NoSpace, bag.Add("boulder").Error);   // would be 4
        Assert.True(bag.Add("sword").Ok);                    // 3 of 3
        Assert.Equal(InventoryError.NoSpace, bag.Add("sword").Error);
    }

    [Fact]
    public void SlotCost_LargerThanMaxSlots_NeverFits()
    {
        Assert.Equal(InventoryError.NoSpace, Fx.List(1).Add("boulder").Error);
    }

    [Fact]
    public void UsedSlots_SumsSlotCosts_AndHonoursIgnore()
    {
        var bag = Fx.List(10);
        var boulder = bag.Add("boulder").Id();
        bag.Add("sword");
        var layout = (ListLayout)bag.Layout;
        Assert.Equal(3, layout.UsedSlots(bag.Entries, bag.Catalog));
        Assert.Equal(1, layout.UsedSlots(bag.Entries, bag.Catalog, new HashSet<string> { boulder }));
    }

    [Fact]
    public void Auto_PicksLowestFreeIndex()
    {
        var bag = Fx.List();
        var a = bag.Add("sword").Id();
        var b = bag.Add("sword").Id();
        bag.Add("sword");
        Assert.True(bag.Remove(b).Ok);
        var again = bag.Add("sword");
        Assert.Equal(1, bag.Find(again.Id())!.Placement.Index);
        Assert.Equal(0, bag.Find(a)!.Placement.Index);
    }

    [Fact]
    public void ExplicitIndex_IsUsed_AndOccupiedIndexIsNoSpace()
    {
        var bag = Fx.List();
        var first = bag.Add("sword", 1, Placement.AtIndex(5));
        Assert.True(first.Ok);
        Assert.Equal(Placement.AtIndex(5), bag.Find(first.Id())!.Placement);
        var second = bag.Add("sword", 1, Placement.AtIndex(5));
        Assert.False(second.Ok);
        Assert.Equal(InventoryError.NoSpace, second.Error);
        Assert.Single(bag.Entries);
    }

    [Fact]
    public void Resolve_OccupiedIndex_ReportsTheOccupant()
    {
        var bag = Fx.List();
        var id = bag.Add("sword", 1, Placement.AtIndex(2)).Id();
        var layout = (ListLayout)bag.Layout;
        var r = layout.Resolve(new LayoutRequest(bag.Entries, bag.Catalog, bag.Catalog.Get("axe"), Placement.AtIndex(2)));
        Assert.False(r.Ok);
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Equal(new[] { id }, r.Occupants.ToArray());
    }

    [Fact]
    public void Resolve_IgnoredEntriesDoNotOccupy()
    {
        var bag = Fx.List(1);
        var id = bag.Add("sword", 1, Placement.AtIndex(0)).Id();
        var layout = (ListLayout)bag.Layout;
        var r = layout.Resolve(new LayoutRequest(bag.Entries, bag.Catalog, bag.Catalog.Get("axe"), Placement.AtIndex(0), new HashSet<string> { id }));
        Assert.True(r.Ok);
        Assert.Equal(Placement.AtIndex(0), r.Placement);
    }

    [Fact]
    public void ExplicitIndex_OccupiedBySameStackable_MergesInstead()
    {
        var bag = Fx.List();
        var id = bag.Add("potion", 2, Placement.AtIndex(0)).Id();
        var r = bag.Add("potion", 1, Placement.AtIndex(0));
        Assert.True(r.Ok);
        Assert.Equal(id, r.InstanceId);
        Assert.Single(bag.Entries);
        Assert.Equal(3, bag.Find(id)!.Quantity);
    }

    [Fact]
    public void NegativeIndex_IsInvalid()
    {
        Assert.Equal(InventoryError.InvalidArgument, Fx.List().Add("sword", 1, Placement.AtIndex(-1)).Error);
    }

    [Fact]
    public void WrongPlacementKind_IsInvalidArgument()
    {
        var bag = Fx.List();
        Assert.Equal(InventoryError.InvalidArgument, bag.Add("sword", 1, Placement.Grid(0, 0)).Error);
        Assert.Equal(InventoryError.InvalidArgument, bag.Add("sword", 1, Placement.Slot("x")).Error);
        Assert.True(bag.IsEmpty);
    }

    [Fact]
    public void Accepts_ChecksKindAndSign()
    {
        var l = new ListLayout(2);
        var d = new ItemDefinition("x");
        Assert.True(l.Accepts(d, Placement.AtIndex(0)));
        Assert.False(l.Accepts(d, Placement.AtIndex(-1)));
        Assert.False(l.Accepts(d, Placement.Grid(0, 0)));
        Assert.Equal("list", l.Type);
    }
}
