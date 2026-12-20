using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InventoryKit;

/// <summary>Saved form of a <see cref="Placement"/>. Kind is "index", "grid" or "slot".</summary>
public sealed class PlacementSnapshot
{
    public string Kind { get; set; } = "index";
    public int Index { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public bool Rotated { get; set; }
    public string? Slot { get; set; }

    public static PlacementSnapshot From(Placement p) => p.Kind switch
    {
        PlacementKind.Grid => new() { Kind = "grid", X = p.X, Y = p.Y, Rotated = p.Rotated },
        PlacementKind.Slot => new() { Kind = "slot", Slot = p.SlotId },
        PlacementKind.Index => new() { Kind = "index", Index = p.Index },
        _ => new() { Kind = "auto" },
    };

    public Placement ToPlacement() => Kind switch
    {
        "grid" => Placement.Grid(X, Y, Rotated),
        "slot" => Placement.Slot(Slot ?? ""),
        "index" => Placement.AtIndex(Index),
        _ => Placement.Auto,
    };
}

public sealed class EntrySnapshot
{
    public string InstanceId { get; set; } = "";
    public string DefinitionId { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public PlacementSnapshot Placement { get; set; } = new();
    /// <summary>Per-instance data; JSON-safe values (string, long, double, bool).</summary>
    public Dictionary<string, object> Data { get; set; } = new();
}

public sealed class ContainerSnapshot
{
    public string Id { get; set; } = "";
    public List<EntrySnapshot> Entries { get; set; } = new();
}

/// <summary>
/// Plain, versioned save data of an <see cref="Inventory"/>: state only. Definitions, layouts and constraints are
/// rebuilt by the game (or from a <see cref="InventorySpec"/>) before <see cref="Inventory.Restore"/>.
/// </summary>
public sealed class InventorySnapshot
{
    public const int CurrentVersion = 1;
    public int Version { get; set; } = CurrentVersion;
    public string Key { get; set; } = "";
    public List<ContainerSnapshot> Containers { get; set; } = new();
    public Dictionary<string, long> Wallet { get; set; } = new();
    public Dictionary<string, object> Meta { get; set; } = new();
}

/// <summary>Turns snapshots into text and back.</summary>
public interface IInventorySerializer
{
    string Serialize(InventorySnapshot snapshot);
    /// <exception cref="FormatException">Text is not a valid snapshot or has a newer version.</exception>
    InventorySnapshot Deserialize(string text);
}

/// <summary>
/// Where snapshots live. Keys are relative, '/'-separated paths of [A-Za-z0-9_.-] segments (no "..", no leading '/'),
/// e.g. "party/campaign1/hero". Implementations throw <see cref="ArgumentException"/> for invalid keys.
/// </summary>
public interface IInventoryStore
{
    void Save(string key, InventorySnapshot snapshot);
    bool TryLoad(string key, [NotNullWhen(true)] out InventorySnapshot? snapshot);
    bool Delete(string key);
    /// <summary>Keys under <paramref name="prefix"/> ("" = all), sorted ordinally.</summary>
    IReadOnlyList<string> Keys(string prefix = "");
}

/// <summary>Validation shared by stores.</summary>
public static class StoreKeys
{
    public static bool IsValid(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > 200) return false;
        foreach (var seg in key.Split('/'))
        {
            if (seg.Length == 0 || seg == "." || seg == "..") return false;
            foreach (var c in seg)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
                if (!ok) return false;
            }
        }
        return true;
    }
    public static void Require(string key) { if (!IsValid(key)) throw new ArgumentException($"Invalid store key '{key}'.", nameof(key)); }
}

/// <summary>System.Text.Json serializer. Property names are snake_case; Data/Meta values come back as long, double, string or bool.</summary>
public sealed class JsonInventorySerializer(bool indented = true) : IInventorySerializer
{
    private readonly JsonSerializerOptions _options = CreateOptions(indented);

    public bool Indented { get; } = indented;

