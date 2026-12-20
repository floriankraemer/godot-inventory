using System;
using System.Collections.Generic;
using Godot;

namespace InventoryKit.Godot;

/// <summary>
/// Loads item catalogs from JSON files through Godot's file API, so "res://" paths work in the editor and in
/// exported builds. The JSON format is described by <see cref="ItemCatalogJson"/>.
/// <para>In an exported project, add "*.json" to the export's "Filters to export non-resource files".</para>
/// </summary>
public static class GodotItemCatalogLoader
{
    /// <summary>Reads one file and adds its definitions to <paramref name="into"/> (or a new catalog).</summary>
    /// <exception cref="FormatException">The file is not a valid catalog. The error is also pushed to Godot's log.</exception>
    public static ItemCatalog LoadFile(string resPath, ItemCatalog? into = null)
    {
        if (!FileAccess.FileExists(resPath))
        {
            var message = $"Item catalog '{resPath}' not found.";
            GD.PushError(message);
            throw new FormatException(message);
        }
        var text = FileAccess.GetFileAsString(resPath);
        try
        {
            return ItemCatalogJson.Parse(text, into);
        }
        catch (FormatException ex)
        {
            GD.PushError($"Item catalog '{resPath}': {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Loads every file in <paramref name="dir"/> whose name ends with <paramref name="suffix"/>, in sorted order
    /// (later files replace definitions with the same id). Not recursive.
    /// </summary>
    public static ItemCatalog LoadDirectory(string dir, string suffix = ".items.json", ItemCatalog? into = null)
    {
        var catalog = into ?? new ItemCatalog();
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var raw in DirAccess.GetFilesAt(dir))
        {
            // Exported builds list remapped resources as "<name>.remap".
            var name = raw.EndsWith(".remap", StringComparison.Ordinal) ? raw.Substring(0, raw.Length - ".remap".Length) : raw;
            if (name.EndsWith(suffix, StringComparison.Ordinal)) names.Add(name);
        }
        var prefix = dir.TrimEnd('/') + "/";
        foreach (var name in names) LoadFile(prefix + name, catalog);
        return catalog;
    }
}
