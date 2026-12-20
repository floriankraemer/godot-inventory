using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace InventoryKit.GodotTests;

/// <summary>Counts checks, prints failures as "FAILED: &lt;name&gt;: &lt;message&gt;" and offers frame helpers for async tests.</summary>
public sealed class TestContext
{
    private string _case = "";

    public TestContext(Node host) { Host = host; }

    /// <summary>A node inside the scene tree that tests may add children to.</summary>
    public Node Host { get; }
    public string Suite { get; set; } = "";
    public int Checks { get; private set; }
    public int Failures { get; private set; }

    private string Name => string.IsNullOrEmpty(_case) ? Suite : Suite + "." + _case;

    public void Fail(string message)
    {
        Checks++;
        Failures++;
        GD.Print($"FAILED: {Name}: {message}");
    }

    public void True(bool condition, string message)
    {
        if (condition) Checks++;
        else Fail(message);
    }

    public void False(bool condition, string message) => True(!condition, message);

    public void Equal<T>(T expected, T actual, string message) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"{message}: expected <{expected}> but was <{actual}>");

    public void NotNull(object? value, string message) => True(value != null, message + ": was null");

    public void Contains(string haystack, string needle, string message) =>
        True(haystack.Contains(needle, StringComparison.Ordinal), $"{message}: <{haystack}> does not contain <{needle}>");

    public void Throws<TException>(Action action, string message) where TException : Exception
    {
        try { action(); }
        catch (TException) { Checks++; return; }
        catch (Exception ex) { Fail($"{message}: expected {typeof(TException).Name} but got {ex.GetType().Name}"); return; }
        Fail($"{message}: expected {typeof(TException).Name} but nothing was thrown");
    }

    /// <summary>Runs one named scenario; an exception counts as a failure of that scenario.</summary>
    public void Case(string name, Action body)
    {
        _case = name;
        try { body(); }
        catch (Exception ex) { Fail($"exception {ex.GetType().Name}: {ex.Message}"); }
        _case = "";
    }

    public async Task CaseAsync(string name, Func<Task> body)
    {
        _case = name;
        try { await body(); }
        catch (Exception ex) { Fail($"exception {ex.GetType().Name}: {ex.Message}"); }
        _case = "";
    }

    /// <summary>Waits for <paramref name="count"/> process frames (deferred calls run in between).</summary>
    public async Task Frames(int count = 1)
    {
        for (var i = 0; i < count; i++)
            await Host.ToSignal(Host.GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}

/// <summary>One group of related checks. Concrete classes are found by reflection and run in name order.</summary>
public abstract class GodotTestSuite
{
    public virtual string Name => GetType().Name;
    public abstract Task Run(TestContext t);
}
