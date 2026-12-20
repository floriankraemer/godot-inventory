# Recipes

Every sample assumes `using InventoryKit;` (plus `System`, `System.Collections.Generic`, `System.Linq` where needed) and this catalog:

```csharp
ItemCatalog catalog = ItemCatalogJson.Parse("""
{ "items": [
  { "id": "short_sword", "name": "Short sword", "tags": ["gear", "weapon"], "weight": 3, "size": [1, 3], "can_rotate": true, "price": 40 },
  { "id": "buckler", "name": "Buckler", "tags": ["gear", "offhand"], "weight": 2, "size": [2, 2], "price": 25 },
  { "id": "leather", "name": "Leather armor", "tags": ["gear", "armor"], "weight": 6, "size": [2, 3], "price": 60 },
  { "id": "potion", "name": "Potion", "tags": ["consumable"], "weight": 0.5, "max_stack": 5, "price": 10 },
  { "id": "firebolt", "name": "Firebolt", "tags": ["spell"], "price": 80 },
  { "id": "frost", "name": "Frost", "tags": ["spell"] },
  { "id": "mend", "name": "Mend", "tags": ["spell"] }
] }
""");
```

## Equipment slots

```csharp
var equipment = new ItemContainer("equipment", new SlotLayout(
    SlotDefinition.WithTags("weapon", "weapon"),
    SlotDefinition.WithTags("offhand", "offhand"),
    SlotDefinition.WithTags("armor", "armor")), catalog);

equipment.Add("short_sword");                         // Auto picks the weapon slot
InventoryResult r = equipment.Add("buckler", 1, Placement.Slot("weapon"));
Console.WriteLine(r);                                 // SlotRejected: ...
```

Equipping from a bag is a move. If the slot holds something, `TryMove` swaps it back into the bag when both directions are legal:

```csharp
InventoryResult equip = InventoryOps.TryMove(backpack, swordId, equipment, Placement.Slot("weapon"));
```

Unequipping is a move the other way with `Placement.Auto`. Ask `CanMove` first to grey out the button:

```csharp
InventoryResult can = InventoryOps.CanMove(equipment, swordId, backpack);
unequipButton.Disabled = !can.Ok;                     // e.g. backpack full
```

Compute stats from `equipment.Entries` and the definitions' `Props` (`def.Props.GetLong("strike")`) after each `Changed` event. The kit never applies stats for you.

Two rings and no more: put a `MaxWithTagConstraint("ring", 2)` on a list container, or give a `SlotLayout` two slots that both accept `ring`.

## Spell loadout

A class knows a set of spells and carries a few of them. Model the carried ones as a list container: its slot count is the loadout size and `AllowedIdsConstraint` is the class's set.

```csharp
ItemContainer BuildSpellbook(string heroClass, int loadoutSize, string[] classSpells) =>
    new ItemContainer($"spells_{heroClass}", new ListLayout(loadoutSize), catalog,
        new IContainerConstraint[] { new AllowedIdsConstraint(classSpells) });

var arcanist = BuildSpellbook("arcanist", 3, new[] { "firebolt", "frost", "mend" });
var ranger   = BuildSpellbook("ranger", 2, new[] { "mend" });

arcanist.Add("firebolt");
arcanist.Add("frost");
Console.WriteLine(ranger.Add("firebolt"));            // ConstraintFailed: ...
```

Spells that do not stack and cost one slot each give a hard count limit. If you want a separate "known" collection and a smaller "prepared" one, use two containers: a known list with `AllowedIdsConstraint` and no slot limit, and a prepared list with `ListLayout(3)`. Move between them with `TryMove`; use `Placement.AtIndex(i)` to reorder.

Because the limits are per container instance, different classes are just different specs. In JSON:

```json
{ "containers": [
  { "id": "spells", "layout": { "type": "list", "max_slots": 3 },
    "constraints": [ { "type": "allowed_ids", "ids": ["firebolt", "frost", "mend"] } ] } ] }
```

A class with no spells omits the container or sets `max_slots` to 0.

## Weight-limited bag

```csharp
var bag = new ItemContainer("bag", new ListLayout(), catalog,
    new IContainerConstraint[] { new MaxWeightConstraint(10) });

bag.Add("leather");                                   // 6
InventoryResult r = bag.Add("leather");               // 12 > 10
Console.WriteLine(r);                                 // Overweight: Too heavy: 12 / 10.
```

Weight is `Weight` of one unit times quantity. For a limit across several containers, put a `TotalWeightConstraint` on the inventory. With no container ids it covers all of them:

```csharp
hero.Constraints.Add(new TotalWeightConstraint(18, "equipment", "backpack"));
```

