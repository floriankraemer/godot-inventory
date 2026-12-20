namespace InventoryKit.Tests.Model;

public class ItemDefinitionTests
{
    [Fact]
    public void Defaults_AreNeutral()
    {
        var d = new ItemDefinition("rock");
        Assert.Equal("rock", d.Id);
        Assert.Equal("rock", d.Name);
        Assert.Empty(d.Tags);
        Assert.Equal(0, d.Weight);
        Assert.Equal(1, d.SlotCost);
        Assert.Equal(GridSize.One, d.Size);
        Assert.False(d.CanRotate);
        Assert.Equal(1, d.MaxStack);
        Assert.Equal(0, d.Props.Count);
        Assert.False(d.IsStackable);
        Assert.Equal("rock", d.ToString());
    }

    [Fact]
    public void Name_FallsBackToId_UntilSet()
    {
        Assert.Equal("Rock", new ItemDefinition("rock") { Name = "Rock" }.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_RejectsEmptyId(string? id)
    {
        Assert.ThrowsAny<ArgumentException>(() => new ItemDefinition(id!));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(99, true)]
    [InlineData(0, true)]
    public void IsStackable_FollowsMaxStack(int maxStack, bool expected)
    {
        Assert.Equal(expected, new ItemDefinition("x") { MaxStack = maxStack }.IsStackable);
    }

    [Theory]
    [InlineData(5, 0, 5)]
    [InlineData(5, 3, 2)]
    [InlineData(5, 5, 0)]
    [InlineData(5, 7, 0)]
    [InlineData(1, 1, 0)]
    public void StackRoom_LimitedStacks(int max, int quantity, int expected)
    {
        Assert.Equal(expected, new ItemDefinition("x") { MaxStack = max }.StackRoom(quantity));
    }

    [Fact]
    public void StackRoom_UnlimitedStacksAlwaysHaveRoom()
    {
        var d = new ItemDefinition("x") { MaxStack = 0 };
        Assert.True(d.StackRoom(1_000_000) > 1_000_000_000);
        Assert.Equal(int.MaxValue - 10, d.StackRoom(10));
    }

    [Fact]
    public void HasTag_UsesTagSet()
    {
        var d = new ItemDefinition("x") { Tags = new HashSet<string> { "a", "b" } };
        Assert.True(d.HasTag("a"));
        Assert.False(d.HasTag("A"));
        Assert.False(new ItemDefinition("y").HasTag("a"));
    }

    [Fact]
    public void GridSize_RotatedAndArea()
    {
        var s = new GridSize(2, 3);
        Assert.Equal(new GridSize(3, 2), s.Rotated);
        Assert.Equal(6, s.Area);
        Assert.Equal(1, GridSize.One.Area);
    }

    [Fact]
    public void GridSize_ToString_DoesNotRecurse() => Assert.Equal("2x3", new GridSize(2, 3).ToString());
}
