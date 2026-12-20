using System.Text.Json;

namespace InventoryKit.Tests.Specs;

public class InventorySpecTests
{
    private const string Full = """
        { "containers": [
            { "id": "equipment", "layout": { "type": "slots", "slots": [
                { "id": "weapon", "accept_tags": ["weapon"] },
                { "id": "offhand", "label": "Off hand", "accept_tags": ["offhand"] },
                { "id": "charm", "accept_ids": ["ring"] },
                { "id": "any" } ] } },
            { "id": "backpack", "layout": { "type": "grid", "width": 4, "height": 3, "allow_rotation": false },
              "constraints": [ { "type": "max_weight", "max": 12.5 },
                               { "type": "max_count", "max": 6, "mode": "units" },
                               { "type": "max_with_tag", "tag": "consumable", "max": 10, "mode": "units" } ] },
            { "id": "spells", "layout": { "type": "list", "max_slots": 3 },
              "constraints": [ { "type": "allowed_ids", "ids": ["firebolt", "frost"] },
                               { "type": "tag_filter", "require_any": ["spell"], "require_all": ["a"], "forbid": ["b"] } ] },
            { "id": "loot", "layout": { "type": "list" } } ],
          "constraints": [ { "type": "total_weight", "max": 20, "containers": ["equipment", "backpack"] } ] }
        """;

    [Fact]
    public void Parse_Build_CreatesEveryBuiltInType()
    {
        var inv = InventorySpec.Parse(Full).Build("hero", Fx.Catalog());
        Assert.Equal("hero", inv.Key);
        Assert.Equal(new[] { "equipment", "backpack", "spells", "loot" }, inv.Containers.Select(c => c.Id).ToArray());

        var slots = Assert.IsType<SlotLayout>(inv["equipment"].Layout);
        Assert.Equal(new[] { "weapon", "offhand", "charm", "any" }, slots.Slots.Select(s => s.Id).ToArray());
        Assert.Equal("Off hand", slots.Find("offhand")!.Label);
        Assert.Equal("weapon", slots.Find("weapon")!.Label);
        Assert.Contains("weapon", slots.Find("weapon")!.AcceptTags);
        Assert.Contains("ring", slots.Find("charm")!.AcceptIds);

        var grid = Assert.IsType<GridLayout>(inv["backpack"].Layout);
        Assert.Equal((4, 3, false), (grid.Width, grid.Height, grid.AllowRotation));
        var weight = Assert.IsType<MaxWeightConstraint>(inv["backpack"].Constraints[0]);
        Assert.Equal(12.5, weight.Max);
        var count = Assert.IsType<MaxCountConstraint>(inv["backpack"].Constraints[1]);
        Assert.Equal((6, CountMode.Units), (count.Max, count.Mode));
        var tagMax = Assert.IsType<MaxWithTagConstraint>(inv["backpack"].Constraints[2]);
        Assert.Equal(("consumable", 10, CountMode.Units), (tagMax.Tag, tagMax.Max, tagMax.Mode));

        var list = Assert.IsType<ListLayout>(inv["spells"].Layout);
        Assert.Equal(3, list.MaxSlots);
        var allowed = Assert.IsType<AllowedIdsConstraint>(inv["spells"].Constraints[0]);
        Assert.Equal(new[] { "firebolt", "frost" }, allowed.Ids.OrderBy(x => x).ToArray());
        var tags = Assert.IsType<TagFilterConstraint>(inv["spells"].Constraints[1]);
        Assert.Equal(new[] { "spell" }, tags.RequireAny.ToArray());
        Assert.Equal(new[] { "a" }, tags.RequireAll.ToArray());
        Assert.Equal(new[] { "b" }, tags.Forbid.ToArray());

        var total = Assert.IsType<TotalWeightConstraint>(Assert.Single(inv.Constraints));
        Assert.Equal(20, total.Max);
        Assert.Equal(new[] { "equipment", "backpack" }, total.ContainerIds.ToArray());
    }

    [Fact]
    public void OmittedLimits_MeanUnlimited()
    {
        var inv = InventorySpec.Parse("""
            { "containers": [ { "id": "loot", "layout": { "type": "list" } },
                              { "id": "g", "layout": { "type": "grid", "width": 2, "height": 2 },
                                "constraints": [ { "type": "tag_filter" } ] } ],
              "constraints": [ { "type": "total_weight", "max": 5 } ] }
            """).Build("x", Fx.Catalog());
        Assert.Null(((ListLayout)inv["loot"].Layout).MaxSlots);
        Assert.Empty(inv["loot"].Constraints);
        Assert.True(((GridLayout)inv["g"].Layout).AllowRotation);
        var tf = Assert.IsType<TagFilterConstraint>(inv["g"].Constraints[0]);
        Assert.Empty(tf.RequireAny);
        Assert.Empty(((TotalWeightConstraint)inv.Constraints[0]).ContainerIds);
        Assert.True(inv["loot"].Add("ghost", 100).Ok);                                    // weightless: only total_weight could stop it
    }

