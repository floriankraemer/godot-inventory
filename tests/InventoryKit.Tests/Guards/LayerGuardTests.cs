using System.IO;
using System.Text.RegularExpressions;

namespace InventoryKit.Tests.Guards;

public class LayerGuardTests
{
    private static readonly string Root = FindRoot();
    private static readonly string Addon = Path.Combine(Root, "addons", "inventorykit");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "InventoryKit.csproj"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("InventoryKit.csproj not found above " + AppContext.BaseDirectory);
    }

    private static IEnumerable<string> Files(string sub) =>
        Directory.EnumerateFiles(Path.Combine(Addon, sub), "*.cs", SearchOption.AllDirectories);

    private static string Rel(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    [Fact]
    public void RepoRootAndAddonAreFound()
    {
        Assert.True(Directory.Exists(Addon), Addon);
        Assert.NotEmpty(Files("Core"));
        Assert.NotEmpty(Files("Godot"));
        Assert.NotEmpty(Files("Persistence.FileSystem"));
    }

    [Fact]
    public void Core_NeverUsesGodotOrSystemIO()
    {
        var offenders = new List<string>();
        foreach (var file in Files("Core"))
        {
            var text = File.ReadAllText(file);
            if (text.Contains("using Godot")) offenders.Add(Rel(file) + " (using Godot)");
            if (text.Contains("System.IO")) offenders.Add(Rel(file) + " (System.IO)");
        }
        Assert.Empty(offenders);
    }

    [Fact]
    public void Godot_NeverUsesSystemIO()
    {
        var offenders = Files("Godot").Where(f => File.ReadAllText(f).Contains("using System.IO")).Select(Rel).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void OnlyPersistenceFileSystem_TouchesSystemIO()
    {
        var offenders = Directory.EnumerateFiles(Addon, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Rel(f).Contains("/Persistence.FileSystem/"))
            .Where(f => File.ReadAllText(f).Contains("System.IO"))
            .Select(Rel).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void PersistenceFileSystem_DoesNotUseGodot()
    {
        var offenders = Files("Persistence.FileSystem").Where(f => File.ReadAllText(f).Contains("using Godot")).Select(Rel).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void EveryFile_DeclaresAnInventoryKitNamespace()
    {
        var pattern = new Regex(@"^\s*namespace\s+InventoryKit\b", RegexOptions.Multiline);
        var offenders = Directory.EnumerateFiles(Addon, "*.cs", SearchOption.AllDirectories)
            .Where(f => !pattern.IsMatch(File.ReadAllText(f)))
            .Select(Rel).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void GodotLayer_UsesTheGodotNamespaces()
    {
        var pattern = new Regex(@"^\s*namespace\s+InventoryKit\.Godot(\.Ui)?\s*;", RegexOptions.Multiline);
        var offenders = Files("Godot").Where(f => !pattern.IsMatch(File.ReadAllText(f))).Select(Rel).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void EveryFile_DeclaresItsUsingsExplicitly_NoImplicitUsingsNeeded()
    {
        // A file that mentions List<, Dictionary< or Linq calls without the matching using would compile only with ImplicitUsings.
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Addon, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (Regex.IsMatch(text, @"\b(List|Dictionary|HashSet|IEnumerable|IReadOnlyList|IReadOnlySet)<") && !text.Contains("using System.Collections.Generic;"))
                offenders.Add(Rel(file) + " (System.Collections.Generic)");
            if (Regex.IsMatch(text, @"\.(Select|Where|OrderBy|Any|All|ToList|ToArray|First|FirstOrDefault|Sum)\(") && !text.Contains("using System.Linq;"))
                offenders.Add(Rel(file) + " (System.Linq)");
        }
        Assert.Empty(offenders);
    }

    [Fact]
    public void NoReferenceToAnySpecificGame_InTheAddon()
    {
        // The addon is game-agnostic. This list is deliberately tiny; extend it when a game name must stay out.
        var forbidden = new[] { "delvers", "voxel" };
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Addon, "*", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file).ToLowerInvariant();
            foreach (var word in forbidden) if (text.Contains(word)) offenders.Add(Rel(file) + " (" + word + ")");
        }
        Assert.Empty(offenders);
    }
}
