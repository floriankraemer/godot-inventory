namespace InventoryKit.Tests.Persistence;

public class SerializerTests
{
    private readonly JsonInventorySerializer _ser = new();

    [Fact]
    public void RoundTrip_KeepsScalarTypesInDataAndMeta()
    {
        var snap = new InventorySnapshot { Key = "k" };
        snap.Meta["l"] = 5L; snap.Meta["d"] = 2.5; snap.Meta["s"] = "text"; snap.Meta["b"] = true;
        snap.Wallet["gold"] = 5_000_000_000L;
        var c = new ContainerSnapshot { Id = "bag" };
        var e = Rich.Entry("i1", "sword", Placement.Grid(2, 1, true), 3);
        e.Data["l"] = -7L; e.Data["d"] = 0.25; e.Data["s"] = "x y"; e.Data["b"] = false;
        c.Entries.Add(e);
        c.Entries.Add(Rich.Entry("i2", "ring", Placement.Slot("ring1")));
        c.Entries.Add(Rich.Entry("i3", "potion", Placement.AtIndex(4), 2));
        snap.Containers.Add(c);

        var back = _ser.Deserialize(_ser.Serialize(snap));

        Assert.Equal("k", back.Key);
        Assert.Equal(5_000_000_000L, back.Wallet["gold"]);
        Assert.IsType<long>(back.Meta["l"]);
        Assert.IsType<double>(back.Meta["d"]);
        Assert.IsType<string>(back.Meta["s"]);
        Assert.IsType<bool>(back.Meta["b"]);
        Assert.Equal(2.5, back.Meta["d"]);
        var be = back.Containers.Single().Entries[0];
        Assert.Equal(("i1", "sword", 3), (be.InstanceId, be.DefinitionId, be.Quantity));
        Assert.Equal(Placement.Grid(2, 1, true), be.Placement.ToPlacement());
        Assert.Equal(-7L, be.Data["l"]);
        Assert.Equal(0.25, be.Data["d"]);
        Assert.Equal("x y", be.Data["s"]);
        Assert.Equal(false, be.Data["b"]);
        Assert.Equal(Placement.Slot("ring1"), back.Containers.Single().Entries[1].Placement.ToPlacement());
        Assert.Equal(Placement.AtIndex(4), back.Containers.Single().Entries[2].Placement.ToPlacement());
    }

    [Fact]
    public void Serialize_IsStable_ThroughARoundTrip()
    {
        var text = _ser.Serialize(Rich.Build().Snapshot());
        Assert.Equal(text, _ser.Serialize(_ser.Deserialize(text)));
    }

    [Fact]
    public void Serialize_UsesSnakeCaseNames()
    {
        var text = _ser.Serialize(Rich.Build().Snapshot());
        Assert.Contains("\"instance_id\"", text);
        Assert.Contains("\"definition_id\"", text);
        Assert.Contains("\"version\"", text);
        Assert.DoesNotContain("\"InstanceId\"", text);
    }

    [Fact]
    public void Indented_ControlsWhitespace()
    {
        var snap = Rich.Build().Snapshot();
        Assert.Contains("\n", new JsonInventorySerializer(true).Serialize(snap));
        Assert.DoesNotContain("\n", new JsonInventorySerializer(false).Serialize(snap));
        Assert.True(new JsonInventorySerializer(true).Indented);
    }

    [Fact]
    public void Deserialize_NewerVersion_IsAFormatException()
    {
        var ex = Assert.Throws<FormatException>(() => _ser.Deserialize("""{"version": 99, "key": "x"}"""));
        Assert.Contains("newer", ex.Message);
        Assert.Contains("99", ex.Message);
    }

    [Fact]
    public void Deserialize_CurrentAndOlderVersions_AreAccepted()
    {
        Assert.Equal(1, _ser.Deserialize("""{"version": 1}""").Version);
        Assert.Equal(0, _ser.Deserialize("""{"version": 0}""").Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"containers": "x"}""")]
    [InlineData("""{"wallet": {"gold": "rich"}}""")]
    [InlineData("""{"wallet": {"gold": 1.5}}""")]
    [InlineData("""{"meta": {"nested": {"a": 1}}}""")]
    [InlineData("""{"meta": {"list": [1]}}""")]
    [InlineData("""{"containers": [{"id": "a", "entries": [{"data": {"x": {}}}]}]}""")]
    public void Deserialize_Malformed_IsAFormatException(string text)
    {
        Assert.Throws<FormatException>(() => _ser.Deserialize(text));
    }

    [Fact]
    public void Deserialize_Null_IsEmptyOrNullArgument()
    {
        Assert.Throws<FormatException>(() => _ser.Deserialize("null"));
        Assert.Throws<ArgumentNullException>(() => _ser.Deserialize(null!));
        Assert.Throws<ArgumentNullException>(() => _ser.Serialize(null!));
    }

    [Fact]
    public void Deserialize_FillsMissingPartsWithDefaults()
    {
        var snap = _ser.Deserialize("{}");
        Assert.Equal(InventorySnapshot.CurrentVersion, snap.Version);
        Assert.Equal("", snap.Key);
        Assert.Empty(snap.Containers);
        Assert.Empty(snap.Wallet);
        Assert.Empty(snap.Meta);
    }

    [Fact]
    public void Deserialize_RepairsNullsInsideContainers()
    {
        var snap = _ser.Deserialize("""
            {"containers": [null, {"id": null, "entries": null}, {"id": "a", "entries": [null, {"instance_id": null, "definition_id": null, "placement": null, "data": null}]}]}
            """);
        Assert.Equal(2, snap.Containers.Count);
        Assert.Equal("", snap.Containers[0].Id);
        Assert.Empty(snap.Containers[0].Entries);
        var e = Assert.Single(snap.Containers[1].Entries);
        Assert.Equal("", e.InstanceId);
        Assert.Equal("", e.DefinitionId);
        Assert.Equal("index", e.Placement.Kind);
        Assert.Empty(e.Data);
    }

    [Fact]
    public void Deserialize_NullValuesInDataAreSkipped()
    {
        var snap = _ser.Deserialize("""{"meta": {"a": null, "b": 1}}""");
        Assert.Equal(new[] { "b" }, snap.Meta.Keys.ToArray());
    }

    [Fact]
    public void Serialize_RejectsNonScalarValuesInData()
    {
        var snap = new InventorySnapshot();
        snap.Meta["bad"] = new object();
        Assert.ThrowsAny<Exception>(() => _ser.Serialize(snap));
    }

    [Fact]
    public void Serialize_WidensIntsInMeta()
    {
        var snap = new InventorySnapshot();
        snap.Meta["i"] = 3;
        var back = _ser.Deserialize(_ser.Serialize(snap));
        Assert.Equal(3L, back.Meta["i"]);
    }
}
