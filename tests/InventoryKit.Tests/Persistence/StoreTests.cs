using System.IO;

namespace InventoryKit.Tests.Persistence;

public class StoreKeysTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("hero")]
    [InlineData("A_b-c.d")]
    [InlineData("party/campaign1/hero")]
    [InlineData("a.b.c")]
    [InlineData(".hidden")]
    [InlineData("..a")]
    [InlineData("a..")]
    [InlineData("0")]
    [InlineData("x/y")]
    public void ValidKeys(string key)
    {
        Assert.True(StoreKeys.IsValid(key));
        StoreKeys.Require(key);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/a")]
    [InlineData("a/")]
    [InlineData("a//b")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/../b")]
    [InlineData("../a")]
    [InlineData("a/./b")]
    [InlineData("a b")]
    [InlineData("a\\b")]
    [InlineData("a:b")]
    [InlineData("a*b")]
    [InlineData("a?b")]
    [InlineData("ä")]
    [InlineData("a\0b")]
    [InlineData("C:/x")]
    public void InvalidKeys(string key)
    {
        Assert.False(StoreKeys.IsValid(key));
        Assert.Throws<ArgumentException>(() => StoreKeys.Require(key));
    }

    [Fact]
    public void Null_IsInvalid()
    {
        Assert.False(StoreKeys.IsValid(null!));
    }

    [Fact]
    public void LengthLimit_Is200()
    {
        Assert.True(StoreKeys.IsValid(new string('a', 200)));
        Assert.False(StoreKeys.IsValid(new string('a', 201)));
    }
}

public class MemoryStoreTests
{
    private static InventorySnapshot Snap(string key = "k", long gold = 1) =>
        new() { Key = key, Wallet = { ["gold"] = gold } };

    [Fact]
    public void SaveThenLoad()
    {
        var store = new MemoryInventoryStore();
        store.Save("a", Snap("a", 7));
        Assert.True(store.TryLoad("a", out var loaded));
        Assert.Equal(7, loaded!.Wallet["gold"]);
        Assert.Equal("a", loaded.Key);
    }

    [Fact]
    public void Load_Missing_ReturnsFalseAndNull()
    {
        Assert.False(new MemoryInventoryStore().TryLoad("nope", out var s));
        Assert.Null(s);
    }

    [Fact]
    public void StoresDeepCopies()
    {
        var store = new MemoryInventoryStore();
        var snap = Rich.Build().Snapshot();
        store.Save("a", snap);
        snap.Wallet["gold"] = 0;
        snap.Containers.Clear();
        store.TryLoad("a", out var first);
        Assert.Equal(77, first!.Wallet["gold"]);
        Assert.Equal(3, first.Containers.Count);
        first.Wallet["gold"] = 1;
        first.Containers.Clear();
        store.TryLoad("a", out var second);
        Assert.Equal(77, second!.Wallet["gold"]);
        Assert.Equal(3, second.Containers.Count);
        Assert.NotSame(first, second);
    }

    [Fact]
    public void Save_Overwrites()
    {
        var store = new MemoryInventoryStore();
        store.Save("a", Snap(gold: 1));
        store.Save("a", Snap(gold: 2));
        store.TryLoad("a", out var s);
        Assert.Equal(2, s!.Wallet["gold"]);
        Assert.Single(store.Keys());
    }

    [Fact]
    public void Keys_AreSortedOrdinally_AndFilterByPrefix()
    {
        var store = new MemoryInventoryStore();
        foreach (var k in new[] { "party/b", "party/a", "solo", "Zed", "party2/x" }) store.Save(k, Snap());
        Assert.Equal(new[] { "Zed", "party/a", "party/b", "party2/x", "solo" }, store.Keys().ToArray());
        Assert.Equal(new[] { "party/a", "party/b" }, store.Keys("party/").ToArray());
        Assert.Equal(new[] { "party/a", "party/b", "party2/x" }, store.Keys("party").ToArray());   // plain StartsWith
        Assert.Empty(store.Keys("nothing"));
    }

    [Fact]
    public void Delete_ReportsWhetherSomethingWasThere()
    {
        var store = new MemoryInventoryStore();
        store.Save("a", Snap());
        Assert.True(store.Delete("a"));
        Assert.False(store.Delete("a"));
        Assert.False(store.TryLoad("a", out _));
        Assert.Empty(store.Keys());
    }

    [Fact]
    public void InvalidKeys_Throw_OnEveryMethod()
    {
        var store = new MemoryInventoryStore();
        Assert.Throws<ArgumentException>(() => store.Save("../x", Snap()));
        Assert.Throws<ArgumentException>(() => store.TryLoad("a b", out _));
        Assert.Throws<ArgumentException>(() => store.Delete(""));
    }

    [Fact]
    public void CustomSerializer_IsUsed()
    {
        var ser = new JsonInventorySerializer(true);
        var store = new MemoryInventoryStore(ser);
        Assert.Same(ser, store.Serializer);
    }
}

public class FileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "inventorykit-tests-" + Guid.NewGuid().ToString("N"));
    private FileInventoryStore Store() => new(_root);

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static InventorySnapshot Snap(long gold = 1) => new() { Key = "k", Wallet = { ["gold"] = gold } };

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var store = Store();
        var src = Rich.Build();
        store.Save("hero", src.Snapshot());
        Assert.True(File.Exists(store.PathFor("hero")));
        Assert.EndsWith(".json", store.PathFor("hero"));
        Assert.True(store.TryLoad("hero", out var loaded));
        var dst = Fx.Hero(gold: 0);
        Assert.True(dst.Restore(loaded!).Clean);
        Assert.Equal(Fx.State(src), Fx.State(dst));
    }

    [Fact]
    public void Save_LeavesNoTempFilesBehind()
    {
        var store = Store();
        store.Save("a", Snap(1));
        store.Save("a", Snap(2));
        store.Save("nested/deep/b", Snap(3));
        var leftovers = Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".tmp")).ToList();
        Assert.Empty(leftovers);
        Assert.Equal(2, Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public void Save_Overwrites()
    {
        var store = Store();
        store.Save("a", Snap(1));
        store.Save("a", Snap(2));
        store.TryLoad("a", out var s);
        Assert.Equal(2, s!.Wallet["gold"]);
    }

    [Fact]
    public void Load_Missing_IsFalse()
    {
        Assert.False(Store().TryLoad("nope", out var s));
        Assert.Null(s);
    }

    [Fact]
    public void Load_Corrupt_IsAFormatException()
    {
        var store = Store();
        Directory.CreateDirectory(_root);
        File.WriteAllText(store.PathFor("bad"), "this is not json");
        Assert.Throws<FormatException>(() => store.TryLoad("bad", out _));
    }

    [Fact]
    public void Keys_AreNested_Sorted_AndFilterable()
    {
        var store = Store();
        foreach (var k in new[] { "party/campaign1/mage", "party/campaign1/hero", "party/campaign2/hero", "solo" }) store.Save(k, Snap());
        Assert.Equal(new[] { "party/campaign1/hero", "party/campaign1/mage", "party/campaign2/hero", "solo" }, store.Keys().ToArray());
        Assert.Equal(new[] { "party/campaign1/hero", "party/campaign1/mage" }, store.Keys("party/campaign1/").ToArray());
        Assert.Equal(new[] { "solo" }, store.Keys("so").ToArray());
        Assert.Empty(store.Keys("zzz"));
    }

    [Fact]
    public void Keys_IgnoresStrayFiles()
    {
        var store = Store();
        store.Save("ok", Snap());
        File.WriteAllText(Path.Combine(_root, "bad name.json"), "{}");
        File.WriteAllText(Path.Combine(_root, "notes.txt"), "x");
        File.WriteAllText(Path.Combine(_root, "half.json.tmp"), "{");
        Assert.Equal(new[] { "ok" }, store.Keys().ToArray());
    }

    [Fact]
    public void Keys_OnMissingRoot_IsEmpty()
    {
        Assert.Empty(new FileInventoryStore(Path.Combine(_root, "never-created")).Keys());
    }

    [Fact]
    public void Delete_RemovesTheFile()
    {
        var store = Store();
        store.Save("party/a", Snap());
        Assert.True(store.Delete("party/a"));
        Assert.False(File.Exists(store.PathFor("party/a")));
        Assert.False(store.Delete("party/a"));
        Assert.False(store.TryLoad("party/a", out _));
        Assert.Empty(store.Keys());
    }

    [Fact]
    public void InvalidKeys_Throw_AndNeverTouchTheDisk()
    {
        var store = Store();
        Assert.Throws<ArgumentException>(() => store.Save("../escape", Snap()));
        Assert.Throws<ArgumentException>(() => store.TryLoad("a/../../b", out _));
        Assert.Throws<ArgumentException>(() => store.Delete("/abs"));
        Assert.Throws<ArgumentException>(() => store.PathFor("a b"));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public void SeparateStores_OnTheSameDirectory_SeeEachOther()
    {
        Store().Save("a", Snap(5));
        Assert.True(Store().TryLoad("a", out var s));
        Assert.Equal(5, s!.Wallet["gold"]);
    }
}

public class StoreExtensionTests
{
    [Fact]
    public void SaveInventory_UsesTheInventoryKeyByDefault()
    {
        var store = new MemoryInventoryStore();
        store.SaveInventory(Rich.Build("party/hero"));
        Assert.Equal(new[] { "party/hero" }, store.Keys().ToArray());
    }

    [Fact]
    public void SaveInventory_WithExplicitKey()
    {
        var store = new MemoryInventoryStore();
        store.SaveInventory(Rich.Build(), "slot1");
        Assert.Equal(new[] { "slot1" }, store.Keys().ToArray());
    }

    [Fact]
    public void LoadInto_RestoresAndReturnsTheReport()
    {
        var store = new MemoryInventoryStore();
        var src = Rich.Build("hero");
        store.SaveInventory(src);
        var dst = Fx.Hero("hero", gold: 0);
        var report = store.LoadInto(dst);
        Assert.NotNull(report);
        Assert.True(report!.Clean);
        Assert.Equal(Fx.State(src), Fx.State(dst));
    }

    [Fact]
    public void LoadInto_WithExplicitKey()
    {
        var store = new MemoryInventoryStore();
        store.SaveInventory(Rich.Build("other"), "slot");
        var dst = Fx.Hero("hero", gold: 0);
        Assert.NotNull(store.LoadInto(dst, "slot"));
        Assert.Equal(77, dst.Wallet.Get("gold"));
    }

    [Fact]
    public void LoadInto_NothingStored_ReturnsNull_AndLeavesTheInventoryAlone()
    {
        var dst = Fx.Hero("hero", gold: 9);
        Assert.Null(new MemoryInventoryStore().LoadInto(dst));
        Assert.Equal(9, dst.Wallet.Get("gold"));
    }
}
