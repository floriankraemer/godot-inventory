using System;
using System.Collections;
using System.Collections.Generic;

namespace InventoryKit;

/// <summary>
/// A small JSON-safe key/value bag. Values are <see cref="string"/>, <see cref="long"/>, <see cref="double"/> or
/// <see cref="bool"/> only; <c>int</c> and <c>float</c> are widened on the way in. Games keep their own item stats
/// (price, damage, slot name, ...) here instead of subclassing the library types.
/// </summary>
public sealed class PropertyBag : IEnumerable<KeyValuePair<string, object>>
{
    private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);

    public PropertyBag() { }

    public PropertyBag(IEnumerable<KeyValuePair<string, object>> values)
    {
        foreach (var kv in values) _values[kv.Key] = Normalize(kv.Value);
    }

    public int Count => _values.Count;
    public IEnumerable<string> Keys => _values.Keys;
    public bool Contains(string key) => _values.ContainsKey(key);
    public object? Get(string key) => _values.TryGetValue(key, out var v) ? v : null;

    public string GetString(string key, string fallback = "") =>
        _values.TryGetValue(key, out var v) ? v switch { string s => s, bool b => b ? "true" : "false", _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? fallback } : fallback;

    public long GetLong(string key, long fallback = 0) => _values.TryGetValue(key, out var v) ? v switch
    {
        long l => l,
        double d => (long)d,
        bool b => b ? 1 : 0,
        string s when long.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var p) => p,
        _ => fallback,
    } : fallback;

    public int GetInt(string key, int fallback = 0) => (int)GetLong(key, fallback);

    public double GetDouble(string key, double fallback = 0) => _values.TryGetValue(key, out var v) ? v switch
    {
        double d => d,
        long l => l,
        bool b => b ? 1 : 0,
        string s when double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p) => p,
        _ => fallback,
    } : fallback;

    public bool GetBool(string key, bool fallback = false) => _values.TryGetValue(key, out var v) ? v switch
    {
        bool b => b,
        long l => l != 0,
        double d => d != 0,
        string s => s == "true" || s == "1",
        _ => fallback,
    } : fallback;

    public PropertyBag Set(string key, object value) { _values[key] = Normalize(value); return this; }
    public bool Remove(string key) => _values.Remove(key);
    public void Clear() => _values.Clear();
    public PropertyBag Clone() => new(_values);

    /// <summary>Widens int/float/short/... to long/double; throws for anything that is not JSON-safe.</summary>
    public static object Normalize(object value) => value switch
    {
        string or long or double or bool => value,
        int i => (long)i,
        short s => (long)s,
        byte b => (long)b,
        uint u => (long)u,
        float f => (double)f,
        decimal m => (double)m,
        null => throw new ArgumentNullException(nameof(value)),
        _ => throw new ArgumentException($"PropertyBag values must be string, number or bool, not {value.GetType().Name}.", nameof(value)),
    };

    public IEnumerator<KeyValuePair<string, object>> GetEnumerator() => _values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
