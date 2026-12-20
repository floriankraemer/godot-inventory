using System;
using System.Collections.Generic;

namespace InventoryKit;

/// <summary>Base unit price of an item, before shop multipliers.</summary>
public interface IPriceProvider
{
    long BasePrice(ItemDefinition definition, ItemStack? stack);
}

/// <summary>Reads the price from a definition prop (default "price"); per-instance <see cref="ItemStack.Data"/> overrides it.</summary>
public sealed class PropertyPriceProvider(string key = "price") : IPriceProvider
{
    public string Key { get; } = key;
    public long BasePrice(ItemDefinition definition, ItemStack? stack) =>
        stack != null && stack.Data.Contains(Key) ? stack.Data.GetLong(Key) : definition.Props.GetLong(Key, 0);
}

/// <summary>
/// A merchant: a stock container plus pricing. Constructing a shop installs <see cref="Rule"/> into
/// <c>stock.TransferRules</c>, so any move out of the stock is a purchase and any move into it a sale, no matter
/// whether it comes from <see cref="TradeService"/>, game code or drag and drop.
/// <para>Buyer/seller wallet: <see cref="MoveOptions.Wallet"/> if given, else the other container's owner wallet;
/// with neither the trade is vetoed. Shop wallet null = unlimited shop money.</para>
/// </summary>
public sealed class Shop
{
    public Shop(string id, ItemContainer stock, IPriceProvider? prices = null, string currency = "gold")
    {
        Id = id; Stock = stock; Prices = prices ?? new PropertyPriceProvider(); Currency = currency;
        Rule = new ShopTransferRule(this);
        stock.TransferRules.Add(Rule);
    }

    public string Id { get; }
    public ItemContainer Stock { get; }
    public IPriceProvider Prices { get; }
    public string Currency { get; }
    /// <summary>Money the shop has to buy items with; null = unlimited.</summary>
    public Wallet? Wallet { get; set; }
    /// <summary>Definition ids the shop never runs out of (buying copies them, selling them consumes the item).</summary>
    public HashSet<string> InfiniteStock { get; } = new(StringComparer.Ordinal);
    /// <summary>Unit buy price = ceil(base * BuyMultiplier). Default 1.</summary>
    public double BuyMultiplier { get; set; } = 1.0;
    /// <summary>Unit sell price = floor(base * SellMultiplier). Default 0.5.</summary>
    public double SellMultiplier { get; set; } = 0.5;
    /// <summary>Which items the shop buys; null = all.</summary>
    public Func<ItemDefinition, bool>? Buys { get; set; }
    public ITransferRule Rule { get; }

    public bool IsInfinite(string definitionId) => InfiniteStock.Contains(definitionId);
    /// <summary>Total price the player pays for <paramref name="quantity"/> units.</summary>
    public long BuyPrice(ItemDefinition definition, int quantity = 1, ItemStack? stack = null) =>
        checked((long)Math.Ceiling(Prices.BasePrice(definition, stack) * BuyMultiplier) * quantity);
    /// <summary>Total price the player receives for <paramref name="quantity"/> units.</summary>
    public long SellPrice(ItemDefinition definition, int quantity = 1, ItemStack? stack = null) =>
        checked((long)Math.Floor(Prices.BasePrice(definition, stack) * SellMultiplier) * quantity);
    public bool WillBuy(ItemDefinition definition) => Buys == null || Buys(definition);
}

