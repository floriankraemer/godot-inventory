using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace InventoryKit;

/// <summary>Builds one container: id, layout and constraints. Create in code or from JSON via <see cref="InventorySpec.Parse"/>.</summary>
public sealed class ContainerSpec
{
    public ContainerSpec(string id, Func<ILayout> layout) { Id = id; Layout = layout; }
    public string Id { get; }
    public Func<ILayout> Layout { get; }
    public List<Func<IContainerConstraint>> Constraints { get; } = new();
    public ItemContainer Build(IItemCatalog catalog)
    {
        var container = new ItemContainer(Id, Layout(), catalog);
        foreach (var make in Constraints) container.Constraints.Add(make());
        return container;
    }
}

/// <summary>
/// Describes a whole inventory, typically loaded from JSON so games can define bags per character class in data:
/// <code>
/// { "containers": [
///     { "id": "equipment", "layout": { "type": "slots", "slots": [ { "id": "weapon", "accept_tags": ["weapon"] } ] } },
///     { "id": "backpack",  "layout": { "type": "grid", "width": 4, "height": 3, "allow_rotation": true },
///       "constraints": [ { "type": "max_weight", "max": 12 } ] },
///     { "id": "spells",    "layout": { "type": "list", "max_slots": 3 },
///       "constraints": [ { "type": "allowed_ids", "ids": ["fire", "ice"] } ] } ],
///   "constraints": [ { "type": "total_weight", "max": 20, "containers": ["equipment", "backpack"] } ] }
/// </code>
/// Missing limits mean unlimited (e.g. list without max_slots).
/// </summary>
public sealed class InventorySpec
{
    public List<ContainerSpec> Containers { get; } = new();
    public List<Func<IInventoryConstraint>> Constraints { get; } = new();

    /// <summary>Creates a fresh inventory with new layout/constraint instances.</summary>
    public Inventory Build(string key, IItemCatalog catalog)
    {
        var inventory = new Inventory(key, catalog);
        foreach (var c in Containers) inventory.AddContainer(c.Build(catalog));
        foreach (var make in Constraints) inventory.Constraints.Add(make());
        return inventory;
    }

    /// <exception cref="FormatException">Malformed JSON, unknown layout/constraint type (message names it), missing ids.</exception>
    public static InventorySpec Parse(string json, SpecRegistry? registry = null)
    {
        if (json == null) throw new ArgumentNullException(nameof(json));
        registry ??= SpecRegistry.CreateDefault();
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new FormatException("Inventory spec must be a JSON object.");
            var spec = new InventorySpec();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            if (root.TryGetProperty("containers", out var containers) && containers.ValueKind != JsonValueKind.Null)
            {
                if (containers.ValueKind != JsonValueKind.Array) throw new FormatException("\"containers\" must be an array.");
                int index = 0;
                foreach (var c in containers.EnumerateArray())
                {
                    if (c.ValueKind != JsonValueKind.Object) throw new FormatException($"Container #{index} is not an object.");
                    if (!c.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(idEl.GetString()))
                        throw new FormatException($"Container #{index} has no \"id\".");
                    var id = idEl.GetString()!;
                    if (!seen.Add(id)) throw new FormatException($"Duplicate container id '{id}'.");
                    if (!c.TryGetProperty("layout", out var layoutEl) || layoutEl.ValueKind != JsonValueKind.Object)
                        throw new FormatException($"Container '{id}' has no \"layout\" object.");
                    var layoutType = TypeOf(layoutEl, $"layout of container '{id}'");
                    var layoutJson = layoutEl.Clone();
                    // Validate now (also proves the type is known) so errors surface at parse time.
                    if (!registry.TryCreateLayout(layoutType, layoutJson, out _))
                        throw new FormatException($"Unknown layout type '{layoutType}' in container '{id}'.");
                    var reg = registry;
                    var cs = new ContainerSpec(id, () => reg.TryCreateLayout(layoutType, layoutJson, out var l)
                        ? l! : throw new FormatException($"Unknown layout type '{layoutType}'."));

                    if (c.TryGetProperty("constraints", out var cons) && cons.ValueKind != JsonValueKind.Null)
                    {
                        if (cons.ValueKind != JsonValueKind.Array) throw new FormatException($"\"constraints\" of container '{id}' must be an array.");
                        foreach (var ce in cons.EnumerateArray())
                        {
                            var type = TypeOf(ce, $"constraint of container '{id}'");
                            var el = ce.Clone();
                            if (!reg.TryCreateConstraint(type, el, out _))
                                throw new FormatException($"Unknown constraint type '{type}' in container '{id}'.");
                            cs.Constraints.Add(() => reg.TryCreateConstraint(type, el, out var k)
                                ? k! : throw new FormatException($"Unknown constraint type '{type}'."));
                        }
                    }
                    spec.Containers.Add(cs);
                    index++;
                }
            }

            if (root.TryGetProperty("constraints", out var invCons) && invCons.ValueKind != JsonValueKind.Null)
            {
                if (invCons.ValueKind != JsonValueKind.Array) throw new FormatException("\"constraints\" must be an array.");
                foreach (var ce in invCons.EnumerateArray())
                {
                    var type = TypeOf(ce, "inventory constraint");
                    var el = ce.Clone();
                    var reg = registry;
                    if (!reg.TryCreateInventoryConstraint(type, el, out _))
                        throw new FormatException($"Unknown inventory constraint type '{type}'.");
                    spec.Constraints.Add(() => reg.TryCreateInventoryConstraint(type, el, out var k)
                        ? k! : throw new FormatException($"Unknown inventory constraint type '{type}'."));
                }
            }
            return spec;
        }
        catch (JsonException ex)
        {
            throw new FormatException("Malformed inventory spec JSON: " + ex.Message, ex);
        }
    }

    private static string TypeOf(JsonElement el, string what)
    {
        if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty("type", out var t) || t.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(t.GetString()))
            throw new FormatException($"The {what} has no \"type\".");
        return t.GetString()!;
    }
}

