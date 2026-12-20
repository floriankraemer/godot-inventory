namespace InventoryKit.Tests.Catalog;

public class ItemCatalogJsonTests
{
    [Fact]
    public void Parse_AcceptsObjectRootWithItems()
    {
        var c = ItemCatalogJson.Parse("""{ "items": [ { "id": "a" }, { "id": "b" } ] }""");
        Assert.Equal(2, c.Count);
    }

    [Fact]
    public void Parse_AcceptsBareArrayRoot()
    {
        var c = ItemCatalogJson.Parse("""[ { "id": "a" } ]""");
        Assert.True(c.Contains("a"));
    }

    [Fact]
    public void Parse_AllowsCommentsAndTrailingCommas()
    {
        var c = ItemCatalogJson.Parse("""
            // header
            [ { "id": "a", }, ]
            """);
        Assert.True(c.Contains("a"));
    }

    [Fact]
    public void Parse_AppliesNeutralDefaults()
    {
        var d = ItemCatalogJson.Parse("""[ { "id": "plain" } ]""").Get("plain");
        Assert.Equal("plain", d.Name);
        Assert.Empty(d.Tags);
        Assert.Equal(0, d.Weight);
        Assert.Equal(1, d.SlotCost);
        Assert.Equal(GridSize.One, d.Size);
        Assert.False(d.CanRotate);
        Assert.Equal(1, d.MaxStack);
        Assert.Equal(0, d.Props.Count);
    }

    [Fact]
    public void Parse_ReadsKnownKeys()
    {
        var d = ItemCatalogJson.Parse("""
            [ { "id": "s", "name": "Short sword", "tags": ["gear","weapon"], "weight": 2.5, "slot_cost": 2,
                "size": [1, 3], "can_rotate": true, "max_stack": 4 } ]
            """).Get("s");
        Assert.Equal("Short sword", d.Name);
        Assert.True(d.HasTag("gear") && d.HasTag("weapon"));
        Assert.Equal(2.5, d.Weight);
        Assert.Equal(2, d.SlotCost);
        Assert.Equal(new GridSize(1, 3), d.Size);
        Assert.True(d.CanRotate);
        Assert.Equal(4, d.MaxStack);
        Assert.Equal(0, d.Props.Count);
    }

    [Fact]
    public void Parse_MergesFlatScalarKeysIntoProps()
    {
        var d = ItemCatalogJson.Parse("""
            [ { "id": "s", "price": 40, "ratio": 1.5, "rarity": "rare", "magic": true, "weight": 1 } ]
            """).Get("s");
        Assert.IsType<long>(d.Props.Get("price"));
        Assert.Equal(40L, d.Props.Get("price"));
        Assert.IsType<double>(d.Props.Get("ratio"));
        Assert.Equal("rare", d.Props.GetString("rarity"));
        Assert.True(d.Props.GetBool("magic"));
        Assert.False(d.Props.Contains("weight"));
    }

    [Fact]
    public void Parse_ExplicitPropsWinOverFlatKeys()
    {
        var d = ItemCatalogJson.Parse("""[ { "id": "s", "price": 1, "other": 5, "props": { "price": 2, "extra": "x" } } ]""").Get("s");
        Assert.Equal(2, d.Props.GetInt("price"));
        Assert.Equal(5, d.Props.GetInt("other"));
        Assert.Equal("x", d.Props.GetString("extra"));
    }

    [Fact]
    public void Parse_IgnoresNestedValuesInProps()
    {
        var d = ItemCatalogJson.Parse("""[ { "id": "s", "stats": { "a": 1 }, "list": [1,2], "nothing": null, "props": { "deep": { "x": 1 }, "ok": 1 } } ]""").Get("s");
        Assert.Equal(new[] { "ok" }, d.Props.Keys.ToArray());
    }

    [Fact]
    public void Parse_SizeAcceptsArrayAndObject()
    {
        var c = ItemCatalogJson.Parse("""[ { "id": "a", "size": [2, 3] }, { "id": "b", "size": { "w": 4, "h": 1 } } ]""");
        Assert.Equal(new GridSize(2, 3), c.Get("a").Size);
        Assert.Equal(new GridSize(4, 1), c.Get("b").Size);
    }

    [Theory]
    [InlineData("""[ { "id": "bad", "size": [1] } ]""")]
    [InlineData("""[ { "id": "bad", "size": [1, 2, 3] } ]""")]
    [InlineData("""[ { "id": "bad", "size": "big" } ]""")]
    [InlineData("""[ { "id": "bad", "size": { "w": 1 } } ]""")]
    [InlineData("""[ { "id": "bad", "size": [0, 1] } ]""")]
    [InlineData("""[ { "id": "bad", "size": [1, -2] } ]""")]
    [InlineData("""[ { "id": "bad", "weight": "heavy" } ]""")]
    [InlineData("""[ { "id": "bad", "slot_cost": true } ]""")]
    [InlineData("""[ { "id": "bad", "max_stack": "many" } ]""")]
    [InlineData("""[ { "id": "bad", "can_rotate": 1 } ]""")]
    [InlineData("""[ { "id": "bad", "tags": "gear" } ]""")]
    [InlineData("""[ { "id": "bad", "tags": [1] } ]""")]
    public void Parse_ErrorsNameTheItem(string json)
    {
        var ex = Assert.Throws<FormatException>(() => ItemCatalogJson.Parse(json));
        Assert.Contains("'bad'", ex.Message);
        Assert.Contains("#0", ex.Message);
    }

