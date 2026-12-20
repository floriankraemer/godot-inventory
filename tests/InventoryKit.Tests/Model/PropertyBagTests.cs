namespace InventoryKit.Tests.Model;

public class PropertyBagTests
{
    [Fact]
    public void Set_WidensIntegersToLong()
    {
        var bag = new PropertyBag().Set("i", 5).Set("s", (short)6).Set("b", (byte)7).Set("u", 8u).Set("l", 9L);
        foreach (var k in new[] { "i", "s", "b", "u", "l" }) Assert.IsType<long>(bag.Get(k));
        Assert.Equal(5L, bag.Get("i"));
        Assert.Equal(8L, bag.Get("u"));
    }

    [Fact]
    public void Set_WidensFloatingPointToDouble()
    {
        var bag = new PropertyBag().Set("f", 1.5f).Set("m", 2.25m).Set("d", 0.1);
        Assert.IsType<double>(bag.Get("f"));
        Assert.Equal(1.5, bag.Get("f"));
        Assert.Equal(2.25, bag.Get("m"));
        Assert.Equal(0.1, bag.Get("d"));
    }

    [Fact]
    public void Set_KeepsStringsAndBools()
    {
        var bag = new PropertyBag().Set("s", "hi").Set("b", true);
        Assert.Equal("hi", bag.Get("s"));
        Assert.Equal(true, bag.Get("b"));
    }

    [Fact]
    public void Set_RejectsNonJsonSafeValues()
    {
        var bag = new PropertyBag();
        Assert.Throws<ArgumentException>(() => bag.Set("x", new object()));
        Assert.Throws<ArgumentException>(() => bag.Set("x", new List<int>()));
        Assert.Throws<ArgumentNullException>(() => bag.Set("x", null!));
        Assert.Equal(0, bag.Count);
    }

    [Fact]
    public void Set_ReplacesExistingKey()
    {
        var bag = new PropertyBag().Set("a", 1).Set("a", "two");
        Assert.Equal(1, bag.Count);
        Assert.Equal("two", bag.Get("a"));
    }

    [Fact]
    public void Constructor_NormalizesValues()
    {
        var bag = new PropertyBag(new[] { new KeyValuePair<string, object>("a", 3), new KeyValuePair<string, object>("b", 2.5f) });
        Assert.IsType<long>(bag.Get("a"));
        Assert.IsType<double>(bag.Get("b"));
        Assert.Throws<ArgumentException>(() => new PropertyBag(new[] { new KeyValuePair<string, object>("a", new object()) }));
    }

    [Fact]
    public void KeysAreCaseSensitive()
    {
        var bag = new PropertyBag().Set("Price", 1);
        Assert.True(bag.Contains("Price"));
        Assert.False(bag.Contains("price"));
        Assert.Null(bag.Get("price"));
    }

    [Fact]
    public void MissingKeys_ReturnFallbacks()
    {
        var bag = new PropertyBag();
        Assert.Equal("", bag.GetString("x"));
        Assert.Equal("fb", bag.GetString("x", "fb"));
        Assert.Equal(0, bag.GetLong("x"));
        Assert.Equal(7, bag.GetLong("x", 7));
        Assert.Equal(7, bag.GetInt("x", 7));
        Assert.Equal(1.5, bag.GetDouble("x", 1.5));
        Assert.True(bag.GetBool("x", true));
        Assert.False(bag.GetBool("x"));
    }

    [Fact]
    public void GetString_ConvertsOtherTypes()
    {
        var bag = new PropertyBag().Set("l", 42).Set("d", 1.5).Set("t", true).Set("f", false);
        Assert.Equal("42", bag.GetString("l"));
        Assert.Equal("1.5", bag.GetString("d"));
        Assert.Equal("true", bag.GetString("t"));
        Assert.Equal("false", bag.GetString("f"));
    }

    [Fact]
    public void GetLong_ConvertsOtherTypes()
    {
        var bag = new PropertyBag().Set("d", 2.9).Set("t", true).Set("f", false).Set("s", "42").Set("bad", "abc");
        Assert.Equal(2, bag.GetLong("d"));
        Assert.Equal(1, bag.GetLong("t"));
        Assert.Equal(0, bag.GetLong("f"));
        Assert.Equal(42, bag.GetLong("s"));
        Assert.Equal(9, bag.GetLong("bad", 9));
        Assert.Equal(42, bag.GetInt("s"));
    }

    [Fact]
    public void GetDouble_ConvertsOtherTypes()
    {
        var bag = new PropertyBag().Set("l", 3).Set("s", "2.5").Set("t", true).Set("bad", "x");
        Assert.Equal(3.0, bag.GetDouble("l"));
        Assert.Equal(2.5, bag.GetDouble("s"));
        Assert.Equal(1.0, bag.GetDouble("t"));
        Assert.Equal(8.0, bag.GetDouble("bad", 8.0));
    }

    [Fact]
    public void GetBool_ConvertsOtherTypes()
    {
        var bag = new PropertyBag().Set("one", 1).Set("zero", 0).Set("d", 0.5).Set("st", "true").Set("s1", "1").Set("sy", "yes").Set("sf", "false");
        Assert.True(bag.GetBool("one"));
        Assert.False(bag.GetBool("zero"));
        Assert.True(bag.GetBool("d"));
        Assert.True(bag.GetBool("st"));
        Assert.True(bag.GetBool("s1"));
        Assert.False(bag.GetBool("sy"));
        Assert.False(bag.GetBool("sf"));
    }

    [Fact]
    public void Remove_And_Clear()
    {
        var bag = new PropertyBag().Set("a", 1).Set("b", 2);
        Assert.True(bag.Remove("a"));
        Assert.False(bag.Remove("a"));
        Assert.Equal(new[] { "b" }, bag.Keys.ToArray());
        bag.Clear();
        Assert.Equal(0, bag.Count);
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var bag = new PropertyBag().Set("a", 1);
        var copy = bag.Clone();
        copy.Set("a", 2).Set("b", 3);
        Assert.Equal(1, bag.GetInt("a"));
        Assert.False(bag.Contains("b"));
        Assert.Equal(2, copy.GetInt("a"));
    }

    [Fact]
    public void Enumerates_AllPairs()
    {
        var bag = new PropertyBag().Set("a", 1).Set("b", "x");
        var dict = bag.ToDictionary(kv => kv.Key, kv => kv.Value);
        Assert.Equal(2, dict.Count);
        Assert.Equal("x", dict["b"]);
    }
}
