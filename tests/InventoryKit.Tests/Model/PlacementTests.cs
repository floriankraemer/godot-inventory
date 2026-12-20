namespace InventoryKit.Tests.Model;

public class PlacementTests
{
    [Fact]
    public void Default_IsAuto()
    {
        Placement p = default;
        Assert.Equal(PlacementKind.Auto, p.Kind);
        Assert.True(p.IsAuto);
        Assert.Equal(Placement.Auto, p);
        Assert.Equal("auto", p.ToString());
    }

    [Fact]
    public void AtIndex_SetsIndex()
    {
        var p = Placement.AtIndex(4);
        Assert.Equal(PlacementKind.Index, p.Kind);
        Assert.Equal(4, p.Index);
        Assert.False(p.IsAuto);
        Assert.Equal("index 4", p.ToString());
    }

    [Fact]
    public void Grid_SetsCellAndRotation()
    {
        var p = Placement.Grid(2, 3);
        Assert.Equal(PlacementKind.Grid, p.Kind);
        Assert.Equal((2, 3, false), (p.X, p.Y, p.Rotated));
        Assert.True(Placement.Grid(0, 0, true).Rotated);
        Assert.Equal("grid 2,3", p.ToString());
        Assert.Equal("grid 2,3 rotated", Placement.Grid(2, 3, true).ToString());
    }

    [Fact]
    public void Slot_SetsSlotId()
    {
        var p = Placement.Slot("weapon");
        Assert.Equal(PlacementKind.Slot, p.Kind);
        Assert.Equal("weapon", p.SlotId);
        Assert.Equal("slot weapon", p.ToString());
    }

    [Fact]
    public void Equality_IsStructural()
    {
        Assert.Equal(Placement.Grid(1, 2, true), Placement.Grid(1, 2, true));
        Assert.NotEqual(Placement.Grid(1, 2, true), Placement.Grid(1, 2, false));
        Assert.NotEqual(Placement.AtIndex(1), Placement.AtIndex(2));
        Assert.Equal(Placement.Slot("a"), Placement.Slot("a"));
        Assert.NotEqual(Placement.Slot("a"), Placement.Slot("b"));
    }

    [Fact]
    public void Snapshot_RoundTripsEveryKind()
    {
        foreach (var p in new[] { Placement.Auto, Placement.AtIndex(3), Placement.Grid(2, 1, true), Placement.Grid(0, 0), Placement.Slot("ring1") })
            Assert.Equal(p, PlacementSnapshot.From(p).ToPlacement());
    }
}

public class InventoryResultTests
{
    [Fact]
    public void Success_HasNoErrorAndNoChangesByDefault()
    {
        var r = InventoryResult.Success(moved: 2, remaining: 1, instanceId: "x");
        Assert.True(r.Ok);
        Assert.Equal(InventoryError.None, r.Error);
        Assert.Empty(r.Changes);
        Assert.Equal((2, 1, "x"), (r.Moved, r.Remaining, r.InstanceId));
        Assert.Contains("ok", r.ToString());
    }

    [Fact]
    public void Fail_CarriesErrorAndDetail()
    {
        var r = InventoryResult.Fail(InventoryError.Overweight, "heavy");
        Assert.False(r.Ok);
        Assert.Equal(InventoryError.Overweight, r.Error);
        Assert.Equal("heavy", r.Detail);
        Assert.Empty(r.Changes);
        Assert.Equal(0, r.Moved);
        Assert.Null(r.InstanceId);
        Assert.Equal("Overweight: heavy", r.ToString());
    }

    [Fact]
    public void Pass_IsAnOkResult()
    {
        Assert.True(InventoryResult.Pass.Ok);
    }
}
