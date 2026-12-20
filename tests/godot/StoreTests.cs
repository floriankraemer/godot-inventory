using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using InventoryKit.Godot;

namespace InventoryKit.GodotTests;

public sealed class StoreTests : GodotTestSuite
{
    private const string Root = "user://inventory_tests";

    public override Task Run(TestContext t)
    {
        RemoveTree(Root);
        try
        {
            t.Case("round trip", () =>
            {
                var store = new GodotFileInventoryStore(Root);
                var hero = GodotFx.RichHero();
                store.Save("hero", hero.Snapshot());
                t.True(store.TryLoad("hero", out var loaded), "TryLoad finds the saved snapshot");
                t.Equal(GodotFx.Text(hero.Snapshot()), GodotFx.Text(loaded!), "loaded snapshot equals saved one");
                var fresh = GodotFx.Hero(gold: 0);
                var report = fresh.Restore(loaded!);
                t.True(report.Clean, "restore is clean: " + report);
                t.Equal(GodotFx.Text(hero.Snapshot()), GodotFx.Text(fresh.Snapshot()), "restored inventory equals the original");
            });

            t.Case("path and extension", () =>
            {
                var store = new GodotFileInventoryStore(Root + "/");
                t.Equal(Root + "/party/hero.json", store.PathFor("party/hero"), "PathFor");
                t.Equal(Root, store.RootDirectory, "trailing slash trimmed");
            });

            t.Case("overwrite leaves no temp file", () =>
            {
                var store = new GodotFileInventoryStore(Root);
                var snap = GodotFx.Hero(gold: 1).Snapshot();
                store.Save("slot", snap);
                snap.Wallet["gold"] = 2;
                store.Save("slot", snap);
                store.TryLoad("slot", out var loaded);
                t.Equal(2L, loaded!.Wallet["gold"], "second save wins");
                t.False(AllFiles(Root).Any(f => f.EndsWith(".tmp", StringComparison.Ordinal)), "no .tmp file left behind");
            });

            t.Case("nested keys", () =>
            {
                var store = new GodotFileInventoryStore(Root);
                var snap = GodotFx.Hero().Snapshot();
                foreach (var key in new[] { "party/campaign1/mage", "party/campaign1/hero", "party/campaign2/hero", "solo" }) store.Save(key, snap);
                var keys = store.Keys();
                foreach (var expected in new[] { "party/campaign1/hero", "party/campaign1/mage", "party/campaign2/hero", "solo" })
                    t.True(keys.Contains(expected), "Keys lists " + expected);
                t.True(keys.SequenceEqual(keys.OrderBy(k => k, StringComparer.Ordinal)), "Keys are sorted ordinally");
                t.Equal(2, store.Keys("party/campaign1/").Count, "prefix filter");
                t.Equal(0, store.Keys("nothing/").Count, "prefix without matches");
            });

            t.Case("delete", () =>
            {
                var store = new GodotFileInventoryStore(Root);
                store.Save("gone", GodotFx.Hero().Snapshot());
                t.True(store.Delete("gone"), "first delete reports true");
                t.False(store.Delete("gone"), "second delete reports false");
                t.False(store.TryLoad("gone", out var none), "deleted snapshot is gone");
                t.True(none == null, "no snapshot returned");
            });

            t.Case("missing key", () =>
            {
                var store = new GodotFileInventoryStore(Root);
                t.False(store.TryLoad("never_saved", out _), "TryLoad of an unknown key");
            });

            t.Case("invalid keys", () =>
            {
                var store = new GodotFileInventoryStore(Root);
                var snap = GodotFx.Hero().Snapshot();
                t.Throws<ArgumentException>(() => store.Save("../escape", snap), "Save with ..");
                t.Throws<ArgumentException>(() => store.TryLoad("a b", out _), "TryLoad with a space");
                t.Throws<ArgumentException>(() => store.Delete("/abs"), "Delete with a leading slash");
            });

            t.Case("corrupt file", () =>
            {
                var store = new GodotFileInventoryStore(Root);
                DirAccess.MakeDirRecursiveAbsolute(Root);
                using (var file = FileAccess.Open(store.PathFor("corrupt"), FileAccess.ModeFlags.Write)) file.StoreString("this is not json");
                t.Throws<FormatException>(() => store.TryLoad("corrupt", out _), "corrupt save");
            });

            t.Case("store helpers", () =>
            {
                var store = new GodotFileInventoryStore(Root);
                var hero = GodotFx.RichHero();
                store.SaveInventory(hero, "helpers/hero");
                var fresh = GodotFx.Hero(gold: 0);
                var report = store.LoadInto(fresh, "helpers/hero");
                t.True(report != null && report.Clean, "LoadInto restores cleanly");
                t.Equal(GodotFx.Text(hero.Snapshot()), GodotFx.Text(fresh.Snapshot()), "helpers round trip");
            });
        }
        finally
        {
            RemoveTree(Root);
        }
        return Task.CompletedTask;
    }

    private static List<string> AllFiles(string dir)
    {
        var result = new List<string>();
        foreach (var f in DirAccess.GetFilesAt(dir)) result.Add(dir + "/" + f);
        foreach (var d in DirAccess.GetDirectoriesAt(dir)) result.AddRange(AllFiles(dir + "/" + d));
        return result;
    }

    private static void RemoveTree(string dir)
    {
        if (!DirAccess.DirExistsAbsolute(dir)) return;
        foreach (var f in DirAccess.GetFilesAt(dir)) DirAccess.RemoveAbsolute(dir + "/" + f);
        foreach (var d in DirAccess.GetDirectoriesAt(dir)) RemoveTree(dir + "/" + d);
        DirAccess.RemoveAbsolute(dir);
    }
}