    [Fact]
    public void MaxCountMode_DefaultsToStacks()
    {
        var inv = InventorySpec.Parse("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { "type": "max_count", "max": 2 } ] } ] }""")
            .Build("x", Fx.Catalog());
        Assert.Equal(CountMode.Stacks, ((MaxCountConstraint)inv["a"].Constraints[0]).Mode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "containers": null }""")]
    [InlineData("""{ "containers": [] }""")]
    public void EmptySpecs_BuildEmptyInventories(string json)
    {
        var inv = InventorySpec.Parse(json).Build("x", Fx.Catalog());
        Assert.Empty(inv.Containers);
        Assert.Empty(inv.Constraints);
    }

    [Fact]
    public void Build_CreatesFreshInstancesEveryTime()
    {
        var spec = InventorySpec.Parse(Full);
        var a = spec.Build("a", Fx.Catalog());
        var b = spec.Build("b", Fx.Catalog());
        Assert.NotSame(a["backpack"].Layout, b["backpack"].Layout);
        Assert.NotSame(a["backpack"].Constraints[0], b["backpack"].Constraints[0]);
        Assert.NotSame(a.Constraints[0], b.Constraints[0]);
        a["loot"].Add("brick");
        Assert.True(b["loot"].IsEmpty);
    }

    [Fact]
    public void BuiltInventory_EnforcesItsLimits()
    {
        var inv = InventorySpec.Parse(Full).Build("hero", Fx.Catalog());
        Assert.True(inv["backpack"].Add("leather").Ok);
        Assert.True(inv["backpack"].Add("leather").Ok);                       // 12 of 12.5
        Assert.Equal(InventoryError.NoSpace, inv["backpack"].Add("leather").Error);           // grid full (layout is checked first)
        Assert.True(inv["backpack"].Remove(inv["backpack"].Entries[1].InstanceId).Ok);
        Assert.True(inv["backpack"].Add("axe").Ok);                                        // 6 + 4 = 10 of 12.5
        Assert.Equal(InventoryError.Overweight, inv["backpack"].Add("axe").Error);        // 14 > 12.5, room left in the grid

        Assert.Equal(InventoryError.ConstraintFailed, inv["spells"].Add("mend").Error);
        Assert.Equal(InventoryError.ConstraintFailed, inv["spells"].Add("firebolt").Error);  // allowed id, but tag_filter require_all ["a"]
        Assert.Equal(InventoryError.InvalidArgument, inv["backpack"].Add("sword", 1, Placement.Grid(0, 0, true)).Error);  // rotation off
        Assert.Equal(InventoryError.SlotRejected, inv["equipment"].Add("potion", 1, Placement.Slot("weapon")).Error);  // Auto would use the catch-all "any" slot
        Assert.True(inv["loot"].Add("brick", 10).Ok);                                                                   // loot is outside total_weight
    }

    // ------------------------------------------------------------------ errors

    [Theory]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "wobbly" } } ] }""", "wobbly")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { "type": "bouncy" } ] } ] }""", "bouncy")]
    [InlineData("""{ "constraints": [ { "type": "floaty" } ] }""", "floaty")]
    public void UnknownTypes_AreFormatExceptions_NamingTheType(string json, string name)
    {
        var ex = Assert.Throws<FormatException>(() => InventorySpec.Parse(json));
        Assert.Contains($"'{name}'", ex.Message);
    }

    [Fact]
    public void UnknownLayoutType_AlsoNamesTheContainer()
    {
        var ex = Assert.Throws<FormatException>(() => InventorySpec.Parse("""{ "containers": [ { "id": "pack", "layout": { "type": "wobbly" } } ] }"""));
        Assert.Contains("'pack'", ex.Message);
    }

    [Fact]
    public void DuplicateContainerIds_AreRejected()
    {
        var ex = Assert.Throws<FormatException>(() => InventorySpec.Parse(
            """{ "containers": [ { "id": "a", "layout": { "type": "list" } }, { "id": "a", "layout": { "type": "list" } } ] }"""));
        Assert.Contains("'a'", ex.Message);
        Assert.Contains("Duplicate", ex.Message);
    }

    [Theory]
    [InlineData("""{ "containers": [ { "layout": { "type": "list" } } ] }""", "\"id\"")]
    [InlineData("""{ "containers": [ { "id": "", "layout": { "type": "list" } } ] }""", "\"id\"")]
    [InlineData("""{ "containers": [ { "id": "a" } ] }""", "layout")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { } } ] }""", "\"type\"")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { } ] } ] }""", "\"type\"")]
    [InlineData("""{ "constraints": [ { } ] }""", "\"type\"")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { "type": "max_weight" } ] } ] }""", "'max_weight': missing field 'max'")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "grid", "height": 2 } } ] }""", "'grid': missing field 'width'")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list", "max_slots": "x" } } ] }""", "'list': field 'max_slots' must be an integer")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list", "max_slots": 1.5 } } ] }""", "must be an integer")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "grid", "width": 1, "height": 1, "allow_rotation": "yes" } } ] }""", "must be a boolean")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { "type": "max_count", "max": 1, "mode": "weird" } ] } ] }""", "weird")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { "type": "allowed_ids" } ] } ] }""", "missing field 'ids'")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { "type": "allowed_ids", "ids": [1] } ] } ] }""", "array of strings")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { "type": "max_with_tag", "max": 1 } ] } ] }""", "missing field 'tag'")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "slots" } } ] }""", "'slots'")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "slots", "slots": [ { "label": "x" } ] } } ] }""", "'id'")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": "x" } ] }""", "must be an array")]
    [InlineData("""{ "containers": "x" }""", "must be an array")]
    [InlineData("""{ "constraints": 5 }""", "must be an array")]
    [InlineData("""{ "containers": [ 5 ] }""", "#0")]
    public void BadSpecs_AreFormatExceptions_WithAUsefulMessage(string json, string expected)
    {
        var ex = Assert.Throws<FormatException>(() => InventorySpec.Parse(json));
        Assert.Contains(expected, ex.Message);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("5")]
    [InlineData("")]
    public void MalformedDocuments_AreFormatExceptions(string json)
    {
        Assert.Throws<FormatException>(() => InventorySpec.Parse(json));
    }

    [Fact]
    public void NullJson_IsAnArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => InventorySpec.Parse(null!));
    }

    // The documented contract is "Parse errors throw FormatException naming the type and field".
    // These values are rejected by the layout constructors, which throw other exception types today.
    [Theory]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "slots", "slots": [ { "id": "x" }, { "id": "x" } ] } } ] }""")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "grid", "width": 0, "height": 2 } } ] }""")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "grid", "width": 2, "height": -1 } } ] }""")]
    [InlineData("""{ "containers": [ { "id": "a", "layout": { "type": "list", "max_slots": -1 } } ] }""")]
    public void InvalidLayoutValues_AreFormatExceptions(string json)
    {
        Assert.Throws<FormatException>(() => InventorySpec.Parse(json));
    }

    // ------------------------------------------------------------------ registry

    [Fact]
    public void CustomConstraint_CanBeRegisteredAndUsedFromJson()
    {
        var registry = SpecRegistry.CreateDefault().RegisterConstraint("no_heavy", json => new PredicateConstraint("no_heavy", ctx =>
        {
            var limit = json.TryGetProperty("limit", out var l) ? l.GetDouble() : 5;
            return ctx.Incoming.Any(d => d.Definition.Weight > limit)
                ? InventoryResult.Fail(InventoryError.ConstraintFailed, "Too heavy for one item.")
                : InventoryResult.Pass;
        }));
        var spec = InventorySpec.Parse("""
            { "containers": [ { "id": "pouch", "layout": { "type": "list" }, "constraints": [ { "type": "no_heavy", "limit": 4 } ] },
                              { "id": "crate", "layout": { "type": "list" }, "constraints": [ { "type": "no_heavy" } ] } ] }
            """, registry);
        var inv = spec.Build("x", Fx.Catalog());
        Assert.Equal("no_heavy", inv["pouch"].Constraints[0].Type);
        Assert.Equal(InventoryError.ConstraintFailed, inv["pouch"].Add("brick").Error);      // 5 > 4
        Assert.True(inv["pouch"].Add("sword").Ok);                                           // 3
        Assert.True(inv["crate"].Add("brick").Ok);                                           // 5 <= default 5
        Assert.Equal(InventoryError.ConstraintFailed, inv["crate"].Add("leather").Error);    // 6 > 5
    }

    [Fact]
    public void CustomLayoutAndInventoryConstraint_CanBeRegistered()
    {
        var registry = SpecRegistry.CreateDefault()
            .RegisterLayout("single", _ => new ListLayout(1))
            .RegisterInventoryConstraint("max_items", j => new CountingConstraint(j.GetProperty("max").GetInt32()));
        var inv = InventorySpec.Parse("""
            { "containers": [ { "id": "a", "layout": { "type": "single" } }, { "id": "b", "layout": { "type": "list" } } ],
              "constraints": [ { "type": "max_items", "max": 2 } ] }
            """, registry).Build("x", Fx.Catalog());
        Assert.Equal(1, ((ListLayout)inv["a"].Layout).MaxSlots);
        Assert.True(inv["a"].Add("sword").Ok);
        Assert.Equal(InventoryError.NoSpace, inv["a"].Add("sword").Error);
        Assert.True(inv["b"].Add("sword").Ok);
        Assert.Equal(InventoryError.NoSpace, inv["b"].Add("sword").Error);   // inventory-wide limit of 2 reached
    }

    [Fact]
    public void CustomTypes_AreUnknownWithoutTheRegistry()
    {
        var json = """{ "containers": [ { "id": "a", "layout": { "type": "single" } } ] }""";
        var ex = Assert.Throws<FormatException>(() => InventorySpec.Parse(json));
        Assert.Contains("'single'", ex.Message);
        Assert.NotNull(InventorySpec.Parse(json, SpecRegistry.CreateDefault().RegisterLayout("single", _ => new ListLayout(1))));
    }

    [Fact]
    public void RegisteringABuiltInName_ReplacesIt()
    {
        var registry = SpecRegistry.CreateDefault().RegisterConstraint("max_weight", _ => new PredicateConstraint("custom", _ => InventoryResult.Pass));
        var inv = InventorySpec.Parse("""{ "containers": [ { "id": "a", "layout": { "type": "list" }, "constraints": [ { "type": "max_weight", "max": 1 } ] } ] }""", registry)
            .Build("x", Fx.Catalog());
        Assert.IsType<PredicateConstraint>(inv["a"].Constraints[0]);
        Assert.True(inv["a"].Add("brick").Ok);
    }

    [Fact]
    public void Registry_TryCreate_ReportsUnknownTypes()
    {
        var registry = SpecRegistry.CreateDefault();
        using var doc = JsonDocument.Parse("""{ "type": "nope" }""");
        Assert.False(registry.TryCreateLayout("nope", doc.RootElement, out var l));
        Assert.Null(l);
        Assert.False(registry.TryCreateConstraint("nope", doc.RootElement, out var c));
        Assert.Null(c);
        Assert.False(registry.TryCreateInventoryConstraint("nope", doc.RootElement, out var i));
        Assert.Null(i);
        using var list = JsonDocument.Parse("""{ "type": "list", "max_slots": 4 }""");
        Assert.True(registry.TryCreateLayout("list", list.RootElement, out var layout));
        Assert.Equal(4, ((ListLayout)layout!).MaxSlots);
    }

    [Fact]
    public void EmptyRegistry_KnowsNothing()
    {
        var ex = Assert.Throws<FormatException>(() => InventorySpec.Parse(
            """{ "containers": [ { "id": "a", "layout": { "type": "list" } } ] }""", new SpecRegistry()));
        Assert.Contains("'list'", ex.Message);
    }

    // ------------------------------------------------------------------ code-built specs

    [Fact]
    public void CodeBuiltSpec_Works()
    {
        var spec = new InventorySpec();
        var cs = new ContainerSpec("bag", () => new ListLayout(2));
        cs.Constraints.Add(() => new MaxWeightConstraint(5));
        spec.Containers.Add(cs);
        spec.Constraints.Add(() => new TotalWeightConstraint(100));
        var inv = spec.Build("k", Fx.Catalog());
        Assert.True(inv["bag"].Add("brick").Ok);
        Assert.Equal(InventoryError.Overweight, inv["bag"].Add("brick").Error);
        Assert.Single(inv.Constraints);
        var container = cs.Build(Fx.Catalog());
        Assert.Equal("bag", container.Id);
        Assert.Single(container.Constraints);
    }

    private sealed class CountingConstraint(int max) : IInventoryConstraint
    {
        public string Type => "max_items";
        public InventoryResult Check(InventoryConstraintContext context)
        {
            var current = context.Inventory.Containers.Sum(c => c.Entries.Count);
            var added = context.Changes.Deltas.Count(d => d.NewStack);
            return current + added > max ? InventoryResult.Fail(InventoryError.NoSpace, "Carrying too many things.") : InventoryResult.Pass;
        }
    }
}