/// <summary>
/// Maps JSON "type" strings to factories. <see cref="CreateDefault"/> knows layouts list/grid/slots, container
/// constraints max_weight/max_count/allowed_ids/tag_filter/max_with_tag and inventory constraint total_weight.
/// Games register their own types on top. Factories receive the JSON object of the entry.
/// </summary>
public sealed class SpecRegistry
{
    private readonly Dictionary<string, Func<JsonElement, ILayout>> _layouts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<JsonElement, IContainerConstraint>> _constraints = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<JsonElement, IInventoryConstraint>> _inventoryConstraints = new(StringComparer.Ordinal);

    public static SpecRegistry CreateDefault()
    {
        var r = new SpecRegistry();
        r.RegisterLayout("list", j => new ListLayout(OptInt(j, "list", "max_slots")));
        r.RegisterLayout("grid", j => new GridLayout(ReqInt(j, "grid", "width"), ReqInt(j, "grid", "height"), OptBool(j, "grid", "allow_rotation", true)));
        r.RegisterLayout("slots", j =>
        {
            if (!j.TryGetProperty("slots", out var arr) || arr.ValueKind != JsonValueKind.Array)
                throw new FormatException("Layout 'slots': field 'slots' must be an array.");
            var slots = new List<SlotDefinition>();
            foreach (var sj in arr.EnumerateArray())
            {
                if (sj.ValueKind != JsonValueKind.Object || !sj.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(idEl.GetString()))
                    throw new FormatException("Layout 'slots': every slot needs a string field 'id'.");
                slots.Add(new SlotDefinition(idEl.GetString()!, OptString(sj, "slots", "label"))
                {
                    AcceptTags = new HashSet<string>(StrList(sj, "slots", "accept_tags") ?? new List<string>(), StringComparer.Ordinal),
                    AcceptIds = new HashSet<string>(StrList(sj, "slots", "accept_ids") ?? new List<string>(), StringComparer.Ordinal),
                });
            }
            return new SlotLayout(slots);
        });

        r.RegisterConstraint("max_weight", j => new MaxWeightConstraint(ReqDouble(j, "max_weight", "max")));
        r.RegisterConstraint("max_count", j => new MaxCountConstraint(ReqInt(j, "max_count", "max"), Mode(j, "max_count")));
        r.RegisterConstraint("allowed_ids", j => new AllowedIdsConstraint(StrList(j, "allowed_ids", "ids") ?? throw new FormatException("Constraint 'allowed_ids': missing field 'ids'.")));
        r.RegisterConstraint("tag_filter", j => new TagFilterConstraint(StrList(j, "tag_filter", "require_any"), StrList(j, "tag_filter", "require_all"), StrList(j, "tag_filter", "forbid")));
        r.RegisterConstraint("max_with_tag", j => new MaxWithTagConstraint(
            OptString(j, "max_with_tag", "tag") ?? throw new FormatException("Constraint 'max_with_tag': missing field 'tag'."),
            ReqInt(j, "max_with_tag", "max"), Mode(j, "max_with_tag")));
        r.RegisterInventoryConstraint("total_weight", j => new TotalWeightConstraint(
            ReqDouble(j, "total_weight", "max"), (StrList(j, "total_weight", "containers") ?? new List<string>()).ToArray()));
        return r;
    }

