# InventoryKit

InventoryKit is an inventory library for C#. The core has no engine dependency: it models items, stacks, containers, limits, shops and saving, and it is tested with plain xUnit. A set of adapters and UI widgets connects it to Godot 4.8 (.NET). Your game keeps its own item data and rules; the kit only enforces the limits you configure.

## Features

- Three container layouts: ordered list (slot count), grid (item footprints, optional rotation) and named slots (equipment, quick bar).
- Optional limits, any number per container: weight, stack or unit count, allowed item ids, tag filters, "at most N with this tag". Whole-inventory limits such as total carried weight. A limit you leave out does not exist.
- Item stacks with a per-item stack size, merge and split.
- Atomic operations: add, remove, move (with swap), split, merge. A failed call changes nothing. Every `Try*` has a `Can*` twin for UI hints.
- Typed failures (`InventoryError`) with a readable reason.
- Wallets with several currencies, shops with price multipliers, infinite stock and a transfer-rule hook, so drag and drop between a merchant and a hero is a purchase.
- Change events on containers and inventories.
- Inventories defined in JSON, with custom constraint types you register yourself.
- Saving through two small interfaces (`IInventorySerializer`, `IInventoryStore`). Memory, file and Godot `user://` stores are included.
- Godot adapters and drag-and-drop widgets.

## Install

Godot 4.8 (.NET): copy `addons/inventorykit` into your project's `addons` folder and build the C# solution. No plugin needs enabling. The addon has three parts: `Core`, `Persistence.FileSystem` and `Godot`. If your project removes the implicit `System.IO` using, nothing breaks: every file declares its usings explicitly, and only `Persistence.FileSystem` touches `System.IO`.

Other .NET projects: compile `addons/inventorykit/Core/**/*.cs` into your assembly, for example with a linked `Compile Include`. Add `addons/inventorykit/Persistence.FileSystem/**/*.cs` if you want `FileInventoryStore`. Core targets plain `net10.0`, uses `System.Text.Json` only, and has no Godot and no `System.IO` dependency.

```xml
<ItemGroup>
  <Compile Include="path/to/addons/inventorykit/Core/**/*.cs" />
  <Compile Include="path/to/addons/inventorykit/Persistence.FileSystem/**/*.cs" />
</ItemGroup>
```

## Quick start

Catalog from JSON, an inventory built from a spec, add, move, save and load:

```csharp
using System;
using InventoryKit;

const string itemsJson = """
{ "items": [
  { "id": "short_sword", "name": "Short sword", "tags": ["gear", "weapon"], "weight": 3, "size": [1, 3], "can_rotate": true, "price": 40 },
  { "id": "potion", "name": "Potion", "tags": ["consumable"], "weight": 0.5, "max_stack": 5, "price": 10 }
] }
""";

const string heroJson = """
{ "containers": [
    { "id": "equipment", "layout": { "type": "slots", "slots": [
        { "id": "weapon", "accept_tags": ["weapon"] } ] } },
    { "id": "backpack", "layout": { "type": "grid", "width": 4, "height": 3 },
      "constraints": [ { "type": "max_weight", "max": 12 } ] } ] }
""";

ItemCatalog catalog = ItemCatalogJson.Parse(itemsJson);
InventorySpec spec = InventorySpec.Parse(heroJson);
Inventory hero = spec.Build("hero/arin", catalog);
hero.Wallet.Add("gold", 50);

ItemContainer backpack = hero["backpack"];
InventoryResult sword = backpack.Add("short_sword");
backpack.Add("potion", 7);                       // one stack of 5 and one of 2

// Equip the sword. Fails with a reason if the slot rejects it.
InventoryResult equip = InventoryOps.TryMove(backpack, sword.InstanceId!, hero["equipment"], Placement.Slot("weapon"));
Console.WriteLine(equip);                        // ok (moved 1, remaining 0)

// Save and load.
IInventoryStore store = new FileInventoryStore("saves");
store.SaveInventory(hero);

Inventory loaded = spec.Build("hero/arin", catalog);   // rebuild structure first
RestoreReport? report = store.LoadInto(loaded);        // then fill it; null if no save exists
Console.WriteLine(report?.ToString() ?? "no save");    // clean
```

In a Godot game, read the JSON with `GodotItemCatalogLoader` and store with `GodotFileInventoryStore` instead. See [docs/godot.md](docs/godot.md).

## Concepts

Short version. Details and more samples are in [docs/concepts.md](docs/concepts.md).