    [Fact]
    public void Parse_MissingId_NamesTheItemIndex()
    {
        var ex = Assert.Throws<FormatException>(() => ItemCatalogJson.Parse("""[ { "id": "ok" }, { "name": "nameless" } ]"""));
        Assert.Contains("#1", ex.Message);
        Assert.Contains("id", ex.Message);
    }

    [Theory]
    [InlineData("""[ { "id": "" } ]""")]
    [InlineData("""[ { "id": 5 } ]""")]
    [InlineData("""[ 7 ]""")]
    public void Parse_RejectsBadIds(string json)
    {
        Assert.Throws<FormatException>(() => ItemCatalogJson.Parse(json));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "foo": 1 }""")]
    [InlineData("""{ "items": 3 }""")]
    [InlineData("5")]
    [InlineData("")]
    public void Parse_RejectsMalformedOrWrongShape(string json)
    {
        Assert.Throws<FormatException>(() => ItemCatalogJson.Parse(json));
    }

    [Fact]
    public void Parse_NullThrowsArgumentNull()
    {
        Assert.Throws<ArgumentNullException>(() => ItemCatalogJson.Parse(null!));
    }

    [Fact]
    public void Parse_IntoExistingCatalog_AddsAndReplaces()
    {
        var existing = new ItemCatalog().Add(new ItemDefinition("a") { Weight = 1 }).Add(new ItemDefinition("keep"));
        var result = ItemCatalogJson.Parse("""[ { "id": "a", "weight": 9 }, { "id": "b" } ]""", existing);
        Assert.Same(existing, result);
        Assert.Equal(3, existing.Count);
        Assert.Equal(9, existing.Get("a").Weight);
    }

    [Fact]
    public void Parse_IntegralNumbersForCountsAreAccepted()
    {
        var d = ItemCatalogJson.Parse("""[ { "id": "a", "slot_cost": 2.0, "max_stack": 3.0 } ]""").Get("a");
        Assert.Equal(2, d.SlotCost);
        Assert.Equal(3, d.MaxStack);
    }

    [Fact]
    public void ParseDefinitions_PreservesOrder()
    {
        var list = ItemCatalogJson.ParseDefinitions("""[ { "id": "z" }, { "id": "a" }, { "id": "m" } ]""");
        Assert.Equal(new[] { "z", "a", "m" }, list.Select(d => d.Id).ToArray());
    }

    [Fact]
    public void Serialize_ThenParse_RoundTripsEveryField()
    {
        var original = new[]
        {
            new ItemDefinition("sword")
            {
                Name = "Short sword", Tags = new HashSet<string> { "weapon", "gear" }, Weight = 2.5, SlotCost = 2,
                Size = new GridSize(1, 3), CanRotate = true, MaxStack = 3,
                Props = new PropertyBag().Set("price", 40).Set("ratio", 1.5).Set("rarity", "rare").Set("magic", true),
            },
            new ItemDefinition("plain"),
        };
        var json = ItemCatalogJson.Serialize(original);
        var parsed = ItemCatalogJson.ParseDefinitions(json);
        Assert.Equal(2, parsed.Count);
        var s = parsed[0];
        Assert.Equal("sword", s.Id);
        Assert.Equal("Short sword", s.Name);
        Assert.Equal(new[] { "gear", "weapon" }, s.Tags.OrderBy(t => t).ToArray());
        Assert.Equal(2.5, s.Weight);
        Assert.Equal(2, s.SlotCost);
        Assert.Equal(new GridSize(1, 3), s.Size);
        Assert.True(s.CanRotate);
        Assert.Equal(3, s.MaxStack);
        Assert.Equal(40L, s.Props.Get("price"));
        Assert.Equal(1.5, s.Props.Get("ratio"));
        Assert.Equal("rare", s.Props.Get("rarity"));
        Assert.Equal(true, s.Props.Get("magic"));
        Assert.Equal("plain", parsed[1].Name);
        Assert.Equal(GridSize.One, parsed[1].Size);
    }

    [Fact]
    public void Serialize_OmitsDefaults()
    {
        var json = ItemCatalogJson.Serialize(new[] { new ItemDefinition("plain") }, indented: false);
        Assert.Equal("""{"items":[{"id":"plain"}]}""", json);
    }

    [Fact]
    public void Serialize_WritesPropsUnderProps_AndNameOnlyWhenDifferent()
    {
        var json = ItemCatalogJson.Serialize(new[] { new ItemDefinition("a") { Props = new PropertyBag().Set("price", 3) } }, indented: false);
        Assert.Contains("\"props\":{\"price\":3}", json);
        Assert.DoesNotContain("\"name\"", json);
    }

    [Fact]
    public void Serialize_IndentedHasNewlines()
    {
        Assert.Contains("\n", ItemCatalogJson.Serialize(new[] { new ItemDefinition("a") }));
    }

    [Fact]
    public void SerializedCatalog_CanBeParsedIntoACatalog()
    {
        var catalog = Fx.Catalog();
        var again = ItemCatalogJson.Parse(ItemCatalogJson.Serialize(catalog.All));
        Assert.Equal(catalog.Count, again.Count);
        foreach (var d in catalog.All)
        {
            var e = again.Get(d.Id);
            Assert.Equal(d.Weight, e.Weight);
            Assert.Equal(d.Size, e.Size);
            Assert.Equal(d.MaxStack, e.MaxStack);
            Assert.Equal(d.SlotCost, e.SlotCost);
            Assert.Equal(d.Props.GetLong("price"), e.Props.GetLong("price"));
        }
    }
}