    private static JsonSerializerOptions CreateOptions(bool indented)
    {
        var o = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = indented,
        };
        o.Converters.Add(new ScalarDictionaryConverter());
        return o;
    }

    public string Serialize(InventorySnapshot snapshot)
    {
        if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
        return JsonSerializer.Serialize(snapshot, _options);
    }

    public InventorySnapshot Deserialize(string text)
    {
        if (text == null) throw new ArgumentNullException(nameof(text));
        InventorySnapshot? snap;
        try { snap = JsonSerializer.Deserialize<InventorySnapshot>(text, _options); }
        catch (JsonException ex) { throw new FormatException("Malformed inventory snapshot: " + ex.Message, ex); }
        if (snap == null) throw new FormatException("Inventory snapshot is empty.");
        if (snap.Version > InventorySnapshot.CurrentVersion)
            throw new FormatException($"Snapshot version {snap.Version} is newer than supported version {InventorySnapshot.CurrentVersion}.");
        snap.Key ??= "";
        snap.Containers ??= new();
        snap.Wallet ??= new();
        snap.Meta ??= new();
        snap.Containers.RemoveAll(c => c == null);
        foreach (var c in snap.Containers)
        {
            c.Id ??= "";
            c.Entries ??= new();
            c.Entries.RemoveAll(e => e == null);
            foreach (var e in c.Entries)
            {
                e.InstanceId ??= "";
                e.DefinitionId ??= "";
                e.Placement ??= new();
                e.Placement.Kind ??= "index";
                e.Data ??= new();
            }
        }
        return snap;
    }

    /// <summary>Reads/writes Dictionary&lt;string, object&gt; with scalar values only (long, double, string, bool).</summary>
    private sealed class ScalarDictionaryConverter : JsonConverter<Dictionary<string, object>>
    {
        public override Dictionary<string, object>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Expected an object.");
            var dict = new Dictionary<string, object>(StringComparer.Ordinal);
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject) return dict;
                var name = reader.GetString() ?? "";
                reader.Read();
                switch (reader.TokenType)
                {
                    case JsonTokenType.String: dict[name] = reader.GetString() ?? ""; break;
                    case JsonTokenType.True: dict[name] = true; break;
                    case JsonTokenType.False: dict[name] = false; break;
                    case JsonTokenType.Number: dict[name] = reader.TryGetInt64(out var l) ? (object)l : reader.GetDouble(); break;
                    case JsonTokenType.Null: break;
                    default: throw new JsonException($"Value of '{name}' must be a string, number or boolean.");
                }
            }
            throw new JsonException("Unexpected end of JSON.");
        }

        public override void Write(Utf8JsonWriter writer, Dictionary<string, object> value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (var kv in value) JsonValues.Write(writer, kv.Key, PropertyBag.Normalize(kv.Value));
            writer.WriteEndObject();
        }
    }
}

/// <summary>
/// Keeps snapshots in memory (tests, sessions, or a cache in front of a remote store). Stores deep copies (as
/// serialized text). <see cref="Keys"/> filters with a plain ordinal StartsWith on the prefix.
/// </summary>
public sealed class MemoryInventoryStore(IInventorySerializer? serializer = null) : IInventoryStore
{
    private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);

    public IInventorySerializer Serializer { get; } = serializer ?? new JsonInventorySerializer(false);

    public void Save(string key, InventorySnapshot snapshot)
    {
        StoreKeys.Require(key);
        _texts[key] = Serializer.Serialize(snapshot);
    }

    public bool TryLoad(string key, [NotNullWhen(true)] out InventorySnapshot? snapshot)
    {
        StoreKeys.Require(key);
        if (_texts.TryGetValue(key, out var text)) { snapshot = Serializer.Deserialize(text); return true; }
        snapshot = null;
        return false;
    }

    public bool Delete(string key)
    {
        StoreKeys.Require(key);
        return _texts.Remove(key);
    }

    public IReadOnlyList<string> Keys(string prefix = "") =>
        _texts.Keys.Where(k => k.StartsWith(prefix ?? "", StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal).ToList();
}

/// <summary>Store helpers that work with any <see cref="IInventoryStore"/>.</summary>
public static class InventoryStoreExtensions
{
    /// <summary>Saves <c>inventory.Snapshot()</c> under <paramref name="key"/> (default: inventory.Key).</summary>
    public static void SaveInventory(this IInventoryStore store, Inventory inventory, string? key = null) =>
        store.Save(key ?? inventory.Key, inventory.Snapshot());
    /// <summary>Restores into an already built inventory. Returns null when nothing is stored.</summary>
    public static RestoreReport? LoadInto(this IInventoryStore store, Inventory inventory, string? key = null) =>
        store.TryLoad(key ?? inventory.Key, out var snapshot) ? inventory.Restore(snapshot) : null;
}
