using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace InventoryKit;

/// <summary>
/// Stores each snapshot as "&lt;root&gt;/&lt;key&gt;.json" with plain System.IO (desktop tools, servers, tests).
/// Godot games use <c>InventoryKit.Godot.GodotFileInventoryStore</c> instead. Writes go to a temp file first and
/// are then moved over the target, so a crash never leaves a half-written save.
/// </summary>
public sealed class FileInventoryStore : IInventoryStore
{
    public FileInventoryStore(string rootDirectory, IInventorySerializer? serializer = null)
    {
        RootDirectory = rootDirectory;
        Serializer = serializer ?? new JsonInventorySerializer();
    }

    public string RootDirectory { get; }
    public IInventorySerializer Serializer { get; }

    public string PathFor(string key)
    {
        StoreKeys.Require(key);
        return Path.Combine(RootDirectory, key.Replace('/', Path.DirectorySeparatorChar)) + ".json";
    }

    public void Save(string key, InventorySnapshot snapshot)
    {
        var path = PathFor(key);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var text = Serializer.Serialize(snapshot);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    public bool TryLoad(string key, [NotNullWhen(true)] out InventorySnapshot? snapshot)
    {
        var path = PathFor(key);
        if (!File.Exists(path)) { snapshot = null; return false; }
        snapshot = Serializer.Deserialize(File.ReadAllText(path));
        return true;
    }

    public bool Delete(string key)
    {
        var path = PathFor(key);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    public IReadOnlyList<string> Keys(string prefix = "")
    {
        if (!Directory.Exists(RootDirectory)) return new List<string>();
        var keys = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RootDirectory, "*.json", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(RootDirectory, file);
            rel = rel.Substring(0, rel.Length - ".json".Length).Replace(Path.DirectorySeparatorChar, '/');
            if (StoreKeys.IsValid(rel) && rel.StartsWith(prefix ?? "", StringComparison.Ordinal)) keys.Add(rel);
        }
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }
}
