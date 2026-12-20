namespace InventoryKit.Tests.Catalog;

public class ItemCatalogTests
{
    [Fact]
    public void Add_And_TryGet()
    {
        var c = new ItemCatalog().Add(new ItemDefinition("a")).Add(new ItemDefinition("b"));
        Assert.Equal(2, c.Count);
        Assert.True(c.TryGet("a", out var d));
        Assert.Equal("a", d!.Id);
        Assert.False(c.TryGet("zzz", out var none));
        Assert.Null(none);
        Assert.True(c.Contains("b"));
        Assert.Equal(new[] { "a", "b" }, c.All.Select(x => x.Id).OrderBy(x => x).ToArray());
    }

    [Fact]
    public void Add_WithSameId_Replaces()
    {
        var c = new ItemCatalog().Add(new ItemDefinition("a") { Weight = 1 }).Add(new ItemDefinition("a") { Weight = 2 });
        Assert.Equal(1, c.Count);
        Assert.Equal(2, c.Get("a").Weight);
    }

    [Fact]
    public void Get_ThrowsForUnknown()
    {
        Assert.Throws<KeyNotFoundException>(() => new ItemCatalog().Get("nope"));
    }

    [Fact]
    public void Remove_And_Constructor()
    {
        var c = new ItemCatalog(new[] { new ItemDefinition("a"), new ItemDefinition("b") });
        Assert.True(c.Remove("a"));
        Assert.False(c.Remove("a"));
        Assert.False(c.Contains("a"));
        Assert.Equal(1, c.Count);
    }
}
