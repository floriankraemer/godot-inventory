using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace InventoryKit;

/// <summary>
/// Reads and writes item definitions as JSON. Does no file IO: hosts read the text and pass it in.
/// <para>Format: either <c>{"items":[...]}</c> or a bare array. Each item:</para>
/// <code>
/// { "id": "short_sword", "name": "Short sword", "tags": ["gear","weapon"], "weight": 2,
///   "slot_cost": 1, "size": [1, 2], "can_rotate": true, "max_stack": 1,
///   "props": { "price": 40 }, "strike": 1 }
/// </code>
/// Known keys: id, name, tags, weight, slot_cost, size ([w,h] or {"w":..,"h":..}), can_rotate, max_stack, props.
/// Every other scalar key of an item is merged into <see cref="ItemDefinition.Props"/> (explicit "props" wins),
/// so game data can stay flat. Integral numbers become long, others double. Nested objects/arrays other than the
/// known keys are ignored.
/// </summary>
public static class ItemCatalogJson
{
    private static readonly HashSet<string> KnownKeys = new(StringComparer.Ordinal)
    {
        "id", "name", "tags", "weight", "slot_cost", "size", "can_rotate", "max_stack", "props",
    };

    /// <summary>Parses definitions and adds them to <paramref name="into"/> (or a new catalog).</summary>
    /// <exception cref="FormatException">Malformed JSON or an item without id; message names the item index.</exception>
    public static ItemCatalog Parse(string json, ItemCatalog? into = null)
    {
        var catalog = into ?? new ItemCatalog();
        catalog.AddRange(ParseDefinitions(json));
        return catalog;
    }

    public static IReadOnlyList<ItemDefinition> ParseDefinitions(string json)
    {
        if (json == null) throw new ArgumentNullException(nameof(json));
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            JsonElement items;
            if (root.ValueKind == JsonValueKind.Array) items = root;
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("items", out items) && items.ValueKind == JsonValueKind.Array) { }
            else throw new FormatException("Item catalog must be an array or an object with an \"items\" array.");

