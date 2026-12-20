using System;
using System.Linq;
using Godot;

namespace InventoryKit.GodotTests;

/// <summary>
/// Root script of run_tests.tscn. Runs every <see cref="GodotTestSuite"/>, prints "FAILED: name: message" per failure,
/// ends with "N checks, F failures" and quits with exit code 0 (all passed) or 1.
/// </summary>
public partial class TestRunner : Node
{
    public override async void _Ready()
    {
        var context = new TestContext(this);
        var suites = typeof(TestRunner).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(GodotTestSuite).IsAssignableFrom(type))
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .ToList();

        foreach (var type in suites)
        {
            var suite = (GodotTestSuite)Activator.CreateInstance(type)!;
            context.Suite = suite.Name;
            try { await suite.Run(context); }
            catch (Exception ex) { context.Fail($"suite threw {ex.GetType().Name}: {ex.Message}"); }
        }

        GD.Print($"{context.Checks} checks, {context.Failures} failures");
        GetTree().Quit(context.Failures == 0 ? 0 : 1);
    }
}
