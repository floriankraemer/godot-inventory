namespace InventoryKit.Tests.Trade;

public class WalletTests
{
    [Fact]
    public void Get_UnknownCurrency_IsZero()
    {
        Assert.Equal(0, new Wallet().Get("gold"));
    }

    [Fact]
    public void Add_AndSet()
    {
        var w = new Wallet();
        w.Add("gold", 10);
        w.Add("gold", 5);
        w.Set("gems", 3);
        Assert.Equal(15, w.Get("gold"));
        Assert.Equal(3, w.Get("gems"));
        Assert.Equal(2, w.Balances.Count);
    }

    [Fact]
    public void NegativeAmounts_Throw()
    {
        var w = new Wallet();
        Assert.Throws<ArgumentOutOfRangeException>(() => w.Set("gold", -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => w.Add("gold", -1));
    }

    [Fact]
    public void TryPay_DeductsOnlyWhenAffordable()
    {
        var w = new Wallet();
        w.Set("gold", 10);
        Assert.False(w.TryPay("gold", 11));
        Assert.Equal(10, w.Get("gold"));
        Assert.True(w.TryPay("gold", 10));
        Assert.Equal(0, w.Get("gold"));
        Assert.False(w.Balances.ContainsKey("gold"));          // zero balances are dropped
    }

    [Fact]
    public void CanPay()
    {
        var w = new Wallet();
        w.Set("gold", 10);
        Assert.True(w.CanPay("gold", 10));
        Assert.True(w.CanPay("gold", 0));
        Assert.False(w.CanPay("gold", 11));
        Assert.False(w.CanPay("gold", -1));
        Assert.False(w.CanPay("gems", 1));
        Assert.True(w.CanPay("gems", 0));
    }

    [Fact]
    public void TryPay_ZeroAlwaysSucceeds_WithoutEvents()
    {
        var w = new Wallet();
        var events = 0;
        w.Changed += (_, _) => events++;
        Assert.True(w.TryPay("gold", 0));
        w.Add("gold", 0);
        Assert.Equal(0, events);
    }

    [Fact]
    public void Add_OverflowThrows()
    {
        var w = new Wallet();
        w.Set("gold", long.MaxValue);
        Assert.Throws<OverflowException>(() => w.Add("gold", 1));
        Assert.Equal(long.MaxValue, w.Get("gold"));
    }

    [Fact]
    public void Clear_RaisesChangedForEachCurrency()
    {
        var w = new Wallet();
        w.Set("gold", 1);
        w.Set("gems", 2);
        var seen = new List<(string, long)>();
        w.Changed += (c, b) => seen.Add((c, b));
        w.Clear();
        Assert.Empty(w.Balances);
        Assert.Equal(new[] { ("gems", 0L), ("gold", 0L) }, seen.OrderBy(s => s.Item1).ToArray());
    }
}