            var list = new List<ItemDefinition>();
            int index = 0;
            foreach (var item in items.EnumerateArray())
            {
                try { list.Add(ParseDefinition(item)); }
                catch (FormatException ex) when (!ex.Message.StartsWith("Item #", StringComparison.Ordinal))
                {
                    throw new FormatException($"Item #{index}: {ex.Message}", ex);
                }
                index++;
            }
            return list;
        }
        catch (JsonException ex)
        {
            throw new FormatException("Malformed item JSON: " + ex.Message, ex);
        }
    }

    public static ItemDefinition ParseDefinition(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) throw new FormatException("item is not an object.");
        if (!item.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(idEl.GetString()))
            throw new FormatException("item has no \"id\".");
        var id = idEl.GetString()!;
        string Ctx(string msg) => $"item '{id}': {msg}";

        var props = new PropertyBag();
        foreach (var p in item.EnumerateObject())
        {
            if (KnownKeys.Contains(p.Name)) continue;
            if (JsonValues.TryScalar(p.Value, out var v)) props.Set(p.Name, v);
        }
        if (item.TryGetProperty("props", out var propsEl) && propsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in propsEl.EnumerateObject())
                if (JsonValues.TryScalar(p.Value, out var v)) props.Set(p.Name, v);
        }

        var tags = new HashSet<string>(StringComparer.Ordinal);
        if (item.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind != JsonValueKind.Null)
        {
            if (tagsEl.ValueKind != JsonValueKind.Array) throw new FormatException(Ctx("\"tags\" must be an array."));
            foreach (var t in tagsEl.EnumerateArray())
            {
                if (t.ValueKind != JsonValueKind.String) throw new FormatException(Ctx("tags must be strings."));
                tags.Add(t.GetString()!);
            }
        }

        double weight = Num(item, "weight", 0, Ctx);
        int slotCost = (int)Num(item, "slot_cost", 1, Ctx);
        int maxStack = (int)Num(item, "max_stack", 1, Ctx);
        bool canRotate = false;
        if (item.TryGetProperty("can_rotate", out var cr) && cr.ValueKind != JsonValueKind.Null)
        {
            if (cr.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new FormatException(Ctx("\"can_rotate\" must be a boolean."));
            canRotate = cr.GetBoolean();
        }

        var size = GridSize.One;
        if (item.TryGetProperty("size", out var sz) && sz.ValueKind != JsonValueKind.Null)
        {
            int w, h;
            if (sz.ValueKind == JsonValueKind.Array && sz.GetArrayLength() == 2
                && sz[0].ValueKind == JsonValueKind.Number && sz[1].ValueKind == JsonValueKind.Number)
            { w = (int)sz[0].GetDouble(); h = (int)sz[1].GetDouble(); }
            else if (sz.ValueKind == JsonValueKind.Object
                && sz.TryGetProperty("w", out var we) && we.ValueKind == JsonValueKind.Number
                && sz.TryGetProperty("h", out var he) && he.ValueKind == JsonValueKind.Number)
            { w = (int)we.GetDouble(); h = (int)he.GetDouble(); }
            else throw new FormatException(Ctx("\"size\" must be [w,h] or {\"w\":..,\"h\":..}."));
            if (w < 1 || h < 1) throw new FormatException(Ctx("\"size\" must be at least 1x1."));
            size = new GridSize(w, h);
        }

        string? name = null;
        if (item.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String) name = nm.GetString();

        return new ItemDefinition(id)
        {
            Name = name ?? id, Tags = tags, Weight = weight, SlotCost = slotCost, Size = size, CanRotate = canRotate, MaxStack = maxStack, Props = props,
        };
    }

    private static double Num(JsonElement item, string key, double fallback, Func<string, string> ctx)
    {
        if (!item.TryGetProperty(key, out var el) || el.ValueKind == JsonValueKind.Null) return fallback;
        if (el.ValueKind != JsonValueKind.Number) throw new FormatException(ctx($"\"{key}\" must be a number."));
        return el.GetDouble();
    }

    /// <summary>Writes <c>{"items":[...]}</c> using the same keys; props are written under "props".</summary>
    public static string Serialize(IEnumerable<ItemDefinition> definitions, bool indented = true)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = indented }))
        {
            w.WriteStartObject();
            w.WriteStartArray("items");
            foreach (var d in definitions)
            {
                w.WriteStartObject();
                w.WriteString("id", d.Id);
                if (d.Name != d.Id) w.WriteString("name", d.Name);
                if (d.Tags.Count > 0)
                {
                    w.WriteStartArray("tags");
                    foreach (var t in d.Tags.OrderBy(t => t, StringComparer.Ordinal)) w.WriteStringValue(t);
                    w.WriteEndArray();
                }
                if (d.Weight != 0) w.WriteNumber("weight", d.Weight);
                if (d.SlotCost != 1) w.WriteNumber("slot_cost", d.SlotCost);
                if (d.Size != GridSize.One)
                {
                    w.WriteStartArray("size");
                    w.WriteNumberValue(d.Size.Width); w.WriteNumberValue(d.Size.Height);
                    w.WriteEndArray();
                }
                if (d.CanRotate) w.WriteBoolean("can_rotate", true);
                if (d.MaxStack != 1) w.WriteNumber("max_stack", d.MaxStack);
                if (d.Props.Count > 0)
                {
                    w.WriteStartObject("props");
                    foreach (var kv in d.Props.OrderBy(k => k.Key, StringComparer.Ordinal)) JsonValues.Write(w, kv.Key, kv.Value);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}

/// <summary>Scalar JSON helpers shared by the Core JSON code.</summary>
internal static class JsonValues
{
    public static bool TryScalar(JsonElement el, out object value)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.String: value = el.GetString() ?? ""; return true;
            case JsonValueKind.True: value = true; return true;
            case JsonValueKind.False: value = false; return true;
            case JsonValueKind.Number:
                // Integral literals become long, anything with a fraction or exponent double (cast first: a bare ternary would make both double).
                value = el.TryGetInt64(out var l) ? (object)l : el.GetDouble();
                return true;
            default: value = ""; return false;
        }
    }

    public static void Write(Utf8JsonWriter w, string name, object value)
    {
        switch (value)
        {
            case string s: w.WriteString(name, s); break;
            case bool b: w.WriteBoolean(name, b); break;
            case long l: w.WriteNumber(name, l); break;
            case double d: w.WritePropertyName(name); WriteDouble(w, d); break;
            default: w.WriteString(name, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""); break;
        }
    }

    /// <summary>Writes a double so it reads back as a double: whole numbers keep a ".0" (3.0, not 3).</summary>
    public static void WriteDouble(Utf8JsonWriter w, double d)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) throw new ArgumentException("JSON cannot hold NaN or infinity.");
        var text = d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        if (text.IndexOfAny(new[] { '.', 'E', 'e' }) < 0) text += ".0";
        w.WriteRawValue(text);
    }
}
