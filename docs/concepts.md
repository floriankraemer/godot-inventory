# Concepts

All samples use `using InventoryKit;` and a catalog loaded like this:

```csharp
ItemCatalog catalog = ItemCatalogJson.Parse("""
{ "items": [
  { "id": "short_sword", "name": "Short sword", "tags": ["gear", "weapon"], "weight": 3, "size": [1, 3], "can_rotate": true, "price": 40 },
  { "id": "potion", "name": "Potion", "tags": ["consumable"], "weight": 0.5, "max_stack": 5, "price": 10 }
] }
""");
```

## Definitions and stacks

An `ItemDefinition` is immutable and shared by every stack of that kind.

| Property | Default | Meaning |
|---|---|---|
| `Id` | required | Stable string id. Saves refer to it. |
| `Name` | `Id` | Display name. |
| `Tags` | none | Used by slot filters and tag constraints. |
| `Weight` | 0 | Weight of one unit. |
| `SlotCost` | 1 | Slots a stack uses in a `ListLayout`. |
| `Size` | 1x1 | Footprint in a `GridLayout`. |
| `CanRotate` | false | May be placed turned by 90 degrees. |
| `MaxStack` | 1 | Units per stack. 1 does not stack, 0 is unlimited. |
| `Props` | empty | `PropertyBag` for your own data. |

`PropertyBag` holds strings, longs, doubles and bools. Ints and floats are widened on the way in. Anything else throws, so a bag always survives a JSON round trip.

In item JSON the known keys are `id`, `name`, `tags`, `weight`, `slot_cost`, `size` (`[w, h]` or `{"w":1,"h":2}`), `can_rotate`, `max_stack` and `props`. Any other scalar key lands in `Props`, so `"price": 40` next to `"weight": 3` works. An explicit `props` object wins on conflicts. `ItemCatalogJson.Serialize` writes the same format back, with everything under `props`.

An `ItemStack` is `DefinitionId`, `Quantity`, a stable `InstanceId` and a per-instance `Data` bag (durability, charges). Stacks with instance data are not merged into other stacks. Quantities only change through `InventoryOps`.

To serve definitions from your own database, implement `IItemCatalog` (`TryGet` and `All`).

## Containers and inventories

```csharp
var bag = new ItemContainer("bag", new ListLayout(maxSlots: 10), catalog,
    new IContainerConstraint[] { new MaxWeightConstraint(20) });
```

An `ItemContainer` has `Id`, `Layout`, `Constraints` (a mutable list), `TransferRules`, `Meta`, `Entries`, and helpers: `Find(instanceId)`, `At(placement)`, `CountOf(definitionId)`, `Contains`, `TotalWeight`. `Add` and `Remove` are shortcuts for `InventoryOps.TryAdd` and `TryRemove`.

An `Inventory` is a keyed group of containers plus a `Wallet`, a `Meta` bag and `IInventoryConstraint`s that look at several containers together. Adding a container to an inventory sets its `Owner`, which is how a trade finds the wallet to pay from. Access containers with `inventory["backpack"]` (throws when missing) or `GetContainer` (null when missing).

## Placements and layouts

| Placement | Use |
|---|---|
| `Placement.Auto` (also `default`) | Merge into a stack first, then the first free spot. |
| `Placement.AtIndex(i)` | A position in a list. |
| `Placement.Grid(x, y, rotated)` | Top-left cell in a grid. |
| `Placement.Slot("weapon")` | A named slot. |

A placement of the wrong kind for the layout fails with `InvalidArgument`.

**ListLayout(int? maxSlots = null).** Each stack uses `SlotCost` slots. Null is unlimited. Indices are unique per entry; Auto takes the lowest free one.

**GridLayout(int width, int height, bool allowRotation = true).** A stack covers `Size` cells. An item rotates only when the layout allows it, the definition has `CanRotate` and the placement says so. Auto scans rows top to bottom, columns left to right, unrotated first and then rotated.

