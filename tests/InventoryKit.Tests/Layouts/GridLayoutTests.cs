namespace InventoryKit.Tests.Layouts;

public class GridLayoutTests
{
    [Theory]
    [InlineData(0, 3)]
    [InlineData(3, 0)]
    [InlineData(-1, 3)]
    public void Constructor_RequiresPositiveSize(int w, int h)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GridLayout(w, h));
    }

    [Fact]
    public void Properties_ReflectConstructor()
    {
        var g = new GridLayout(4, 3, false);
        Assert.Equal((4, 3, false, "grid"), (g.Width, g.Height, g.AllowRotation, g.Type));
        Assert.True(new GridLayout(1, 1).AllowRotation);
    }

    [Fact]
    public void Bounds_ItemMustFitInside()
    {
        var grid = Fx.Grid(4, 3);
        Assert.Equal(InventoryError.NoSpace, grid.Add("buckler", 1, Placement.Grid(3, 2)).Error);
        Assert.Equal(InventoryError.NoSpace, grid.Add("buckler", 1, Placement.Grid(3, 0)).Error);
        Assert.Equal(InventoryError.NoSpace, grid.Add("buckler", 1, Placement.Grid(0, 2)).Error);
        Assert.Equal(InventoryError.NoSpace, grid.Add("buckler", 1, Placement.Grid(-1, 0)).Error);
        Assert.Equal(InventoryError.NoSpace, grid.Add("buckler", 1, Placement.Grid(0, -1)).Error);
        Assert.True(grid.IsEmpty);
        Assert.True(grid.Add("buckler", 1, Placement.Grid(2, 1)).Ok);   // exactly the bottom-right corner
    }

    [Fact]
    public void Overlap_IsRejected_AndNamesTheOccupants()
    {
        var grid = Fx.Grid(4, 3);
        var id = grid.Add("buckler", 1, Placement.Grid(0, 0)).Id();
        Assert.Equal(InventoryError.NoSpace, grid.Add("buckler", 1, Placement.Grid(1, 1)).Error);
        Assert.Equal(InventoryError.NoSpace, grid.Add("ring", 1, Placement.Grid(1, 1)).Error);
        Assert.True(grid.Add("buckler", 1, Placement.Grid(2, 0)).Ok);   // touching edges is fine
        Assert.True(grid.Add("ring", 1, Placement.Grid(0, 2)).Ok);

        var layout = (GridLayout)grid.Layout;
        var r = layout.Resolve(new LayoutRequest(grid.Entries, grid.Catalog, grid.Catalog.Get("ring"), Placement.Grid(1, 1)));
        Assert.False(r.Ok);
        Assert.Equal(new[] { id }, r.Occupants.ToArray());
    }

    [Fact]
    public void Auto_ScansRowsTopDown_ColumnsLeftRight()
    {
        var grid = Fx.Grid(4, 3);
        var leather = grid.Add("leather").Id();   // 2x3
        var s1 = grid.Add("sword").Id();          // 1x3
        var s2 = grid.Add("sword").Id();
        Assert.Equal(Placement.Grid(0, 0), grid.Find(leather)!.Placement);
        Assert.Equal(Placement.Grid(2, 0), grid.Find(s1)!.Placement);
        Assert.Equal(Placement.Grid(3, 0), grid.Find(s2)!.Placement);
        Assert.Equal(InventoryError.NoSpace, grid.Add("sword").Error);
    }

    [Fact]
    public void Auto_FillsRowByRowForSmallItems()
    {
        var grid = Fx.Grid(3, 2);
        var ids = Enumerable.Range(0, 4).Select(_ => grid.Add("ring").Id()).ToList();
        Assert.Equal(Placement.Grid(0, 0), grid.Find(ids[0])!.Placement);
        Assert.Equal(Placement.Grid(1, 0), grid.Find(ids[1])!.Placement);
        Assert.Equal(Placement.Grid(2, 0), grid.Find(ids[2])!.Placement);
        Assert.Equal(Placement.Grid(0, 1), grid.Find(ids[3])!.Placement);
    }

    [Fact]
    public void Auto_FallsBackToRotated_WhenAllowed()
    {
        var grid = Fx.Grid(3, 1, rotation: true);
        var id = grid.Add("sword").Id();   // 1x3 does not fit a 3x1 grid, 3x1 does
        Assert.Equal(Placement.Grid(0, 0, true), grid.Find(id)!.Placement);
    }

    [Fact]
    public void Auto_DoesNotRotate_WhenLayoutForbids()
    {
        var grid = Fx.Grid(3, 1, rotation: false);
        Assert.Equal(InventoryError.NoSpace, grid.Add("sword").Error);
    }

    [Fact]
    public void Auto_DoesNotRotate_WhenItemCannot()
    {
        var grid = new ItemContainer("g", new GridLayout(1, 2, true), Fx.Catalog());
        Assert.Equal(InventoryError.NoSpace, grid.Add("buckler").Error);   // 2x2, not rotatable
        var wide = new ItemContainer("g", new GridLayout(2, 1, true), Fx.Catalog());
        Assert.Equal(InventoryError.NoSpace, wide.Add("leather").Error);   // 2x3 cannot rotate
    }

    [Fact]
    public void ExplicitRotation_RequiresLayoutAndItemSupport()
    {
        var allowed = Fx.Grid(4, 4, true);
        var id = allowed.Add("sword", 1, Placement.Grid(0, 0, true)).Id();     // 3x1
        Assert.True(GridLayout.Footprint(allowed.Catalog.Get("sword"), allowed.Find(id)!.Placement) == new GridSize(3, 1));

        var forbidden = Fx.Grid(4, 4, false);
        Assert.Equal(InventoryError.InvalidArgument, forbidden.Add("sword", 1, Placement.Grid(0, 0, true)).Error);
        Assert.Equal(InventoryError.InvalidArgument, allowed.Add("buckler", 1, Placement.Grid(0, 3, true)).Error);
    }

    [Fact]
    public void RotatedFootprint_UsesSwappedBounds()
    {
        var grid = Fx.Grid(3, 1, true);
        Assert.True(grid.Add("sword", 1, Placement.Grid(0, 0, true)).Ok);
        var tall = Fx.Grid(1, 3, true);
        Assert.Equal(InventoryError.NoSpace, tall.Add("sword", 1, Placement.Grid(0, 0, true)).Error);
    }

    [Fact]
    public void OccupantAt_And_At_FindCoveredCells()
    {
        var grid = Fx.Grid(4, 3);
        var id = grid.Add("leather", 1, Placement.Grid(1, 0)).Id();
        var layout = (GridLayout)grid.Layout;
        Assert.Equal(id, layout.OccupantAt(grid.Entries, grid.Catalog, 2, 2));
        Assert.Null(layout.OccupantAt(grid.Entries, grid.Catalog, 0, 0));
        Assert.Null(layout.OccupantAt(grid.Entries, grid.Catalog, 3, 0));
        Assert.Equal(id, grid.At(Placement.Grid(2, 1))!.InstanceId);
        Assert.Null(grid.At(Placement.Grid(0, 2)));
    }

    [Fact]
    public void WrongPlacementKind_IsInvalidArgument()
    {
        Assert.Equal(InventoryError.InvalidArgument, Fx.Grid().Add("ring", 1, Placement.AtIndex(0)).Error);
    }

    [Fact]
    public void Accepts_ChecksBoundsRotationAndKind()
    {
        var g = new GridLayout(4, 3);
        var sword = new ItemDefinition("s") { Size = new GridSize(1, 3), CanRotate = true };
        Assert.True(g.Accepts(sword, Placement.Grid(3, 0)));
        Assert.False(g.Accepts(sword, Placement.Grid(3, 1)));
        Assert.True(g.Accepts(sword, Placement.Grid(0, 0, true)));
        Assert.False(g.Accepts(sword, Placement.Grid(2, 0, true)));
        Assert.False(g.Accepts(new ItemDefinition("n") { Size = new GridSize(1, 3) }, Placement.Grid(0, 0, true)));
        Assert.False(g.Accepts(sword, Placement.AtIndex(0)));
    }

    [Fact]
    public void StackableOnTinyGrid_NeedsOneCellPerStack()
    {
        var grid = Fx.Grid(1, 1);
        var all = grid.Add("potion", 7);
        Assert.Equal(InventoryError.NoSpace, all.Error);
        Assert.True(grid.IsEmpty);
        var partial = InventoryOps.TryAdd(grid, "potion", 7, allowPartial: true);
        Assert.True(partial.Ok);
        Assert.Equal(5, partial.Moved);
        Assert.Equal(2, partial.Remaining);
    }
}
