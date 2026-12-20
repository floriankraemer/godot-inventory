using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Godot;

namespace InventoryKit.Godot;

/// <summary>
/// Stores each snapshot as "&lt;root&gt;/&lt;key&gt;.json" using Godot's FileAccess/DirAccess, so "user://" paths
/// work on every platform. Saves write "&lt;path&gt;.tmp" first and then rename it over the target.
/// </summary>
public sealed class GodotFileInventoryStore : IInventoryStore
{
    private const string Extension = ".json";

    public GodotFileInventoryStore(string rootDirectory = "user://inventory", IInventorySerializer? serializer = null)
    {
        RootDirectory = rootDirectory.TrimEnd('/');
        Serializer = serializer ?? new JsonInventorySerializer();
    }

    public string RootDirectory { get; }
    public IInventorySerializer Serializer { get; }

    public string PathFor(string key)
    {
        StoreKeys.Require(key);
        return RootDirectory + "/" + key + Extension;
    }

    public void Save(string key, InventorySnapshot snapshot)
    {
        var path = PathFor(key);
        var text = Serializer.Serialize(snapshot);
        var dir = path.Substring(0, path.LastIndexOf('/'));
        var mk = DirAccess.MakeDirRecursiveAbsolute(dir);
        if (mk != Error.Ok) throw new InvalidOperationException($"Cannot create directory '{dir}': {mk}");

        var tmp = path + ".tmp";
        using (var file = FileAccess.Open(tmp, FileAccess.ModeFlags.Write))
        {
            if (file == null) throw new InvalidOperationException($"Cannot write '{tmp}': {FileAccess.GetOpenError()}");
            file.StoreString(text);
        }

        var err = DirAccess.RenameAbsolute(tmp, path);
        if (err != Error.Ok)
        {
            // Some platforms refuse to rename over an existing file.
            if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path);
            err = DirAccess.RenameAbsolute(tmp, path);
        }
        if (err != Error.Ok) throw new InvalidOperationException($"Cannot move '{tmp}' to '{path}': {err}");
    }

    public bool TryLoad(string key, [NotNullWhen(true)] out InventorySnapshot? snapshot)
    {
        var path = PathFor(key);
        if (!FileAccess.FileExists(path)) { snapshot = null; return false; }
        var text = FileAccess.GetFileAsString(path);
        if (text.Length == 0 && FileAccess.GetOpenError() != Error.Ok)
            throw new InvalidOperationException($"Cannot read '{path}': {FileAccess.GetOpenError()}");
        snapshot = Serializer.Deserialize(text);
        return true;
    }

    public bool Delete(string key)
    {
        var path = PathFor(key);
        if (!FileAccess.FileExists(path)) return false;
        return DirAccess.RemoveAbsolute(path) == Error.Ok;
    }

    public IReadOnlyList<string> Keys(string prefix = "")
    {
        var keys = new List<string>();
        Collect(RootDirectory, "", keys);
        var result = new List<string>();
        foreach (var k in keys)
            if (StoreKeys.IsValid(k) && k.StartsWith(prefix ?? "", StringComparison.Ordinal)) result.Add(k);
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    private static void Collect(string dir, string relative, List<string> keys)
    {
        foreach (var file in DirAccess.GetFilesAt(dir))
        {
            if (file.EndsWith(Extension, StringComparison.Ordinal))
                keys.Add(relative + file.Substring(0, file.Length - Extension.Length));
        }
        foreach (var sub in DirAccess.GetDirectoriesAt(dir))
            Collect(dir + "/" + sub, relative + sub + "/", keys);
    }
}