**SlotLayout(params SlotDefinition[])**. One stack per slot. A slot accepts by tags (any of), by ids, and by an optional predicate; all given filters must pass. A wrong slot fails with `SlotRejected`, an occupied one with `NoSpace`. Auto picks the first empty slot that accepts the item.

```csharp
var layout = new SlotLayout(
    SlotDefinition.WithTags("weapon", "weapon"),
    SlotDefinition.WithTags("armor", "armor"),
    new SlotDefinition("ring1", "Left ring") { AcceptTags = new HashSet<string> { "ring" } });
```

You can write your own layout by implementing `ILayout` (`Type`, `Resolve`, `Accepts`). Layouts are stateless: the entries are passed in.

## Constraints

A constraint sees a `ConstraintContext`: the container as it is, plus the deltas the operation would apply (`Incoming`, `WeightAfter`, `CountAfter(mode)`, `CountWithTagAfter`). It returns `InventoryResult.Pass` or a failure. Constraints run on every container an operation touches, then the inventory constraints of their owners.

| Constraint | Fails with | JSON type | Fields |
|---|---|---|---|
| `MaxWeightConstraint(max)` | `Overweight` | `max_weight` | `max` |
| `MaxCountConstraint(max, mode)` | `NoSpace` | `max_count` | `max`, `mode` (`stacks` or `units`) |
| `AllowedIdsConstraint(ids)` | `ConstraintFailed` | `allowed_ids` | `ids` |
| `TagFilterConstraint(requireAny, requireAll, forbid)` | `ConstraintFailed` | `tag_filter` | `require_any`, `require_all`, `forbid` |
| `MaxWithTagConstraint(tag, max, mode)` | `ConstraintFailed` | `max_with_tag` | `tag`, `max`, `mode` |
| `PredicateConstraint(type, check)` | whatever you return | custom | |
| `TotalWeightConstraint(max, ids...)` (inventory) | `Overweight` | `total_weight` | `max`, `containers` |

Constraints only object to what a change makes worse. Removing an item from an overweight bag passes. So does swapping a heavy item for a lighter one.

For a one-off rule in code, use `PredicateConstraint`:

```csharp
bag.Constraints.Add(new PredicateConstraint("one_potion_type", ctx =>
    ctx.Incoming.Any(d => d.Definition.HasTag("consumable") && d.Definition.Id != "potion")
        ? InventoryResult.Fail(InventoryError.ConstraintFailed, "Only potions fit here.")
        : InventoryResult.Pass));
```

### Unlimited means null

Every limit is optional:

- `new ListLayout()` has no slot limit; in JSON, leave out `max_slots`.
- `MaxStack = 0` is an unlimited stack size.
- No `MaxWeightConstraint` means no weight limit. There is no "zero means unlimited" for weight: `new MaxWeightConstraint(0)` allows only weightless items.
- A shop wallet of null has unlimited money.
- `GridLayout` is the exception: it needs a size.

## Operations

All in `InventoryOps`; `ItemContainer.Add/Remove` wrap two of them.

| Operation | Notes |
|---|---|
| `TryAdd(container, defId, quantity = 1, placement = default, allowPartial = false, data = null)` | Merges first, then new stacks of at most `MaxStack`. |
| `TryAdd(container, ItemStack, placement, allowPartial)` | Keeps the instance id unless merged. |
| `TryRemove(container, instanceId, quantity = null)` | `Result.Removed` holds the taken stack. |
| `TryRemoveDefinition(container, defId, quantity)` | Across stacks, smallest first. All or nothing. |
| `TryMove(from, instanceId, to, placement, quantity, options)` | Between containers or inside one. Swaps, merges, runs transfer rules. |
| `TrySplit(container, instanceId, quantity, placement)` | New stack in the same container. |
| `TryMerge(from, sourceId, to, targetId)` | As many units as fit. |

