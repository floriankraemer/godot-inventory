namespace InventoryKit.Tests.Layouts;

public class SlotLayoutTests
{
    [Fact]
    public void DuplicateSlotIds_Throw()
    {
        Assert.Throws<ArgumentException>(() => new SlotLayout(new SlotDefinition("a"), new SlotDefinition("a")));
    }

    [Fact]
    public void SlotDefinition_LabelDefaultsToId()
    {
        Assert.Equal("weapon", new SlotDefinition("weapon").Label);
        Assert.Equal("Main hand", new SlotDefinition("weapon", "Main hand").Label);
    }

    [Fact]
    public void Slot_AcceptsByTags_AnyOf()
    {
        var slot = SlotDefinition.WithTags("s", "weapon", "tool");
        Assert.True(slot.Accepts(new ItemDefinition("a") { Tags = new HashSet<string> { "tool" } }));
        Assert.True(slot.Accepts(new ItemDefinition("a") { Tags = new HashSet<string> { "weapon", "x" } }));
        Assert.False(slot.Accepts(new ItemDefinition("a") { Tags = new HashSet<string> { "armor" } }));
        Assert.False(slot.Accepts(new ItemDefinition("a")));
    }

    [Fact]
    public void Slot_AcceptsByIds()
    {
        var slot = SlotDefinition.WithIds("s", "sword", "axe");
        Assert.True(slot.Accepts(new ItemDefinition("axe")));
        Assert.False(slot.Accepts(new ItemDefinition("bow")));
    }

    [Fact]
    public void Slot_WithoutFilters_AcceptsAnything()
    {
        Assert.True(new SlotDefinition("any").Accepts(new ItemDefinition("whatever")));
    }

    [Fact]
    public void Slot_AcceptsByPredicate_CombinedWithAnd()
    {
        var slot = new SlotDefinition("s")
        {
            AcceptTags = new HashSet<string> { "weapon" },
            Predicate = d => d.Weight < 4,
        };
        Assert.True(slot.Accepts(new ItemDefinition("light") { Tags = new HashSet<string> { "weapon" }, Weight = 3 }));
        Assert.False(slot.Accepts(new ItemDefinition("heavy") { Tags = new HashSet<string> { "weapon" }, Weight = 5 }));
        Assert.False(slot.Accepts(new ItemDefinition("light-armor") { Tags = new HashSet<string> { "armor" }, Weight = 1 }));
    }

    [Fact]
    public void Slot_TagsAndIds_BothMustPass()
    {
        var slot = new SlotDefinition("s")
        {
            AcceptTags = new HashSet<string> { "weapon" },
            AcceptIds = new HashSet<string> { "sword" },
        };
        Assert.True(slot.Accepts(new ItemDefinition("sword") { Tags = new HashSet<string> { "weapon" } }));
        Assert.False(slot.Accepts(new ItemDefinition("axe") { Tags = new HashSet<string> { "weapon" } }));
    }

    [Fact]
    public void Explicit_WrongSlot_IsSlotRejected()
    {
        var eq = Fx.Equip();
        var r = eq.Add("buckler", 1, Placement.Slot("weapon"));
        Assert.Equal(InventoryError.SlotRejected, r.Error);
        Assert.True(eq.IsEmpty);
    }

    [Fact]
    public void Explicit_OccupiedSlot_IsNoSpace_WithOccupant()
    {
        var eq = Fx.Equip();
        var id = eq.Add("sword", 1, Placement.Slot("weapon")).Id();
        var r = eq.Add("axe", 1, Placement.Slot("weapon"));
        Assert.Equal(InventoryError.NoSpace, r.Error);
        var layout = (SlotLayout)eq.Layout;
        var pr = layout.Resolve(new LayoutRequest(eq.Entries, eq.Catalog, eq.Catalog.Get("axe"), Placement.Slot("weapon")));
        Assert.Equal(new[] { id }, pr.Occupants.ToArray());
    }

    [Fact]
    public void Explicit_UnknownSlot_IsInvalidArgument()
    {
        Assert.Equal(InventoryError.InvalidArgument, Fx.Equip().Add("sword", 1, Placement.Slot("tail")).Error);
    }

    [Fact]
    public void WrongPlacementKind_IsInvalidArgument()
    {
        Assert.Equal(InventoryError.InvalidArgument, Fx.Equip().Add("sword", 1, Placement.AtIndex(0)).Error);
        Assert.Equal(InventoryError.InvalidArgument, Fx.Equip().Add("sword", 1, Placement.Grid(0, 0)).Error);
    }

    [Fact]
    public void Auto_PicksFirstEmptyAcceptingSlot()
    {
        var eq = Fx.Equip();
        Assert.Equal(Placement.Slot("weapon"), eq.Find(eq.Add("sword").Id())!.Placement);
        Assert.Equal(Placement.Slot("ring1"), eq.Find(eq.Add("ring").Id())!.Placement);
        Assert.Equal(Placement.Slot("ring2"), eq.Find(eq.Add("ring").Id())!.Placement);
    }

    [Fact]
    public void Auto_AllAcceptingSlotsFull_IsNoSpace()
    {
        var eq = Fx.Equip();
        eq.Add("ring"); eq.Add("ring");
        Assert.Equal(InventoryError.NoSpace, eq.Add("ring").Error);
        eq.Add("sword");
        Assert.Equal(InventoryError.NoSpace, eq.Add("axe").Error);
    }

    [Fact]
    public void Auto_NoSlotAcceptsItem_IsSlotRejected()
    {
        Assert.Equal(InventoryError.SlotRejected, Fx.Equip().Add("potion").Error);
        Assert.Equal(InventoryError.SlotRejected, Fx.Equip().Add("brick").Error);
    }

    [Fact]
    public void StackableItemInSlot_OneStackOnly()
    {
        var layout = new SlotLayout(new SlotDefinition("quick"));
        var quick = new ItemContainer("q", layout, Fx.Catalog());
        var id = quick.Add("potion", 3).Id();
        Assert.Equal(Placement.Slot("quick"), quick.Find(id)!.Placement);
        // Auto merges into the existing stack, an explicit drop onto the occupied slot merges too.
        Assert.Equal(id, quick.Add("potion", 1).InstanceId);
        Assert.Equal(id, quick.Add("potion", 1, Placement.Slot("quick")).InstanceId);
        Assert.Equal(5, quick.Find(id)!.Quantity);
        // Seven potions cannot fit one slot.
        Assert.Equal(InventoryError.NoSpace, new ItemContainer("q", layout, Fx.Catalog()).Add("potion", 7).Error);
    }

    [Fact]
    public void Lookup_Helpers()
    {
        var layout = Fx.EquipLayout();
        Assert.Equal("slots", layout.Type);
        Assert.NotNull(layout.Find("armor"));
        Assert.Null(layout.Find("tail"));
        var ringSlots = layout.SlotsFor(Fx.Catalog().Get("ring")).Select(s => s.Id).ToArray();
        Assert.Equal(new[] { "ring1", "ring2" }, ringSlots);
        Assert.Equal(5, layout.Slots.Count);
    }

    [Fact]
    public void Accepts_ChecksKindSlotAndFilter()
    {
        var layout = Fx.EquipLayout();
        var catalog = Fx.Catalog();
        Assert.True(layout.Accepts(catalog.Get("sword"), Placement.Slot("weapon")));
        Assert.False(layout.Accepts(catalog.Get("sword"), Placement.Slot("armor")));
        Assert.False(layout.Accepts(catalog.Get("sword"), Placement.Slot("nope")));
        Assert.False(layout.Accepts(catalog.Get("sword"), Placement.AtIndex(0)));
    }
}
