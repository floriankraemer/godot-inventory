using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using InventoryKit.Godot.Ui;

namespace InventoryKit.GodotTests;

public sealed class ViewTests : GodotTestSuite
{
    /// <summary>The tiles a view currently shows (its first child is the tile holder).</summary>
    private static List<ItemTile> TilesOf(Control view) => view.GetChild(0).GetChildren().OfType<ItemTile>().ToList();

    private static ItemTile TileFor(Control view, string definitionId) => TilesOf(view).First(tile => tile.Stack!.DefinitionId == definitionId);

    private static bool Near(Vector2 a, Vector2 b) => a.IsEqualApprox(b);

    public override async Task Run(TestContext t)
    {
        await GridViewCases(t);
        await SlotListViewCases(t);
        await EquipmentViewCases(t);
        await CapacityBarCases(t);
        await DropCases(t);
        VisualsCases(t);
    }

    // ------------------------------------------------------------------ GridView

    private static async Task GridViewCases(TestContext t)
    {
        await t.CaseAsync("GridView builds one tile per stack at the right cell", async () =>
        {
            var grid = new ItemContainer("grid", new GridLayout(5, 4), GodotFx.Catalog());
            grid.Add("sword", 1, Placement.Grid(2, 1));
            grid.Add("buckler", 1, Placement.Grid(0, 0));
            var view = new GridView { Container = grid };
            t.Host.AddChild(view);
            await t.Frames(2);

            t.Equal(2, TilesOf(view).Count, "tile count");
            t.True(Near(view.CustomMinimumSize, new Vector2(240, 192)), "minimum size is cells * 48: " + view.CustomMinimumSize);
            var sword = TileFor(view, "sword");
            var swordId = sword.Stack!.InstanceId;
            t.True(Near(sword.Position, new Vector2(96, 48)), "sword position " + sword.Position);
            t.True(Near(sword.Size, new Vector2(48, 144)), "sword footprint 1x3: " + sword.Size);
            var buckler = TileFor(view, "buckler");
            t.True(Near(buckler.Size, new Vector2(96, 96)), "buckler footprint 2x2: " + buckler.Size);

            grid.Add("ring");
            await t.Frames(2);
            t.Equal(3, TilesOf(view).Count, "tile added after a change");
            grid.Remove(swordId);
            await t.Frames(2);
            t.Equal(2, TilesOf(view).Count, "tile removed after a change");
            view.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("GridView shows rotated items and honours CellSize", async () =>
        {
            var grid = new ItemContainer("grid", new GridLayout(5, 4), GodotFx.Catalog());
            grid.Add("sword", 1, Placement.Grid(0, 0, true));
            var view = new GridView { CellSize = 32, Container = grid };
            t.Host.AddChild(view);
            await t.Frames(2);
            var sword = TileFor(view, "sword");
            t.True(Near(sword.Size, new Vector2(96, 32)), "rotated footprint 3x1 at cell size 32: " + sword.Size);
            t.True(Near(view.CustomMinimumSize, new Vector2(160, 128)), "minimum size " + view.CustomMinimumSize);
            view.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("GridView tooltip extra and container swap", async () =>
        {
            var cat = GodotFx.Catalog();
            var first = new ItemContainer("a", new GridLayout(3, 3), cat);
            first.Add("sword");
            var second = new ItemContainer("b", new GridLayout(3, 3), cat);
            second.Add("ring");
            second.Add("potion");
            var view = new GridView { TooltipExtra = (def, stack) => "Price " + def.Props.GetLong("price"), Container = first };
            t.Host.AddChild(view);
            await t.Frames(2);
            var tip = TileFor(view, "sword").TooltipText;
            t.Contains(tip, "Short sword", "tooltip has the name");
            t.Contains(tip, "Price 40", "tooltip has the extra line");

            view.Container = second;
            await t.Frames(2);
            t.Equal(2, TilesOf(view).Count, "tiles of the new container");
            first.Add("axe");
            await t.Frames(2);
            t.Equal(2, TilesOf(view).Count, "old container is no longer observed");

            t.Host.RemoveChild(view);
            second.Add("axe");
            await t.Frames(2);
            t.Equal(2, TilesOf(view).Count, "a view outside the tree does not rebuild");
            t.Host.AddChild(view);
            await t.Frames(2);
            t.Equal(3, TilesOf(view).Count, "re-entering the tree catches up");
            view.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("GridView without a container or with another layout is empty", async () =>
        {
            var view = new GridView();
            t.Host.AddChild(view);
            await t.Frames(2);
            t.Equal(0, TilesOf(view).Count, "no container");
            view.Container = new ItemContainer("bag", new ListLayout(), GodotFx.Catalog());
            await t.Frames(2);
            t.Equal(0, TilesOf(view).Count, "not a grid layout");
            view.QueueFree();
            await t.Frames(1);
        });
    }

    // ------------------------------------------------------------------ SlotListView

    private static async Task SlotListViewCases(TestContext t)
    {
        await t.CaseAsync("SlotListView builds rows and sizes itself", async () =>
        {
            var cat = GodotFx.Catalog();
            var list = new ItemContainer("spells", new ListLayout(3), cat);
            list.Add("sword", 1, Placement.AtIndex(2));
            list.Add("potion", 2, Placement.AtIndex(0));
            var view = new SlotListView { Container = list };
            t.Host.AddChild(view);
            await t.Frames(2);
            t.Equal(2, TilesOf(view).Count, "two rows filled");
            t.True(Near(view.CustomMinimumSize, new Vector2(180, 102)), "three rows of 34: " + view.CustomMinimumSize);
            var first = TilesOf(view)[0];
            t.Equal("potion", first.Stack!.DefinitionId, "rows are sorted by index");
            t.True(Near(first.Position, Vector2.Zero), "first row at the top");
            t.True(Near(TilesOf(view)[1].Position, new Vector2(0, 34)), "second row below");
            t.True(first.ShowName, "rows show the full name");
            view.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("SlotListView with an unlimited list shows one spare row", async () =>
        {
            var list = new ItemContainer("loot", new ListLayout(), GodotFx.Catalog());
            list.Add("sword", 4);
            var view = new SlotListView { Container = list };
            t.Host.AddChild(view);
            await t.Frames(2);
            t.Equal(4, TilesOf(view).Count, "four rows filled");
            t.True(Near(view.CustomMinimumSize, new Vector2(180, 170)), "five rows of 34: " + view.CustomMinimumSize);
            list.Add("axe");
            await t.Frames(2);
            t.Equal(5, TilesOf(view).Count, "a row for the new stack");
            t.True(Near(view.CustomMinimumSize, new Vector2(180, 204)), "six rows of 34: " + view.CustomMinimumSize);
            view.QueueFree();
            await t.Frames(1);
        });
    }

    // ------------------------------------------------------------------ EquipmentView

    private static async Task EquipmentViewCases(TestContext t)
    {
        await t.CaseAsync("EquipmentView puts each item in its slot box", async () =>
        {
            var cat = GodotFx.Catalog();
            var eq = GodotFx.Hero(cat)["equipment"];
            eq.Add("sword");
            eq.Add("buckler");
            var view = new EquipmentView { Container = eq };
            t.Host.AddChild(view);
            await t.Frames(2);
            t.Equal(2, TilesOf(view).Count, "two equipped items");
            t.True(Near(view.CustomMinimumSize, new Vector2(192, 80)), "three boxes in one row: " + view.CustomMinimumSize);
            var swordId = TileFor(view, "sword").Stack!.InstanceId;
            var sword = TileFor(view, "sword");
            t.True(Near(sword.Position, new Vector2(6, 18)), "weapon box " + sword.Position);
            t.True(Near(sword.Size, new Vector2(56, 56)), "box size " + sword.Size);
            var buckler = TileFor(view, "buckler");
            t.True(Near(buckler.Position, new Vector2(68, 18)), "offhand box " + buckler.Position);

            eq.Remove(swordId);
            await t.Frames(2);
            t.Equal(1, TilesOf(view).Count, "unequipping removes the tile");
            view.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("EquipmentView columns wrap the boxes", async () =>
        {
            var eq = GodotFx.Hero()["equipment"];
            var view = new EquipmentView { Columns = 2, Container = eq };
            t.Host.AddChild(view);
            await t.Frames(2);
            t.True(Near(view.CustomMinimumSize, new Vector2(130, 160)), "two columns, two rows: " + view.CustomMinimumSize);
            t.Equal(0, TilesOf(view).Count, "empty slots show no tile");
            view.QueueFree();
            await t.Frames(1);
        });
    }

    // ------------------------------------------------------------------ CapacityBar

    private static async Task CapacityBarCases(TestContext t)
    {
        await t.CaseAsync("CapacityBar shows weight and slots", async () =>
        {
            var list = new ItemContainer("bag", new ListLayout(4), GodotFx.Catalog(), new IContainerConstraint[] { new MaxWeightConstraint(10) });
            list.Add("sword");
            var bar = new CapacityBar { Container = list };
            t.Host.AddChild(bar);
            await t.Frames(2);
            var weightLabel = bar.GetChild<Label>(0);
            var weightBar = bar.GetChild<ProgressBar>(1);
            var slotLabel = bar.GetChild<Label>(2);
            var slotBar = bar.GetChild<ProgressBar>(3);
            t.Equal("Weight 3 / 10", weightLabel.Text, "weight label");
            t.Equal("Slots 1 / 4", slotLabel.Text, "slot label");
            t.True(weightBar.Visible && slotBar.Visible && slotLabel.Visible, "bars are visible");
            t.Equal(10.0, weightBar.MaxValue, "weight bar max");
            t.Equal(3.0, weightBar.Value, "weight bar value");

            list.Add("potion", 2);
            t.Equal("Weight 5 / 10", weightLabel.Text, "weight label follows changes");
            t.Equal("Slots 2 / 4", slotLabel.Text, "slot label follows changes");
            bar.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("CapacityBar without limits", async () =>
        {
            var grid = new ItemContainer("grid", new GridLayout(3, 3), GodotFx.Catalog());
            grid.Add("sword");
            var bar = new CapacityBar { Container = grid };
            t.Host.AddChild(bar);
            await t.Frames(2);
            t.Equal("Weight 3 (unlimited)", bar.GetChild<Label>(0).Text, "unlimited weight label");
            t.False(bar.GetChild<ProgressBar>(1).Visible, "no weight bar");
            t.False(bar.GetChild<Label>(2).Visible, "no slot label for a grid");
            bar.Container = null;
            t.Equal("", bar.GetChild<Label>(0).Text, "cleared container clears the text");
            bar.QueueFree();
            await t.Frames(1);
        });
    }

    // ------------------------------------------------------------------ dropping onto views

    private static async Task DropCases(TestContext t)
    {
        await t.CaseAsync("dropping onto a GridView moves the stack to the cell under the pointer", async () =>
        {
            var cat = GodotFx.Catalog();
            var source = new ItemContainer("src", new ListLayout(), cat);
            var id = source.Add("ring").InstanceId!;
            var target = new ItemContainer("grid", new GridLayout(5, 4), cat);
            var view = new GridView { Container = target };
            t.Host.AddChild(view);
            await t.Frames(2);
            var dropped = 0;
            view.Router.Dropped += _ => dropped++;
            var payload = Variant.From(new DragPayload(source, id, 1));

            t.True(view._CanDropData(new Vector2(130, 60), payload), "can drop on a free cell");
            view._DropData(new Vector2(130, 60), payload);
            t.True(source.IsEmpty, "source emptied");
            t.Equal(Placement.Grid(2, 1), target.Find(id)!.Placement, "cell (2,1) under (130,60)");
            t.Equal(1, dropped, "Dropped raised");
            await t.Frames(2);
            t.Equal(1, TilesOf(view).Count, "the view shows the new tile");
            view.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("a refused drop reports through the router", async () =>
        {
            var cat = GodotFx.Catalog();
            var source = new ItemContainer("src", new ListLayout(), cat);
            var id = source.Add("sword").InstanceId!;
            var target = new ItemContainer("grid", new GridLayout(5, 4), cat, new IContainerConstraint[] { new MaxWeightConstraint(1) });
            var view = new GridView { Container = target };
            t.Host.AddChild(view);
            await t.Frames(2);
            InventoryResult? rejected = null;
            view.Router.Rejected += r => rejected = r;
            var payload = Variant.From(new DragPayload(source, id, 1));

            t.False(view._CanDropData(new Vector2(10, 10), payload), "cannot drop the heavy sword");
            t.True(rejected == null, "asking CanDrop alone does not raise Rejected");
            view._DropData(new Vector2(10, 10), payload);
            t.True(rejected != null && rejected.Error == InventoryError.Overweight, "Rejected carries the reason");
            t.True(source.Find(id) != null && target.IsEmpty, "nothing moved");
            view.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("dropping onto an EquipmentView targets the slot box", async () =>
        {
            var cat = GodotFx.Catalog();
            var hero = GodotFx.Hero(cat);
            var id = hero["backpack"].Add("buckler").InstanceId!;
            var view = new EquipmentView { Container = hero["equipment"] };
            t.Host.AddChild(view);
            await t.Frames(2);
            var payload = Variant.From(new DragPayload(hero["backpack"], id, 1));

            t.False(view._CanDropData(new Vector2(10, 30), payload), "weapon box rejects a buckler");
            t.True(view._CanDropData(new Vector2(72, 30), payload), "offhand box accepts it");
            view._DropData(new Vector2(72, 30), payload);
            t.Equal(Placement.Slot("offhand"), hero["equipment"].Find(id)!.Placement, "equipped into the offhand slot");
            view.QueueFree();
            await t.Frames(1);
        });

        await t.CaseAsync("buying by dropping a shop stack onto the hero's grid", async () =>
        {
            var cat = GodotFx.Catalog();
            var hero = GodotFx.Hero(cat, gold: 100);
            var stock = new ItemContainer("stock", new ListLayout(), cat);
            new Shop("smith", stock);
            var sword = stock.Add("sword").InstanceId!;
            var view = new GridView { Container = hero["backpack"] };
            view.Router.Handler = new DirectDropHandler { Options = new MoveOptions { Wallet = hero.Wallet } };
            t.Host.AddChild(view);
            await t.Frames(2);
            var payload = Variant.From(new DragPayload(stock, sword, 1));
            view._DropData(new Vector2(10, 10), payload);
            t.Equal(60L, hero.Wallet.Get("gold"), "paid 40 gold");
            t.True(hero["backpack"].Find(sword) != null && stock.IsEmpty, "sword bought");
            view.QueueFree();
            await t.Frames(1);
        });
    }

    // ------------------------------------------------------------------ default visuals

    private static void VisualsCases(TestContext t)
    {
        t.Case("DefaultItemVisuals", () =>
        {
            var visuals = new DefaultItemVisuals();
            var cat = GodotFx.Catalog();
            t.Equal("SS", visuals.Label(cat.Get("sword"), null), "two words give initials");
            t.Equal("Po", visuals.Label(cat.Get("potion"), null), "one word gives two letters");
            t.True(visuals.Icon(cat.Get("sword"), null) == null, "no icon by default");
            t.True(visuals.Tint(cat.Get("sword")) == visuals.Tint(cat.Get("sword")), "tint is deterministic");
            var tip = visuals.Tooltip(cat.Get("sword"), null);
            t.Contains(tip, "Short sword", "tooltip name");
            t.Contains(tip, "Weight: 3", "tooltip weight");
            t.Contains(tip, "Tags: gear, weapon", "tooltip tags are sorted");
        });
    }
}