    // ---- field helpers (errors name type and field)
    private static bool Field(JsonElement j, string name, out JsonElement value)
    {
        value = default;
        return j.ValueKind == JsonValueKind.Object && j.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;
    }

    private static int ReqInt(JsonElement j, string type, string field)
        => OptInt(j, type, field) ?? throw new FormatException($"'{type}': missing field '{field}'.");

    private static int? OptInt(JsonElement j, string type, string field)
    {
        if (!Field(j, field, out var v)) return null;
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var i)) throw new FormatException($"'{type}': field '{field}' must be an integer.");
        return i;
    }

    private static double ReqDouble(JsonElement j, string type, string field)
    {
        if (!Field(j, field, out var v)) throw new FormatException($"'{type}': missing field '{field}'.");
        if (v.ValueKind != JsonValueKind.Number) throw new FormatException($"'{type}': field '{field}' must be a number.");
        return v.GetDouble();
    }

    private static bool OptBool(JsonElement j, string type, string field, bool fallback)
    {
        if (!Field(j, field, out var v)) return fallback;
        if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new FormatException($"'{type}': field '{field}' must be a boolean.");
        return v.GetBoolean();
    }

    private static string? OptString(JsonElement j, string type, string field)
    {
        if (!Field(j, field, out var v)) return null;
        if (v.ValueKind != JsonValueKind.String) throw new FormatException($"'{type}': field '{field}' must be a string.");
        return v.GetString();
    }

    private static List<string>? StrList(JsonElement j, string type, string field)
    {
        if (!Field(j, field, out var v)) return null;
        if (v.ValueKind != JsonValueKind.Array) throw new FormatException($"'{type}': field '{field}' must be an array of strings.");
        var list = new List<string>();
        foreach (var e in v.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.String) throw new FormatException($"'{type}': field '{field}' must be an array of strings.");
            list.Add(e.GetString()!);
        }
        return list;
    }

    private static CountMode Mode(JsonElement j, string type) => OptString(j, type, "mode") switch
    {
        null or "stacks" => CountMode.Stacks,
        "units" => CountMode.Units,
        var other => throw new FormatException($"'{type}': field 'mode' must be \"stacks\" or \"units\", not '{other}'."),
    };

    public SpecRegistry RegisterLayout(string type, Func<JsonElement, ILayout> factory) { _layouts[type] = factory; return this; }
    public SpecRegistry RegisterConstraint(string type, Func<JsonElement, IContainerConstraint> factory) { _constraints[type] = factory; return this; }
    public SpecRegistry RegisterInventoryConstraint(string type, Func<JsonElement, IInventoryConstraint> factory) { _inventoryConstraints[type] = factory; return this; }

    // Factories validate through constructors that throw ArgumentException; specs promise FormatException.
    private static T Invoke<T>(string type, Func<T> make)
    {
        try { return make(); }
        catch (ArgumentException ex) { throw new FormatException($"'{type}': {ex.Message}", ex); }
    }

    public bool TryCreateLayout(string type, JsonElement json, out ILayout? layout)
    {
        layout = _layouts.TryGetValue(type, out var f) ? Invoke(type, () => f(json)) : null;
        return layout != null;
    }

    public bool TryCreateConstraint(string type, JsonElement json, out IContainerConstraint? constraint)
    {
        constraint = _constraints.TryGetValue(type, out var f) ? Invoke(type, () => f(json)) : null;
        return constraint != null;
    }

    public bool TryCreateInventoryConstraint(string type, JsonElement json, out IInventoryConstraint? constraint)
    {
        constraint = _inventoryConstraints.TryGetValue(type, out var f) ? Invoke(type, () => f(json)) : null;
        return constraint != null;
    }
}