- **Definitions and stacks.** An `ItemDefinition` describes a kind of item (id, tags, weight, size, max stack, and a `Props` bag for your own data such as price or damage). An `ItemStack` is one or more units of a kind held somewhere, with its own `InstanceId`. Definitions live in an `IItemCatalog`. Saves hold stacks only, never definitions.
- **Containers and inventories.** An `ItemContainer` has an id, an `ILayout`, constraints and entries. An `Inventory` groups containers (equipment, backpack, spellbook) with a `Wallet` and constraints that span containers.
- **Placements.** A `Placement` says where a stack sits: `Placement.Auto`, `AtIndex(i)`, `Grid(x, y, rotated)` or `Slot(id)`. Auto merges into existing stacks first, then takes the first free spot.
- **Layouts.** `ListLayout(maxSlots)` counts slots (an item costs `SlotCost`). `GridLayout(w, h)` places rectangles. `SlotLayout` has named slots with their own accept filters, one stack each.
- **Constraints.** `MaxWeightConstraint`, `MaxCountConstraint`, `AllowedIdsConstraint`, `TagFilterConstraint`, `MaxWithTagConstraint`, `PredicateConstraint`, and `TotalWeightConstraint` on the inventory. A constraint objects only to changes that make things worse, so taking items out of an overloaded bag always works.
- **Unlimited means null.** `new ListLayout()` has no slot limit, `MaxStack = 0` means unlimited stack size, a container without a weight constraint has no weight limit, and a JSON spec simply omits the field.
- **Atomic operations.** Every operation validates first and mutates second. If anything fails, nothing changed. `CanAdd`, `CanMove` and friends run the same checks without changing anything.
- **Results.** `InventoryResult` has `Ok`, `Error` (`NotFound`, `UnknownItem`, `NoSpace`, `Overweight`, `SlotRejected`, `ConstraintFailed`, `NotEnoughQuantity`, `InsufficientFunds`, `OutOfStock`, `Vetoed`, `InvalidArgument`), `Detail`, `Changes`, `Moved`, `Remaining`, `InstanceId` and `Removed`.
- **Events.** `ItemContainer.Changed` and `Inventory.Changed` are plain C# events carrying `InventoryChange` records (`Added`, `Removed`, `Moved`, `QuantityChanged`). `Wallet.Changed` reports balance changes.

## Recipes

Each recipe has a complete sample in [docs/recipes.md](docs/recipes.md).

- **Equipment slots.** A `SlotLayout` with `weapon`, `offhand` and `armor`, each accepting a tag. Moving to an occupied slot swaps.
- **Spell loadout.** A list container with `maxSlots` as the loadout size and `AllowedIdsConstraint` as the class's spell set. Different classes get different specs.
- **Weight-limited bag.** `MaxWeightConstraint`, or `TotalWeightConstraint` across backpack and equipment.
- **Grid bag with rotation.** `GridLayout`, items with `Size` and `CanRotate`.
- **Stack limits.** `MaxStack` on the definition, `MaxCountConstraint` in `Units` mode on the container.
- **Shopkeeper with drag and drop.** A `Shop` installs a transfer rule on its stock container. Any move out of the stock is a purchase, any move in is a sale. Infinite stock and wallets are options.
- **Pickups from code.** `TryAdd(..., allowPartial: true)` takes the largest quantity that passes the layout and all constraints, and reports `Remaining`.

## Persistence

A snapshot holds state only: entries, placements, per-item data, wallet and meta. Definitions, layouts and constraints come from your game or from a spec, and you rebuild the inventory before calling `Restore`. Entries with unknown definitions or no room are skipped and listed in the `RestoreReport`; restoring does not throw for content problems and does not re-check constraints, so a save made under older rules still loads.

`IInventorySerializer` turns a snapshot into text (`JsonInventorySerializer` is included). `IInventoryStore` saves and loads by key. Included stores: `MemoryInventoryStore`, `FileInventoryStore` (System.IO, atomic write through a temp file) and `GodotFileInventoryStore` (`user://`). To save elsewhere, implement the four methods of `IInventoryStore`. See [docs/persistence.md](docs/persistence.md).

## Inventories in JSON

`InventorySpec.Parse` builds hero bags, shop stock and spellbooks from data. Built-in layout types are `list`, `grid` and `slots`; built-in constraints are `max_weight`, `max_count`, `allowed_ids`, `tag_filter`, `max_with_tag` and, on the inventory, `total_weight`. Register your own type with `SpecRegistry`:

```csharp
SpecRegistry registry = SpecRegistry.CreateDefault();
registry.RegisterConstraint("no_heavy", json => new PredicateConstraint("no_heavy", ctx =>
{
    double limit = json.TryGetProperty("limit", out var l) ? l.GetDouble() : 5;
    foreach (var delta in ctx.Incoming)
        if (delta.Definition.Weight > limit)
            return InventoryResult.Fail(InventoryError.ConstraintFailed, $"{delta.Definition.Name} is too heavy.");
    return InventoryResult.Pass;
}));
InventorySpec spec = InventorySpec.Parse(json, registry);
```

Errors in a spec (unknown type, missing field) throw `FormatException` at parse time with the type and field named.

## Godot adapters and UI

The `Godot` folder holds `GodotFileInventoryStore`, `GodotItemCatalogLoader`, `VariantConversion` and the `InventoryNode` wrapper. `Godot/Ui` holds `GridView`, `SlotListView`, `EquipmentView`, `ItemTile`, `CapacityBar` and the drag-and-drop pieces (`DragPayload`, `IDropHandler`, `DirectDropHandler`, `DropRouter`). Your game supplies icons and colors through `IItemVisuals`. The demo scene is `demo/demo.tscn`. See [docs/godot.md](docs/godot.md).

## Using it without Godot

Compile Core into a server, a tool or a test project and use `FileInventoryStore` or your own store. Nothing in Core reads files or references an engine, so it also runs in console apps and unit tests. The xUnit project does exactly that.

## Tests

```
dotnet test tests/InventoryKit.Tests
```

Godot adapters, with the headless runner (build the C# project first):

```
dotnet build InventoryKit.csproj
Godot_v4.8_console --headless --path . res://tests/godot/run_tests.tscn
```

GitHub Actions runs both on every push and pull request (`.github/workflows/ci.yml`).

## License

MIT, Copyright (c) 2026 Florian Krämer, see LICENSE.
