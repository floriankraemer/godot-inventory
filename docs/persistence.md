# Persistence

## Snapshots hold state only

`inventory.Snapshot()` returns an `InventorySnapshot`:

- `Version` (currently 1) and `Key`
- `Containers`: per container, its `Id` and `Entries` (`InstanceId`, `DefinitionId`, `Quantity`, `Placement`, `Data`)
- `Wallet`: currency id to balance
- `Meta`: your own scalar values

It does not hold definitions, layouts or constraints. Those come from your game: the catalog, code, or an `InventorySpec` from JSON. So loading is always two steps: build the inventory, then restore into it.

```csharp
Inventory hero = spec.Build("hero/arin", catalog);   // structure and limits
RestoreReport report = hero.Restore(snapshot);       // contents
```

This keeps saves small and lets you rebalance without migrating them: raise a weight limit or change an item's price and old saves pick it up.

## Restore report

`Restore` never throws for content problems. It skips what it cannot place and lists it:

```csharp
RestoreReport report = hero.Restore(snapshot);
if (!report.Clean)
    foreach (string problem in report.Problems)
        Console.WriteLine(problem);
// equipment: unknown item 'gone'
// backpack: 'short_sword' does not fit at grid 3,2
// spells: container not found
```

Problems it reports: a container in the save that the inventory lacks, an unknown definition id, a duplicate instance id, an entry that does not fit its layout at the saved placement, invalid per-item data, a negative balance, and a snapshot version newer than `InventorySnapshot.CurrentVersion`.

Restore does not check constraints. A save made when the weight limit was 20 still loads after you lower it to 15; the bag is over its limit until the player takes something out (removing is always allowed). If you want to enforce the new rule, check after loading and decide in game code.

Restore replaces everything: container contents, wallet and meta. Two things to watch for:

- Containers of the inventory that are absent from the snapshot end up empty.
- Instance ids are kept, so UI that tracks stacks by id stays valid.

## Serializer and store

Two interfaces, so the format and the place are independent.

```csharp
public interface IInventorySerializer
{
    string Serialize(InventorySnapshot snapshot);
    InventorySnapshot Deserialize(string text);      // FormatException on bad text or newer version
}

public interface IInventoryStore
{
    void Save(string key, InventorySnapshot snapshot);
    bool TryLoad(string key, [NotNullWhen(true)] out InventorySnapshot? snapshot);
    bool Delete(string key);
    IReadOnlyList<string> Keys(string prefix = "");  // sorted ordinally
}
```

`JsonInventorySerializer(bool indented = true)` writes snake_case JSON. Values in `Data` and `Meta` come back as `long`, `double`, `string` or `bool`.

Keys are relative paths separated by `/`. Each segment may use `A-Z a-z 0-9 _ . -`. No empty segments, no `.` or `..`, at most 200 characters. `StoreKeys.IsValid(key)` checks and `StoreKeys.Require(key)` throws `ArgumentException`. A key such as `party/campaign1/arin` groups saves, and `Keys("party/campaign1")` lists them.

Two extension methods cover the common case:

```csharp
store.SaveInventory(hero);                     // key = hero.Key
RestoreReport? report = store.LoadInto(hero);  // null when nothing is stored
```

Both take an optional key.

## Included stores

| Store | Where | Namespace / folder |
|---|---|---|
| `MemoryInventoryStore` | In memory. Keeps serialized text, so what you load is a copy. Good for tests and sessions. | Core |
| `FileInventoryStore(rootDirectory, serializer?)` | `<root>/<key>.json` using `System.IO`. Writes to a `.tmp` file and moves it over the target, so a crash leaves the old save. | `Persistence.FileSystem` |
| `GodotFileInventoryStore` | `user://` through Godot's `FileAccess`. | `Godot` |

```csharp
IInventoryStore store = new FileInventoryStore(Path.Combine(saveDir, "inventories"));
store.Save("party/campaign1/arin", hero.Snapshot());
foreach (string key in store.Keys("party/campaign1")) Console.WriteLine(key);
store.Delete("party/campaign1/arin");     // true if it existed
```

`FileInventoryStore.PathFor(key)` shows where a key lands.

## Writing your own store

Implement `IInventoryStore`. Do the key check first, serialize with an `IInventorySerializer`, and move the text. This sample keeps text in a dictionary standing in for a cloud service; replace the dictionary with your client calls.

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using InventoryKit;

public sealed class CloudInventoryStore : IInventoryStore
{
    private readonly IInventorySerializer _serializer = new JsonInventorySerializer(indented: false);
    private readonly Dictionary<string, string> _remote = new();   // stand-in for a cloud client

    public void Save(string key, InventorySnapshot snapshot)
    {
        StoreKeys.Require(key);
        _remote[key] = _serializer.Serialize(snapshot);            // e.g. await client.PutAsync(key, text)
    }

    public bool TryLoad(string key, [NotNullWhen(true)] out InventorySnapshot? snapshot)
    {
        StoreKeys.Require(key);
        if (_remote.TryGetValue(key, out var text))
        {
            snapshot = _serializer.Deserialize(text);
            return true;
        }
        snapshot = null;
        return false;
    }

    public bool Delete(string key)
    {
        StoreKeys.Require(key);
        return _remote.Remove(key);
    }

    public IReadOnlyList<string> Keys(string prefix = "") =>
        _remote.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))
                    .OrderBy(k => k, StringComparer.Ordinal).ToList();
}
```

The interface is synchronous. For a network backend, either block on the call in a worker thread, or keep a local `MemoryInventoryStore` as the live copy and sync it to the cloud in the background. A cache in front of a remote store is a good fit for `MemoryInventoryStore`.

You can also write your own `IInventorySerializer`, for example a binary or encrypted format, and pass it to `MemoryInventoryStore(serializer)` or `FileInventoryStore(root, serializer)`.

## Versioning

`InventorySnapshot.CurrentVersion` is 1. `JsonInventorySerializer.Deserialize` throws `FormatException` for a newer version, and `Inventory.Restore` reports it instead of loading. When the format changes later, older versions will be read and upgraded.

## Save slots and several inventories

One key per inventory is the simplest layout: `slot1/hero/arin`, `slot1/hero/bree`, `slot1/shop/smith`. To delete a slot, loop over `store.Keys("slot1")` and call `Delete`. Store shop stock too if it changes during play. Meta values on the inventory (`hero.Meta.Set("class", "ranger")`) are saved with it.
