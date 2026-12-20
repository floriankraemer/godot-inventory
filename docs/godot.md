# Godot layer

Everything here lives in `addons/inventorykit/Godot` (namespace `InventoryKit.Godot`) and `Godot/Ui`
(`InventoryKit.Godot.Ui`). The files never import `System.IO`. Rules stay in Core; these classes only read
and write files through Godot, convert data and draw widgets.

## Storage

### GodotFileInventoryStore

An `IInventoryStore` that keeps one JSON file per key under a root directory (default `user://inventory`).
The key `demo/hero` becomes `user://inventory/demo/hero.json`. A save writes `<path>.tmp` and renames it over
the target. `Keys(prefix)` lists keys recursively, sorted. A custom `IInventorySerializer` can be passed to the
constructor.

```csharp
var store = new GodotFileInventoryStore();            // or new GodotFileInventoryStore("user://saves/slot1")
store.SaveInventory(hero, "demo/hero");
var report = store.LoadInto(hero, "demo/hero");        // null when no save exists
```

### GodotItemCatalogLoader

```csharp
var catalog = GodotItemCatalogLoader.LoadFile("res://data/items.json");
GodotItemCatalogLoader.LoadDirectory("res://data/items", ".items.json", catalog);
```

`LoadDirectory` reads matching files in sorted order, not recursively. Later files replace earlier definitions
with the same id. It understands the `.remap` names that exported builds list. On a parse error the file name
is written to Godot's error log and the `FormatException` is rethrown. For exports, add `*.json` to the
non-resource export filter.

### VariantConversion

Static helpers between core data and `Godot.Collections.Dictionary`: `ToVariant(InventorySnapshot)` and
`SnapshotFromVariant`, the same for `ContainerSnapshot`, `PropertyBag` (`ToVariant`, `PropertyBagFromVariant`)
and `Placement` (`{"kind":"grid","x":1,"y":2,"rotated":false}`, `{"kind":"slot","slot":"weapon"}`,
`{"kind":"index","index":0}`, `{"kind":"auto"}`). Integers stay `long`, floats stay `double`.

### InventoryNode

A node that holds an `Inventory` and re-emits its events as signals: `ContentsChanged(containerId)` and
`WalletChanged(currency, amount)`. Set `Inventory` from code; replacing it moves the subscriptions. It
unsubscribes when it leaves the tree.

```csharp
var node = new InventoryNode { Inventory = hero };
AddChild(node);
node.WalletChanged += (currency, amount) => label.Text = $"{amount}";
```

## Widgets

All widgets are plain `Control`s built in code with the default theme.

| Class | Purpose |
|---|---|
| `ItemTile` | One stack: tinted rectangle, icon or label, quantity badge. Starts drags. |
| `GridView` | Shows a `GridLayout`. `CellSize` sets the cell size. Drop target is the cell under the pointer. While dragging, `R` or right click rotates the item if the item and layout allow it. |
| `SlotListView` | Shows a `ListLayout` as rows. Bounded lists show `MaxSlots` rows. Rows are sorted by index (indices may be sparse after removals). A drop on a filled row uses that entry's own placement (so it swaps), on an empty row `Placement.Auto`. |
| `EquipmentView` | Shows a `SlotLayout`, one labeled box per slot (`Columns`, `BoxSize`). A drop on a box means `Placement.Slot(id)`. |
| `CapacityBar` | Weight against `MaxWeightConstraint.Max` (or "unlimited") and used slots against `ListLayout.MaxSlots`. |
| `ItemTooltip` | Static tooltip text builder. |

Views share these properties (from `ContainerView`):

- `Container`: the `ItemContainer` to show. The view follows its `Changed` event and rebuilds (deferred, at most once per frame).
- `Visuals`: an `IItemVisuals`. Default: `DefaultItemVisuals`.
- `Router`: a `DropRouter`. Give every view of one UI the same router.
- `TooltipExtra`: `Func<ItemDefinition, ItemStack, string>?`, an extra tooltip line per tile, for example a price.

While a drag hovers a view, a green or red overlay shows whether the drop would work, and the view's
`TooltipText` holds the refusal reason.

Dragging: the whole stack by default. Hold Shift when starting the drag for half the stack (rounded up),
Ctrl for one unit.

### DropRouter and IDropHandler

`IDropHandler` is the only path from the widgets to inventory state:

```csharp
public interface IDropHandler
{
    InventoryResult CanDrop(DragPayload payload, ItemContainer target, Placement placement);
    InventoryResult Drop(DragPayload payload, ItemContainer target, Placement placement);
}
```

`DirectDropHandler` calls `InventoryOps.CanMove` / `TryMove` with its `Options` (a `MoveOptions`, for example
`new MoveOptions { Wallet = hero.Wallet }` so shop rules know who pays). `DropRouter.Handler` defaults to a
`DirectDropHandler`. The router raises `Dropped(InventoryResult)` after a successful drop and
`Rejected(InventoryResult)` when a drop was refused.

Godot only calls a control's drop callback when the drop is allowed. So a refused drop is reported when the
drag ends while the pointer is over a view whose last check failed; `Rejected` then carries that result.
A drop that passed `CanDrop` but failed in `Drop` also raises `Rejected`.

#### Custom handler

A game with a rules engine that owns the state can turn drops into commands:

```csharp
class CommandDropHandler : IDropHandler
{
    private readonly GameRules _rules;
    public CommandDropHandler(GameRules rules) => _rules = rules;

    public InventoryResult CanDrop(DragPayload p, ItemContainer target, Placement placement) =>
        _rules.Preview(new MoveItemCommand(p.Source.Id, p.InstanceId, target.Id, placement, p.Quantity));

    public InventoryResult Drop(DragPayload p, ItemContainer target, Placement placement) =>
        _rules.Execute(new MoveItemCommand(p.Source.Id, p.InstanceId, target.Id, placement, p.Quantity));
}

router.Handler = new CommandDropHandler(rules);
```

The views never change containers themselves. They redraw when the containers report changes, so the handler
(or the engine behind it) decides what happens. `CanDrop` runs on every pointer move, so keep it cheap
(`InventoryOps.CanMove` style checks without side effects).

### IItemVisuals

```csharp
public interface IItemVisuals
{
    Texture2D? Icon(ItemDefinition definition, ItemStack? stack);
    Color Tint(ItemDefinition definition);
    string Label(ItemDefinition definition, ItemStack? stack);
    string Tooltip(ItemDefinition definition, ItemStack? stack);
}
```

`DefaultItemVisuals` returns no icon, a tint from a hash of the id, the initials of the name as label, and a
tooltip with name, weight and tags. Its methods are virtual, so a game can subclass it and override only
what it needs:

```csharp
class MyVisuals : DefaultItemVisuals
{
    public override Texture2D? Icon(ItemDefinition d, ItemStack? s) => GD.Load<Texture2D>($"res://icons/{d.Id}.png");
    public override string Tooltip(ItemDefinition d, ItemStack? s) => Tr(d.Props.GetString("description"));
}

view.Visuals = new MyVisuals();
```

## Demo

`demo/demo.tscn` (the project's main scene) builds a hero with equipment slots, a 5x4 backpack limited to
20 weight, a three-slot spellbook and 100 gold, plus a merchant with prices in the tooltips. Items come from
`demo/items.json`. Buttons add random loot and save or load through `GodotFileInventoryStore` under the key
`demo/hero`.
