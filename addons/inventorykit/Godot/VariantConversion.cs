using System.Collections.Generic;
using Godot;
using GodotArray = Godot.Collections.Array;
using GodotDictionary = Godot.Collections.Dictionary;

namespace InventoryKit.Godot;

/// <summary>
/// Converts snapshots and related data to Godot Dictionaries and back, e.g. for ConfigFile, ResourceSaver,
/// network messages or GDScript. long, double, string and bool values keep their type.
/// </summary>
public static class VariantConversion
{
    // ---- snapshots

    public static GodotDictionary ToVariant(InventorySnapshot snapshot)
    {
        var containers = new GodotArray();
        foreach (var c in snapshot.Containers) containers.Add(ToVariant(c));
        return new GodotDictionary
        {
            ["version"] = snapshot.Version,
            ["key"] = snapshot.Key,
            ["containers"] = containers,
            ["wallet"] = WalletToVariant(snapshot.Wallet),
            ["meta"] = ToVariant(snapshot.Meta),
        };
    }

    public static InventorySnapshot SnapshotFromVariant(GodotDictionary dict)
    {
        var snap = new InventorySnapshot
        {
            Version = GetInt(dict, "version", InventorySnapshot.CurrentVersion),
            Key = GetString(dict, "key"),
        };
        if (dict.ContainsKey("containers"))
            foreach (var v in dict["containers"].AsGodotArray()) snap.Containers.Add(ContainerFromVariant(v.AsGodotDictionary()));
        if (dict.ContainsKey("wallet"))
            foreach (var kv in dict["wallet"].AsGodotDictionary()) snap.Wallet[kv.Key.AsString()] = kv.Value.AsInt64();
        if (dict.ContainsKey("meta")) snap.Meta = BagFromVariant(dict["meta"].AsGodotDictionary());
        return snap;
    }

    public static GodotDictionary ToVariant(ContainerSnapshot container)
    {
        var entries = new GodotArray();
        foreach (var e in container.Entries)
        {
            entries.Add(new GodotDictionary
            {
                ["instance_id"] = e.InstanceId,
                ["definition_id"] = e.DefinitionId,
                ["quantity"] = e.Quantity,
                ["placement"] = ToVariant(e.Placement.ToPlacement()),
                ["data"] = ToVariant(e.Data),
            });
        }
        return new GodotDictionary { ["id"] = container.Id, ["entries"] = entries };
    }

    public static ContainerSnapshot ContainerFromVariant(GodotDictionary dict)
    {
        var snap = new ContainerSnapshot { Id = GetString(dict, "id") };
        if (dict.ContainsKey("entries"))
        {
            foreach (var v in dict["entries"].AsGodotArray())
            {
                var e = v.AsGodotDictionary();
                snap.Entries.Add(new EntrySnapshot
                {
                    InstanceId = GetString(e, "instance_id"),
                    DefinitionId = GetString(e, "definition_id"),
                    Quantity = GetInt(e, "quantity", 1),
                    Placement = PlacementSnapshot.From(e.ContainsKey("placement") ? PlacementFromVariant(e["placement"].AsGodotDictionary()) : Placement.Auto),
                    Data = e.ContainsKey("data") ? BagFromVariant(e["data"].AsGodotDictionary()) : new Dictionary<string, object>(),
                });
            }
        }
        return snap;
    }

    // ---- property bags

    public static GodotDictionary ToVariant(PropertyBag bag)
    {
        var d = new GodotDictionary();
        foreach (var kv in bag) d[kv.Key] = ScalarToVariant(kv.Value);
        return d;
    }

    public static GodotDictionary ToVariant(IDictionary<string, object> values)
    {
        var d = new GodotDictionary();
        foreach (var kv in values) d[kv.Key] = ScalarToVariant(kv.Value);
        return d;
    }

    public static PropertyBag PropertyBagFromVariant(GodotDictionary dict)
    {
        var bag = new PropertyBag();
        foreach (var kv in BagFromVariant(dict)) bag.Set(kv.Key, kv.Value);
        return bag;
    }

    /// <summary>Plain dictionary of long, double, string and bool values (other variant types are skipped).</summary>
    public static Dictionary<string, object> BagFromVariant(GodotDictionary dict)
    {
        var result = new Dictionary<string, object>();
        foreach (var kv in dict)
        {
            var value = kv.Value;
            switch (value.VariantType)
            {
                case Variant.Type.Int: result[kv.Key.AsString()] = value.AsInt64(); break;
                case Variant.Type.Float: result[kv.Key.AsString()] = value.AsDouble(); break;
                case Variant.Type.Bool: result[kv.Key.AsString()] = value.AsBool(); break;
                case Variant.Type.String:
                case Variant.Type.StringName: result[kv.Key.AsString()] = value.AsString(); break;
            }
        }
        return result;
    }

    // ---- placement

    public static GodotDictionary ToVariant(Placement placement) => placement.Kind switch
    {
        PlacementKind.Grid => new GodotDictionary { ["kind"] = "grid", ["x"] = placement.X, ["y"] = placement.Y, ["rotated"] = placement.Rotated },
        PlacementKind.Slot => new GodotDictionary { ["kind"] = "slot", ["slot"] = placement.SlotId ?? "" },
        PlacementKind.Index => new GodotDictionary { ["kind"] = "index", ["index"] = placement.Index },
        _ => new GodotDictionary { ["kind"] = "auto" },
    };

    public static Placement PlacementFromVariant(GodotDictionary dict) => GetString(dict, "kind") switch
    {
        "grid" => Placement.Grid(GetInt(dict, "x", 0), GetInt(dict, "y", 0), dict.ContainsKey("rotated") && dict["rotated"].AsBool()),
        "slot" => Placement.Slot(GetString(dict, "slot")),
        "index" => Placement.AtIndex(GetInt(dict, "index", 0)),
        _ => Placement.Auto,
    };

    // ---- helpers

    private static GodotDictionary WalletToVariant(Dictionary<string, long> wallet)
    {
        var d = new GodotDictionary();
        foreach (var kv in wallet) d[kv.Key] = kv.Value;
        return d;
    }

    private static Variant ScalarToVariant(object value) => value switch
    {
        long l => l,
        int i => (long)i,
        double d => d,
        float f => (double)f,
        bool b => b,
        string s => s,
        _ => value.ToString() ?? "",
    };

    private static string GetString(GodotDictionary d, string key) => d.ContainsKey(key) ? d[key].AsString() : "";
    private static int GetInt(GodotDictionary d, string key, int fallback) => d.ContainsKey(key) ? d[key].AsInt32() : fallback;
}