`CanAdd`, `CanRemove` and `CanMove` take the same arguments as their `Try*` twins and return the same result without changing anything. The UI uses them to tint drop targets. Split and merge have no `Can*` twin.

**Atomic.** The operation builds a plan, checks the layout, every container constraint, every inventory constraint and every transfer rule, and only then applies it and raises events. A failed result has no changes.

**Swap.** `TryMove` with an explicit placement blocked by exactly one stack swaps them if both directions are legal. Turn that off with `new MoveOptions { AllowSwap = false }`. `AllowMerge` does the same for merging. A swap between two different containers also runs the transfer rules for the reverse move (the occupant going back), and applies both sets if both pass. If either direction wants `CopyInsteadOfMove` or `ConsumeAtTarget`, the swap is refused with `NoSpace` ("Cannot swap here."). A swap inside one container skips the rules.

**Quantity and copies.** The requested quantity of a move may not exceed the source stack (`NotEnoughQuantity`), unless a transfer rule sets `CopyInsteadOfMove` (for example infinite shop stock): then the quantity is only limited to at least 1. Rules run before this check.

**Partial adds.** `allowPartial: true` takes the largest quantity that passes the layout and every container and inventory constraint (a binary search over the quantity), and sets `Remaining` to the rest. If not even one unit fits, the result fails with the error of the one-unit attempt (for example `Overweight`). `CanAdd` gives the same answer without changing anything. Without `allowPartial` an add is all or nothing.

## Results and errors

```csharp
InventoryResult r = bag.Add("potion", 3);
if (!r.Ok) Console.WriteLine($"{r.Error}: {r.Detail}");
```

| Error | Typical cause |
|---|---|
| `NotFound` | Instance id not in the container. |
| `UnknownItem` | Definition id not in the catalog. |
| `NoSpace` | No free slot, cell or index, or a count limit. |
| `Overweight` | A weight constraint. |
| `SlotRejected` | A slot's accept filter. |
| `ConstraintFailed` | Allowed ids, tag rules, custom rules. |
| `NotEnoughQuantity` | Removing or moving more than is there (copies of infinite stock excepted). |
| `InsufficientFunds` | A buyer or a shop cannot pay. |
| `OutOfStock` | Buying more units than a non-infinite shop stack holds (`ShopTransferRule`). |
| `Vetoed` | A transfer rule said no (for example the shop does not buy that). |
| `InvalidArgument` | Quantity below 1, wrong placement kind, bad input. |

`Detail` is an English sentence for logs. Games that localize should map `Error` themselves. On success, `Changes` lists what happened, `Moved` and `Remaining` count units, `InstanceId` is the main stack touched.

## Events

```csharp
hero["backpack"].Changed += (container, changes) =>
{
    foreach (var c in changes)
        Console.WriteLine($"{c.Kind} {c.DefinitionId} {c.Delta:+#;-#} in {c.ContainerId}");
};
hero.Changed += (inventory, changes) => RefreshAllViews();
hero.Wallet.Changed += (currency, balance) => UpdateGold(currency, balance);
```

A change that touches two containers (a move, a swap) raises `Changed` once on each container. Each container also forwards its batch to the owning inventory, so `Inventory.Changed` fires once per touched container. `Restore` raises events too. `InventoryChange` has `Kind`, `ContainerId`, `InstanceId`, `DefinitionId`, `Quantity` (after), `Delta`, `Placement` and, for moves, `FromContainerId` and `FromPlacement`. Events fire after the state is final.

## Trade types

`Wallet` maps currency id to a long balance and never goes negative (`Add`, `TryPay`, `CanPay`, `Get`, `Set`). `IPriceProvider` gives a base price; `PropertyPriceProvider("price")` reads it from the item's props, and a stack's `Data` can override it. `Shop` and `ITransferRule` are covered in [recipes.md](recipes.md#shopkeeper-with-drag-and-drop).