/// <summary>The transfer rule a <see cref="Shop"/> installs into its stock container.</summary>
public sealed class ShopTransferRule(Shop shop) : ITransferRule
{
    public Shop Shop { get; } = shop;
    /// <summary>Buying: more than the stock holds (OutOfStock, not for infinite stock), funds (InsufficientFunds), infinite stock -> copy (quantity not limited by the displayed stack). Selling: WillBuy (Vetoed), shop funds (InsufficientFunds), infinite -> consume. Inside the stock: pass.</summary>
    public InventoryResult Check(TransferContext context)
    {
        if (context.IsWithinOneContainer) return InventoryResult.Pass;
        if (ReferenceEquals(context.From, Shop.Stock))
        {
            var infinite = Shop.IsInfinite(context.Definition.Id);
            if (!infinite && context.Quantity > context.Stack.Quantity)
                return InventoryResult.Fail(InventoryError.OutOfStock, $"Only {context.Stack.Quantity} in stock.");
            var payer = context.Wallet ?? context.To.Owner?.Wallet;
            if (payer == null) return InventoryResult.Fail(InventoryError.Vetoed, "No wallet to pay with.");
            var price = Shop.BuyPrice(context.Definition, context.Quantity, context.Stack);
            if (!payer.CanPay(Shop.Currency, price))
                return InventoryResult.Fail(InventoryError.InsufficientFunds, $"Costs {price} {Shop.Currency}.");
            if (infinite) context.CopyInsteadOfMove = true;
        }
        else if (ReferenceEquals(context.To, Shop.Stock))
        {
            if (!Shop.WillBuy(context.Definition))
                return InventoryResult.Fail(InventoryError.Vetoed, "The merchant does not buy that.");
            var payee = context.Wallet ?? context.From.Owner?.Wallet;
            if (payee == null) return InventoryResult.Fail(InventoryError.Vetoed, "No wallet to receive payment.");
            var price = Shop.SellPrice(context.Definition, context.Quantity, context.Stack);
            if (Shop.Wallet != null && !Shop.Wallet.CanPay(Shop.Currency, price))
                return InventoryResult.Fail(InventoryError.InsufficientFunds, "The merchant cannot afford that.");
            if (Shop.IsInfinite(context.Definition.Id)) context.ConsumeAtTarget = true;
        }
        return InventoryResult.Pass;
    }

    public void Apply(TransferContext context)
    {
        if (context.IsWithinOneContainer) return;
        if (ReferenceEquals(context.From, Shop.Stock))
        {
            var payer = context.Wallet ?? context.To.Owner?.Wallet;
            if (payer == null) return;
            var price = Shop.BuyPrice(context.Definition, context.Quantity, context.Stack);
            payer.TryPay(Shop.Currency, price);
            Shop.Wallet?.Add(Shop.Currency, price);
        }
        else if (ReferenceEquals(context.To, Shop.Stock))
        {
            var payee = context.Wallet ?? context.From.Owner?.Wallet;
            if (payee == null) return;
            var price = Shop.SellPrice(context.Definition, context.Quantity, context.Stack);
            Shop.Wallet?.TryPay(Shop.Currency, price);
            payee.Add(Shop.Currency, price);
        }
    }
}

/// <summary>Convenience wrappers over <see cref="InventoryOps.TryMove"/> for shops.</summary>
public static class TradeService
{
    public static InventoryResult TryBuy(Shop shop, string stockInstanceId, ItemContainer to, int quantity = 1, Placement placement = default, Wallet? buyer = null) =>
        InventoryOps.TryMove(shop.Stock, stockInstanceId, to, placement, quantity, new MoveOptions { Wallet = buyer });
    public static InventoryResult CanBuy(Shop shop, string stockInstanceId, ItemContainer to, int quantity = 1, Placement placement = default, Wallet? buyer = null) =>
        InventoryOps.CanMove(shop.Stock, stockInstanceId, to, placement, quantity, new MoveOptions { Wallet = buyer });
    public static InventoryResult TrySell(Shop shop, ItemContainer from, string instanceId, int? quantity = null, Wallet? seller = null) =>
        InventoryOps.TryMove(from, instanceId, shop.Stock, Placement.Auto, quantity, new MoveOptions { Wallet = seller });
    public static InventoryResult CanSell(Shop shop, ItemContainer from, string instanceId, int? quantity = null, Wallet? seller = null) =>
        InventoryOps.CanMove(from, instanceId, shop.Stock, Placement.Auto, quantity, new MoveOptions { Wallet = seller });
}
