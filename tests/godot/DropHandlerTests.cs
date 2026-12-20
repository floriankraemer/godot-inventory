using System.Linq;
using System.Threading.Tasks;
using InventoryKit.Godot.Ui;

namespace InventoryKit.GodotTests;

public sealed class DropHandlerTests : GodotTestSuite
{
    public override Task Run(TestContext t)
    {
        t.Case("payload", () =>
        {
            var bag = new ItemContainer("bag", new ListLayout(), GodotFx.Catalog());
            var id = bag.Add("potion", 3).InstanceId!;
            var payload = new DragPayload(bag, id, 2);
            t.Equal(2, payload.Quantity, "quantity");
            t.True(payload.Entry != null && payload.Entry.Quantity == 3, "entry resolves to the live stack");
            bag.Remove(id);
            t.True(payload.Entry == null, "entry is null once the stack is gone");
        });

        t.Case("drop between two containers", () =>
        {
            var cat = GodotFx.Catalog();
            var from = new ItemContainer("from", new ListLayout(), cat);
            var to = new ItemContainer("to", new GridLayout(4, 3), cat);
            var id = from.Add("sword").InstanceId!;
            var payload = new DragPayload(from, id, 1);
            var handler = new DirectDropHandler();

            var can = handler.CanDrop(payload, to, Placement.Grid(2, 0));
            t.True(can.Ok, "CanDrop accepts a free cell");
            t.True(from.Find(id) != null && to.IsEmpty, "CanDrop changes nothing");

            var outside = handler.CanDrop(payload, to, Placement.Grid(3, 2));
            t.Equal(InventoryError.NoSpace, outside.Error, "CanDrop refuses a cell where the item does not fit");

            var drop = handler.Drop(payload, to, Placement.Grid(2, 0));
            t.True(drop.Ok, "Drop succeeds");
            t.True(from.IsEmpty && to.Find(id) != null, "stack moved with its id");
            t.Equal(Placement.Grid(2, 0), to.Find(id)!.Placement, "placement");
        });

        t.Case("drop of part of a stack", () =>
        {
            var cat = GodotFx.Catalog();
            var from = new ItemContainer("from", new ListLayout(), cat);
            var to = new ItemContainer("to", new ListLayout(), cat);
            var id = from.Add("potion", 5).InstanceId!;
            var result = new DirectDropHandler().Drop(new DragPayload(from, id, 2), to, Placement.Auto);
            t.True(result.Ok, "partial drop");
            t.Equal(3, from.Find(id)!.Quantity, "source keeps the rest");
            t.Equal(2, to.CountOf("potion"), "target got two");
        });

        t.Case("refused drop leaves everything alone", () =>
        {
            var cat = GodotFx.Catalog();
            var from = new ItemContainer("from", new ListLayout(), cat);
            var eq = new ItemContainer("eq", new SlotLayout(SlotDefinition.WithTags("weapon", "weapon")), cat);
            var id = from.Add("buckler").InstanceId!;
            var result = new DirectDropHandler().Drop(new DragPayload(from, id, 1), eq, Placement.Slot("weapon"));
            t.Equal(InventoryError.SlotRejected, result.Error, "slot rejects");
            t.True(from.Find(id) != null && eq.IsEmpty, "nothing moved");
        });

        t.Case("shop purchase through a drop", () =>
        {
            var cat = GodotFx.Catalog();
            var hero = GodotFx.Hero(cat, gold: 100);
            var stock = new ItemContainer("stock", new ListLayout(), cat);
            var shop = new Shop("smith", stock);
            var sword = stock.Add("sword").InstanceId!;
            var handler = new DirectDropHandler { Options = new MoveOptions { Wallet = hero.Wallet } };
            var payload = new DragPayload(stock, sword, 1);

            var can = handler.CanDrop(payload, hero["backpack"], Placement.Auto);
            t.True(can.Ok, "CanDrop on an affordable item");
            t.Equal(100L, hero.Wallet.Get("gold"), "CanDrop does not charge");

            var drop = handler.Drop(payload, hero["backpack"], Placement.Auto);
            t.True(drop.Ok, "Drop buys the item");
            t.Equal(60L, hero.Wallet.Get("gold"), "40 gold paid");
            t.True(stock.IsEmpty && hero["backpack"].Find(sword) != null, "the sword changed hands");
            t.True(shop.Wallet == null, "unlimited shop money stays untouched");
        });

        t.Case("shop purchase refused", () =>
        {
            var cat = GodotFx.Catalog();
            var hero = GodotFx.Hero(cat, gold: 10);
            var stock = new ItemContainer("stock", new ListLayout(), cat);
            new Shop("smith", stock);
            var sword = stock.Add("sword").InstanceId!;
            var handler = new DirectDropHandler { Options = new MoveOptions { Wallet = hero.Wallet } };
            var payload = new DragPayload(stock, sword, 1);
            t.Equal(InventoryError.InsufficientFunds, handler.CanDrop(payload, hero["backpack"], Placement.Auto).Error, "CanDrop");
            t.Equal(InventoryError.InsufficientFunds, handler.Drop(payload, hero["backpack"], Placement.Auto).Error, "Drop");
            t.Equal(10L, hero.Wallet.Get("gold"), "gold untouched");
            t.True(stock.Find(sword) != null, "stock untouched");
        });

        t.Case("shop sale through a drop, and a purchase by an owned target without options", () =>
        {
            var cat = GodotFx.Catalog();
            var hero = GodotFx.Hero(cat, gold: 0);
            var stock = new ItemContainer("stock", new ListLayout(), cat);
            new Shop("smith", stock);
            var axe = hero["backpack"].Add("axe").InstanceId!;
            var handler = new DirectDropHandler();
            var sale = handler.Drop(new DragPayload(hero["backpack"], axe, 1), stock, Placement.Auto);
            t.True(sale.Ok, "selling needs no options: the owner wallet is used");
            t.Equal(15L, hero.Wallet.Get("gold"), "floor(30 * 0.5) gold received");
            t.True(stock.Find(axe) != null, "the axe is in stock");
        });

        t.Case("purchase into a container without an owner and without options is vetoed", () =>
        {
            var cat = GodotFx.Catalog();
            var stock = new ItemContainer("stock", new ListLayout(), cat);
            new Shop("smith", stock);
            var loose = new ItemContainer("loose", new ListLayout(), cat);
            var sword = stock.Add("sword").InstanceId!;
            var result = new DirectDropHandler().Drop(new DragPayload(stock, sword, 1), loose, Placement.Auto);
            t.Equal(InventoryError.Vetoed, result.Error, "no wallet means no trade");
        });

        t.Case("router", () =>
        {
            var router = new DropRouter();
            t.True(router.Handler is DirectDropHandler, "default handler moves directly");
            var dropped = 0;
            var rejected = 0;
            router.Dropped += _ => dropped++;
            router.Rejected += _ => rejected++;
            router.RaiseDropped(InventoryResult.Pass);
            router.RaiseRejected(InventoryResult.Fail(InventoryError.NoSpace, "x"));
            router.RaiseRejected(InventoryResult.Fail(InventoryError.NoSpace, "y"));
            t.Equal(1, dropped, "Dropped raised");
            t.Equal(2, rejected, "Rejected raised");

            var custom = new RecordingHandler();
            router.Handler = custom;
            t.True(ReferenceEquals(router.Handler, custom), "handler can be replaced");
        });

        return Task.CompletedTask;
    }

    private sealed class RecordingHandler : IDropHandler
    {
        public InventoryResult CanDrop(DragPayload payload, ItemContainer target, Placement placement) => InventoryResult.Pass;
        public InventoryResult Drop(DragPayload payload, ItemContainer target, Placement placement) => InventoryResult.Pass;
    }
}
