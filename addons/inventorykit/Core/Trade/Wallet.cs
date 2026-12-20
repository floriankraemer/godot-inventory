using System;
using System.Collections.Generic;

namespace InventoryKit;

/// <summary>Money by currency id ("gold", "gems", ...). Balances never go negative.</summary>
public sealed class Wallet
{
    private readonly Dictionary<string, long> _balances = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, long> Balances => _balances;

    /// <summary>Raised with (currency, new balance) after every change.</summary>
    public event Action<string, long>? Changed;

    public long Get(string currency) => _balances.TryGetValue(currency, out var v) ? v : 0;

    public void Set(string currency, long amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Balance cannot be negative.");
        if (amount == 0) _balances.Remove(currency); else _balances[currency] = amount;
        Changed?.Invoke(currency, amount);
    }

    public void Add(string currency, long amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Use TryPay to take money.");
        if (amount == 0) return;
        Set(currency, checked(Get(currency) + amount));
    }

    public bool CanPay(string currency, long amount) => amount >= 0 && Get(currency) >= amount;

    public bool TryPay(string currency, long amount)
    {
        if (!CanPay(currency, amount)) return false;
        if (amount > 0) Set(currency, Get(currency) - amount);
        return true;
    }

    public void Clear()
    {
        var keys = new List<string>(_balances.Keys);
        _balances.Clear();
        foreach (var k in keys) Changed?.Invoke(k, 0);
    }
}