Show a capacity bar with `container.TotalWeight` and your limit. Moving gear from the backpack to the equipment slot does not change the total, so it passes even when the hero is exactly at the limit.

## Grid bag with rotation

```csharp
var grid = new ItemContainer("grid", new GridLayout(4, 3, allowRotation: true), catalog);

grid.Add("leather");                                  // 2x3 at 0,0
grid.Add("short_sword");                              // 1x3: Auto finds 2,0
InventoryResult r = grid.Add("buckler", 1, Placement.Grid(3, 2));    // 2x2 does not fit there
Console.WriteLine(r.Error);                           // NoSpace (outside the grid)

var other = new ItemContainer("other", new GridLayout(4, 3, allowRotation: true), catalog);
other.Add("short_sword", 1, Placement.Grid(0, 0, rotated: true));    // 3x1 at 0,0
Console.WriteLine(grid.Add("short_sword", 1, Placement.Grid(0, 0, rotated: true)).Error);  // NoSpace: occupied
```

A rotated placement needs `AllowRotation` on the layout and `CanRotate` on the definition. Auto tries unrotated first, then rotated, so a long item can still land in a tight bag. Moving a stack within the same container rearranges it: `InventoryOps.TryMove(grid, id, grid, Placement.Grid(2, 1))`. Dropping on a cell covered by exactly one other stack swaps if both fit.

## Stack limits

`MaxStack` on the definition controls the size of one stack; Auto merges first.

```csharp
var pouch = new ItemContainer("pouch", new ListLayout(2), catalog);
InventoryResult r = pouch.Add("potion", 7);           // 5 + 2: two slots
pouch.Add("potion", 3);                               // tops up the 2 to 5, uses the rest
Console.WriteLine(pouch.CountOf("potion"));           // 10
Console.WriteLine(pouch.Add("potion").Error);         // NoSpace
```

To cap total units regardless of stacks, use `new MaxCountConstraint(20, CountMode.Units)`. In `Stacks` mode (the default) it caps the number of stacks. `new MaxWithTagConstraint("consumable", 10, CountMode.Units)` caps one category. Split and merge:

```csharp
InventoryOps.TrySplit(pouch, stackId, 2);             // new stack of 2 in the same container
InventoryOps.TryMerge(pouch, smallId, pouch, bigId);  // as many units as fit
```

A stack with instance data (`Data.Count > 0`) never merges, so a worn potion with a custom label keeps its own slot.

## Shopkeeper with drag and drop

A `Shop` wraps a stock container and installs a transfer rule on it. After that, any `TryMove` out of the stock is a purchase and any move into it is a sale, whether it comes from code or from the drag-and-drop router.

```csharp
var stock = new ItemContainer("smith_stock", new ListLayout(), catalog);
var shop = new Shop("smith", stock)
{
    BuyMultiplier = 1.25,        // player pays ceil(base * 1.25)
    SellMultiplier = 0.4,        // player gets floor(base * 0.4)
    Buys = def => def.HasTag("gear"),   // null buys everything
};
shop.InfiniteStock.Add("potion");       // never runs out
stock.Add("potion");                    // the stack the player sees; it stays (add it once)

var hero = new Inventory("hero", catalog);
hero.AddContainer(new ItemContainer("backpack", new GridLayout(4, 3), catalog));
hero.Wallet.Add("gold", 100);
```

Buy a stack by moving it. The buyer's wallet is the one on the inventory that owns the target container:

```csharp
string swordStockId = stock.Add("short_sword").InstanceId!;

InventoryResult can = InventoryOps.CanMove(stock, swordStockId, hero["backpack"]);
Console.WriteLine(can);        // ok, or InsufficientFunds: Costs 50 gold.

InventoryResult bought = InventoryOps.TryMove(stock, swordStockId, hero["backpack"]);
Console.WriteLine(hero.Wallet.Get("gold"));           // 50
```

Sell by moving into the stock:

```csharp
InventoryResult sold = InventoryOps.TryMove(hero["backpack"], bought.InstanceId!, stock);
// player receives floor(40 * 0.4) = 16 gold
```

`TradeService` has named wrappers: `TryBuy(shop, stockInstanceId, to, quantity, placement, buyer)`, `TrySell(shop, from, instanceId, quantity, seller)` and `CanBuy`/`CanSell`. Pass a `buyer` or `seller` wallet when the target container has no owning inventory (`MoveOptions.Wallet` does the same for `TryMove`). The shop rule uses that wallet first (as buyer when buying, seller when selling) and falls back to the `Owner` inventory's wallet of the other container.

