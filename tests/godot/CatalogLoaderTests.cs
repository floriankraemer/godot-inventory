using System.Linq;
using System.Threading.Tasks;
using InventoryKit.Godot;

namespace InventoryKit.GodotTests;

public sealed class CatalogLoaderTests : GodotTestSuite
{
    private const string Dir = "res://tests/godot/fixtures";

    public override Task Run(TestContext t)
    {
        t.Case("load a single file", () =>
        {
            var catalog = GodotItemCatalogLoader.LoadFile(Dir + "/a.items.json");
            t.Equal(2, catalog.Count, "items in a.items.json");
            var sword = catalog.Get("sword");
            t.Equal("Short sword", sword.Name, "name");
            t.Equal(new GridSize(1, 3), sword.Size, "size");
            t.True(sword.CanRotate, "can_rotate");
            t.True(sword.HasTag("weapon"), "tags");
            t.Equal(40L, sword.Props.GetLong("price"), "flat price lands in props");
            t.Equal(5, catalog.Get("potion").MaxStack, "max_stack");
        });

        t.Case("load a single file into an existing catalog", () =>
        {
            var existing = new ItemCatalog().Add(new ItemDefinition("keep"));
            var result = GodotItemCatalogLoader.LoadFile(Dir + "/b.items.json", existing);
            t.True(ReferenceEquals(existing, result), "returns the catalog it was given");
            t.True(existing.Contains("keep") && existing.Contains("shield") && existing.Contains("potion"), "merged contents");
            t.Equal(new GridSize(2, 2), existing.Get("shield").Size, "size object form");
        });

        t.Case("load a directory", () =>
        {
            var catalog = GodotItemCatalogLoader.LoadDirectory(Dir);
            t.Equal(3, catalog.Count, "sword, potion, shield");
            t.True(catalog.Contains("sword") && catalog.Contains("shield"), "ids from both files");
            t.False(catalog.Contains("ignored"), "files without the suffix are skipped");
            t.False(catalog.Contains("special"), "other suffixes are skipped");
        });

        t.Case("later files replace earlier definitions", () =>
        {
            var potion = GodotItemCatalogLoader.LoadDirectory(Dir).Get("potion");
            t.Equal("Big potion", potion.Name, "b.items.json sorts after a.items.json");
            t.Equal(10, potion.MaxStack, "max_stack from the later file");
            t.Equal(25L, potion.Props.GetLong("price"), "price from the later file");
        });

        t.Case("custom suffix and target catalog", () =>
        {
            var into = new ItemCatalog().Add(new ItemDefinition("base"));
            var catalog = GodotItemCatalogLoader.LoadDirectory(Dir, ".other.json", into);
            t.True(ReferenceEquals(into, catalog), "returns the catalog it was given");
            t.True(catalog.All.Select(d => d.Id).OrderBy(x => x).SequenceEqual(new[] { "base", "special" }), "ids are base and special");
            t.Equal(1.5, catalog.Get("special").Weight, "weight");
        });

        return Task.CompletedTask;
    }
}
