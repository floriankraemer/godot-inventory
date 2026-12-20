namespace InventoryKit.Tests.Model;

public class ItemStackTests
{
    [Fact]
    public void Constructor_GeneratesInstanceId()
    {
        var a = new ItemStack("potion");
        var b = new ItemStack("potion");
        Assert.Equal(32, a.InstanceId.Length);
        Assert.NotEqual(a.InstanceId, b.InstanceId);
        Assert.Equal(1, a.Quantity);
        Assert.Equal(0, a.Data.Count);
    }

    [Fact]
    public void Constructor_KeepsExplicitInstanceId_ButTreatsEmptyAsMissing()
    {
        Assert.Equal("mine", new ItemStack("potion", 1, "mine").InstanceId);
        Assert.Equal(32, new ItemStack("potion", 1, "").InstanceId.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Constructor_RejectsEmptyDefinitionId(string? id)
    {
        Assert.ThrowsAny<ArgumentException>(() => new ItemStack(id!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_RejectsQuantityBelowOne(int q)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ItemStack("potion", q));
    }

    [Fact]
    public void Constructor_UsesGivenData()
    {
        var data = new PropertyBag().Set("durability", 40);
        var s = new ItemStack("sword", 1, null, data);
        Assert.Same(data, s.Data);
    }

    [Fact]
    public void Clone_KeepsIdAndCopiesData()
    {
        var s = new ItemStack("sword", 1, "id1", new PropertyBag().Set("d", 1));
        var c = s.Clone();
        Assert.Equal("id1", c.InstanceId);
        Assert.Equal(1, c.Data.GetInt("d"));
        c.Data.Set("d", 2);
        Assert.Equal(1, s.Data.GetInt("d"));
    }

    [Fact]
    public void CloneWithNewId_GetsNewIdQuantityAndDataCopy()
    {
        var s = new ItemStack("potion", 5, "id1", new PropertyBag().Set("label", "x"));
        var c = s.CloneWithNewId(2);
        Assert.NotEqual("id1", c.InstanceId);
        Assert.Equal(2, c.Quantity);
        Assert.Equal("potion", c.DefinitionId);
        Assert.Equal("x", c.Data.GetString("label"));
        Assert.NotSame(s.Data, c.Data);
    }

    [Fact]
    public void ToString_MentionsDefinitionAndQuantity()
    {
        var text = new ItemStack("potion", 3, "abc").ToString();
        Assert.Contains("potion", text);
        Assert.Contains("x3", text);
    }
}