Details:

- **Infinite stock.** A purchase of an infinite item copies it (the stock stays, the buyer gets a stack with a new instance id). The stock still has to hold a stack of that item to show it, but the quantity of a purchase is not limited by that stack: with one potion displayed, buying 5 at once works. For items that are not infinite, buying more than the stack holds fails with `OutOfStock`. Selling an infinite item to the shop pays the player and consumes the item; the shop does not accumulate copies.
- **Finite stock.** Bought items leave the stock. Sold items go into it, as long as the stock container has room, and the shop `Buys` filter allows them.
- **Merchant money.** `shop.Wallet = new Wallet()` limits what the shop can pay; with `null` the shop has unlimited money. Purchases and sales credit and debit it.
- **Prices.** `shop.BuyPrice(def, qty)` and `shop.SellPrice(def, qty)` give the totals for tooltips. `PropertyPriceProvider` reads `price` from the definition props; a stack's own `Data` overrides it. Implement `IPriceProvider` for dynamic prices, and pass it as the third argument of `Shop`.
- **Currency.** `new Shop(id, stock, prices, currency: "gems")` uses another wallet currency. Default is `"gold"`.
- **Failures.** `InsufficientFunds`, `OutOfStock`, `Vetoed` (the shop does not buy that, or no wallet is available), `NoSpace` and `Overweight` come back as normal results. Nothing is paid and nothing moves.

The same mechanism works for your own rules. Implement `ITransferRule`: `Check` runs before anything changes and may veto or set `CopyInsteadOfMove`/`ConsumeAtTarget`; `Apply` runs once after success. Add it to a container's `TransferRules`, or pass it in `MoveOptions.ExtraRules`. A "no selling quest items" rule is five lines.

In Godot, `DropRouter` calls `InventoryOps.TryMove` for a drop, so a drag from the merchant's `SlotListView` onto the hero's `GridView` is a purchase without extra code. See [godot.md](godot.md).

## Picking up items from code

Loot rarely fits perfectly. `allowPartial: true` adds what fits and tells you what is left:

```csharp
InventoryResult r = InventoryOps.TryAdd(hero["backpack"], "potion", 14, allowPartial: true);
if (!r.Ok) ShowMessage(r.Detail);                     // nothing fit, or a constraint objected
else if (r.Remaining > 0) DropOnGround("potion", r.Remaining);
Console.WriteLine($"{r.Moved} taken, {r.Remaining} left");
```

With `allowPartial: true`, the largest quantity that passes the layout and all container and inventory constraints is added, so 14 potions into a bag that only carries 9 more by weight adds 9 and reports `Remaining` 5. If even one unit is refused, the result fails with that reason (for example `Overweight`). `CanAdd` answers the same question without changing anything. With `allowPartial: false` (the default) the add is all or nothing.

A common loot order is equip first, then backpack:

```csharp
InventoryResult placed = InventoryOps.TryAdd(hero["equipment"], "leather");
if (!placed.Ok) placed = InventoryOps.TryAdd(hero["backpack"], "leather");
if (!placed.Ok) ShowMessage($"Left behind: {placed.Detail}");
```

To attach per-item data, pass a `PropertyBag`: `InventoryOps.TryAdd(c, "short_sword", 1, Placement.Auto, false, new PropertyBag().Set("durability", 40))`.

## Defining inventories in data

Hero bags per class and shop stock are good JSON candidates. See the README section "Inventories in JSON" for the format and `SpecRegistry` for custom types. A full example:

```csharp
InventorySpec spec = InventorySpec.Parse("""
{ "containers": [
    { "id": "equipment", "layout": { "type": "slots", "slots": [
        { "id": "weapon",  "accept_tags": ["weapon"] },
        { "id": "offhand", "accept_tags": ["offhand"] },
        { "id": "armor",   "accept_tags": ["armor"], "label": "Body" } ] } },
    { "id": "backpack", "layout": { "type": "grid", "width": 4, "height": 3, "allow_rotation": true },
      "constraints": [ { "type": "max_weight", "max": 12 },
                       { "type": "max_with_tag", "tag": "consumable", "max": 10, "mode": "units" } ] } ],
  "constraints": [ { "type": "total_weight", "max": 18, "containers": ["equipment", "backpack"] } ] }
""");

Inventory a = spec.Build("hero/a", catalog);          // each Build makes fresh layouts and constraints
Inventory b = spec.Build("hero/b", catalog);
```

Slot entries accept `id`, `label`, `accept_tags` and `accept_ids`. Parse errors throw `FormatException` naming the type and field, for example `'max_weight': missing field 'max'`.
