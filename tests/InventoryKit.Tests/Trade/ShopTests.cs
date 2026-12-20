namespace InventoryKit.Tests.Trade;

public class ShopTests
{
    private static (Inventory hero, Shop shop, ItemContainer stock) Setup(long gold = 100, string currency = "gold")
    {
        var cat = Fx.Catalog();
        var hero = Fx.Hero(catalog: cat, gold: 0);
        if (gold > 0) hero.Wallet.Set(currency, gold);
        var stock = new ItemContainer("stock", new ListLayout(), cat);
        var shop = new Shop("smith", stock, null, currency);
        return (hero, shop, stock);
    }

    // ------------------------------------------------------------------ prices

    [Fact]
    public void Prices_DefaultMultipliers_BuyFullSellHalf()
    {
        var (_, shop, _) = Setup();
        var sword = shop.Stock.Catalog.Get("sword");
        Assert.Equal(1.0, shop.BuyMultiplier);
        Assert.Equal(0.5, shop.SellMultiplier);
        Assert.Equal(40, shop.BuyPrice(sword));
        Assert.Equal(20, shop.SellPrice(sword));
        Assert.Equal(80, shop.BuyPrice(sword, 2));
    }

    [Fact]
    public void BuyPrice_RoundsUpPerUnit_ThenMultipliesByQuantity()
    {
        var (_, shop, _) = Setup();
        shop.BuyMultiplier = 1.25;
        var potion = shop.Stock.Catalog.Get("potion");       // 10 * 1.25 = 12.5 -> 13
        Assert.Equal(13, shop.BuyPrice(potion));
        Assert.Equal(39, shop.BuyPrice(potion, 3));
        shop.BuyMultiplier = 1.5;
        Assert.Equal(38, shop.BuyPrice(shop.Stock.Catalog.Get("buckler")));   // 37.5 -> 38
    }

    [Fact]
    public void SellPrice_RoundsDownPerUnit_ThenMultipliesByQuantity()
    {
        var (_, shop, _) = Setup();
        var buckler = shop.Stock.Catalog.Get("buckler");     // 25 * .5 = 12.5 -> 12
        Assert.Equal(12, shop.SellPrice(buckler));
        Assert.Equal(36, shop.SellPrice(buckler, 3));
        shop.SellMultiplier = 0.25;
        Assert.Equal(6, shop.SellPrice(shop.Stock.Catalog.Get("potion"), 3));   // 2.5 -> 2, x3
    }

    [Fact]
    public void ItemsWithoutPrice_AreFree()
    {
        var (_, shop, _) = Setup();
        Assert.Equal(0, shop.BuyPrice(shop.Stock.Catalog.Get("frost")));
        Assert.Equal(0, shop.SellPrice(shop.Stock.Catalog.Get("frost")));
    }

    [Fact]
    public void StackData_OverridesTheDefinitionPrice()
    {
        var (_, shop, _) = Setup();
        var sword = shop.Stock.Catalog.Get("sword");
        var stack = new ItemStack("sword", 1, null, new PropertyBag().Set("price", 7));
        Assert.Equal(7, shop.BuyPrice(sword, 1, stack));
        Assert.Equal(3, shop.SellPrice(sword, 1, stack));
        Assert.Equal(40, shop.BuyPrice(sword, 1, new ItemStack("sword")));
    }

    [Fact]
    public void PropertyPriceProvider_CustomKey_AndCustomProvider()
    {
        var def = new ItemDefinition("x") { Props = new PropertyBag().Set("value", 9).Set("price", 1) };
        Assert.Equal(9, new PropertyPriceProvider("value").BasePrice(def, null));
        Assert.Equal(1, new PropertyPriceProvider().BasePrice(def, null));
        var shop = new Shop("s", new ItemContainer("st", new ListLayout(), Fx.Catalog()), new FlatPrice(7));
        Assert.Equal(7, shop.BuyPrice(shop.Stock.Catalog.Get("sword")));
        Assert.Equal(3, shop.SellPrice(shop.Stock.Catalog.Get("sword")));
    }

    [Fact]
    public void WillBuy_FollowsTheFilter()
    {
        var (_, shop, _) = Setup();
        var cat = shop.Stock.Catalog;
        Assert.True(shop.WillBuy(cat.Get("potion")));
        shop.Buys = d => d.HasTag("gear");
        Assert.True(shop.WillBuy(cat.Get("sword")));
        Assert.False(shop.WillBuy(cat.Get("potion")));
    }

    [Fact]
    public void ConstructingAShop_InstallsItsRuleOnTheStock()
    {
        var (_, shop, stock) = Setup();
        Assert.Contains(shop.Rule, stock.TransferRules);
        Assert.Equal("gold", shop.Currency);
        Assert.Null(shop.Wallet);
    }

    // ------------------------------------------------------------------ buying (drag-like TryMove)

    [Fact]
    public void Buy_ByMovingOutOfTheStock_PaysFromTheOwnerWallet()
    {
        var (hero, shop, stock) = Setup();
        var id = stock.Add("sword").Id();
        var r = InventoryOps.TryMove(stock, id, hero["backpack"]);
        Assert.True(r.Ok);
        Assert.Equal(60, hero.Wallet.Get("gold"));
        Assert.True(stock.IsEmpty);
        Assert.NotNull(hero["backpack"].Find(id));
        Assert.Null(shop.Wallet);
    }

    [Fact]
    public void Buy_OntoAGridCell_LikeADrop()
    {
        var (hero, _, stock) = Setup();
        var id = stock.Add("buckler").Id();
        Assert.True(InventoryOps.TryMove(stock, id, hero["backpack"], Placement.Grid(3, 2)).Ok);
        Assert.Equal(Placement.Grid(3, 2), hero["backpack"].Find(id)!.Placement);
        Assert.Equal(75, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Buy_IntoAnEquipmentSlot()
    {
        var (hero, _, stock) = Setup();
        var id = stock.Add("sword").Id();
        Assert.True(InventoryOps.TryMove(stock, id, hero["equipment"], Placement.Slot("weapon")).Ok);
        Assert.Equal(60, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Buy_ExactlyEnoughGold_EmptiesTheWallet()
    {
        var (hero, _, stock) = Setup(40);
        var id = stock.Add("sword").Id();
        Assert.True(InventoryOps.TryMove(stock, id, hero["backpack"]).Ok);
        Assert.Equal(0, hero.Wallet.Get("gold"));
        Assert.False(hero.Wallet.Balances.ContainsKey("gold"));
    }

    [Fact]
    public void Buy_InsufficientFunds_ChangesNothing()
    {
        var (hero, _, stock) = Setup(30);
        var id = stock.Add("sword").Id();
        var before = Fx.State(hero.Containers.Append(stock), hero.Wallet);
        var r = InventoryOps.TryMove(stock, id, hero["backpack"]);
        Assert.Equal(InventoryError.InsufficientFunds, r.Error);
        Assert.Equal("Costs 40 gold.", r.Detail);
        Assert.Equal(before, Fx.State(hero.Containers.Append(stock), hero.Wallet));
    }

    [Fact]
    public void Buy_WithoutAnyWallet_IsVetoed()
    {
        var (_, _, stock) = Setup();
        var loose = Fx.Grid();
        var id = stock.Add("sword").Id();
        var r = InventoryOps.TryMove(stock, id, loose);
        Assert.Equal(InventoryError.Vetoed, r.Error);
        Assert.True(loose.IsEmpty);
        Assert.NotNull(stock.Find(id));
    }

    [Fact]
    public void Buy_MoreThanTheStackHolds_IsOutOfStock()
    {
        var (hero, _, stock) = Setup();
        var id = stock.Add("potion", 3).Id();
        var r = InventoryOps.TryMove(stock, id, hero["backpack"], default, 5);
        Assert.Equal(InventoryError.OutOfStock, r.Error);
        Assert.Equal(3, stock.Find(id)!.Quantity);
        Assert.Equal(100, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Buy_PartOfAStack_LeavesTheRestInStock()
    {
        var (hero, _, stock) = Setup();
        var id = stock.Add("potion", 5).Id();
        var r = InventoryOps.TryMove(stock, id, hero["backpack"], default, 2);
        Assert.True(r.Ok);
        Assert.Equal(3, stock.Find(id)!.Quantity);
        Assert.Equal(2, hero["backpack"].CountOf("potion"));
        Assert.Equal(80, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Buy_Quantity_ChargesTheTotalPrice()
    {
        var (hero, shop, stock) = Setup();
        shop.BuyMultiplier = 1.25;
        var id = stock.Add("potion", 5).Id();
        Assert.True(InventoryOps.TryMove(stock, id, hero["backpack"], default, 3).Ok);
        Assert.Equal(100 - 39, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Buy_TargetFull_IsNoSpace_AndNothingIsPaid()
    {
        var cat = Fx.Catalog();
        var hero = new Inventory("h", cat);
        var bp = hero.AddContainer(new ItemContainer("bp", new GridLayout(1, 1), cat));
        hero.Wallet.Set("gold", 100);
        bp.Add("ring");
        var stock = new ItemContainer("stock", new ListLayout(), cat);
        new Shop("s", stock);
        var id = stock.Add("potion").Id();
        var r = InventoryOps.TryMove(stock, id, bp);
        Assert.Equal(InventoryError.NoSpace, r.Error);
        Assert.Equal(100, hero.Wallet.Get("gold"));
        Assert.NotNull(stock.Find(id));
    }

    [Fact]
    public void Buy_Overweight_IsRefused_AndNothingIsPaid()
    {
        var (hero, _, stock) = Setup();
        hero.Constraints.Add(new TotalWeightConstraint(2));
        var id = stock.Add("sword").Id();
        Assert.Equal(InventoryError.Overweight, InventoryOps.TryMove(stock, id, hero["backpack"]).Error);
        Assert.Equal(100, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Buy_DifferentCurrency()
    {
        var (hero, _, stock) = Setup(0, "gems");
        hero.Wallet.Set("gold", 500);
        var id = stock.Add("sword").Id();
        Assert.Equal(InventoryError.InsufficientFunds, InventoryOps.TryMove(stock, id, hero["backpack"]).Error);
        hero.Wallet.Set("gems", 40);
        Assert.True(InventoryOps.TryMove(stock, id, hero["backpack"]).Ok);
        Assert.Equal(0, hero.Wallet.Get("gems"));
        Assert.Equal(500, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Buy_ByDroppingOntoAnOccupiedSlot_SwapsAndSellsTheOldItem()
    {
        var (hero, _, stock) = Setup();
        var axe = hero["equipment"].Add("axe").Id();
        var sword = stock.Add("sword").Id();
        var r = InventoryOps.TryMove(stock, sword, hero["equipment"], Placement.Slot("weapon"));
        Assert.True(r.Ok);
        Assert.NotNull(hero["equipment"].Find(sword));
        Assert.NotNull(stock.Find(axe));
        Assert.Equal(100 - 40 + 15, hero.Wallet.Get("gold"));
    }

    // ------------------------------------------------------------------ infinite stock

    [Fact]
    public void InfiniteStock_BuyingCopies_AndIsNotLimitedByTheShownStack()
    {
        var (hero, shop, stock) = Setup();
        shop.InfiniteStock.Add("potion");
        var shown = stock.Add("potion").Id();
        var rec = new Fx.Recorder(stock);
        var r = InventoryOps.TryMove(stock, shown, hero["backpack"], default, 5);
        Assert.True(r.Ok);
        Assert.Equal(1, stock.Find(shown)!.Quantity);         // the display stack stays
        Assert.Equal(5, hero["backpack"].CountOf("potion"));
        Assert.NotEqual(shown, r.InstanceId);
        Assert.Equal(50, hero.Wallet.Get("gold"));
        Assert.Equal(0, rec.Count);
        Assert.True(shop.IsInfinite("potion"));
        Assert.False(shop.IsInfinite("sword"));
    }

    [Fact]
    public void InfiniteStock_BuyingMoreThanAStack_OpensSeveralStacks()
    {
        var (hero, shop, stock) = Setup();
        shop.InfiniteStock.Add("potion");
        var shown = stock.Add("potion").Id();
        Assert.True(InventoryOps.TryMove(stock, shown, hero["backpack"], default, 8).Ok);
        Assert.Equal(new[] { 3, 5 }, hero["backpack"].Entries.Select(e => e.Quantity).OrderBy(q => q).ToArray());
        Assert.Equal(1, stock.Find(shown)!.Quantity);
        Assert.Equal(20, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void InfiniteStock_InsufficientFunds()
    {
        var (hero, shop, stock) = Setup(30);
        shop.InfiniteStock.Add("potion");
        var shown = stock.Add("potion").Id();
        Assert.Equal(InventoryError.InsufficientFunds, InventoryOps.TryMove(stock, shown, hero["backpack"], default, 5).Error);
        Assert.True(hero["backpack"].IsEmpty);
    }

    [Fact]
    public void InfiniteStock_BuyingWithAFullBackpack_PaysNothing()
    {
        var cat = Fx.Catalog();
        var hero = new Inventory("h", cat);
        var bp = hero.AddContainer(new ItemContainer("bp", new GridLayout(1, 1), cat));
        hero.Wallet.Set("gold", 100);
        bp.Add("ring");
        var stock = new ItemContainer("stock", new ListLayout(), cat);
        var shop = new Shop("s", stock);
        shop.InfiniteStock.Add("potion");
        var shown = stock.Add("potion").Id();
        Assert.Equal(InventoryError.NoSpace, InventoryOps.TryMove(stock, shown, bp, default, 2).Error);
        Assert.Equal(100, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void InfiniteStock_SellingConsumesTheItem_AndPays()
    {
        var (hero, shop, stock) = Setup();
        shop.InfiniteStock.Add("potion");
        var id = hero["backpack"].Add("potion", 3).Id();
        var r = TradeService.TrySell(shop, hero["backpack"], id);
        Assert.True(r.Ok);
        Assert.True(hero["backpack"].IsEmpty);
        Assert.True(stock.IsEmpty);                          // the shop does not accumulate copies
        Assert.Equal(115, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void InfiniteStock_SellingPartOfAStack()
    {
        var (hero, shop, stock) = Setup();
        shop.InfiniteStock.Add("potion");
        var id = hero["backpack"].Add("potion", 3).Id();
        Assert.True(TradeService.TrySell(shop, hero["backpack"], id, 2).Ok);
        Assert.Equal(1, hero["backpack"].CountOf("potion"));
        Assert.True(stock.IsEmpty);
        Assert.Equal(110, hero.Wallet.Get("gold"));
    }

    // ------------------------------------------------------------------ selling

    [Fact]
    public void Sell_ByMovingIntoTheStock_PaysTheOwnerWallet()
    {
        var (hero, _, stock) = Setup();
        var id = hero["backpack"].Add("sword").Id();
        var r = InventoryOps.TryMove(hero["backpack"], id, stock);
        Assert.True(r.Ok);
        Assert.NotNull(stock.Find(id));
        Assert.Equal(120, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Sell_MergesIntoMatchingStockStack()
    {
        var (hero, _, stock) = Setup();
        var existing = stock.Add("potion", 2).Id();
        var id = hero["backpack"].Add("potion", 3).Id();
        Assert.True(InventoryOps.TryMove(hero["backpack"], id, stock).Ok);
        Assert.Equal(5, stock.Find(existing)!.Quantity);
        Assert.Equal(115, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void Sell_FilterVetoes_AndNothingChanges()
    {
        var (hero, shop, stock) = Setup();
        shop.Buys = d => d.HasTag("gear");
        var id = hero["backpack"].Add("potion", 2).Id();
        var r = TradeService.TrySell(shop, hero["backpack"], id);
        Assert.Equal(InventoryError.Vetoed, r.Error);
        Assert.False(shop.WillBuy(shop.Stock.Catalog.Get("potion")));
        Assert.Equal(100, hero.Wallet.Get("gold"));
        Assert.True(stock.IsEmpty);
    }

    [Fact]
    public void Sell_FromAContainerWithoutOwnerOrWallet_IsVetoed()
    {
        var (_, _, stock) = Setup();
        var loose = Fx.Grid();
        var id = loose.Add("sword").Id();
        Assert.Equal(InventoryError.Vetoed, InventoryOps.TryMove(loose, id, stock).Error);
        Assert.NotNull(loose.Find(id));
    }

    [Fact]
    public void Sell_StockFull_IsNoSpace_AndUnpaid()
    {
        var cat = Fx.Catalog();
        var stock = new ItemContainer("stock", new ListLayout(1), cat);
        var shop = new Shop("s", stock);
        stock.Add("axe");
        var hero = Fx.Hero(catalog: cat);
        var id = hero["backpack"].Add("sword").Id();
        Assert.Equal(InventoryError.NoSpace, TradeService.TrySell(shop, hero["backpack"], id).Error);
        Assert.Equal(100, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void ShopWallet_Limited_CapsWhatTheShopCanPayOut()
    {
        var (hero, shop, stock) = Setup();
        shop.Wallet = new Wallet();
        shop.Wallet.Set("gold", 30);
        var sword = hero["backpack"].Add("sword").Id();       // sells for 20
        var axe1 = hero["backpack"].Add("axe").Id();          // 15
        var axe2 = hero["backpack"].Add("axe").Id();
        Assert.True(TradeService.TrySell(shop, hero["backpack"], sword).Ok);
        Assert.Equal(10, shop.Wallet.Get("gold"));
        Assert.Equal(120, hero.Wallet.Get("gold"));
        var r = TradeService.TrySell(shop, hero["backpack"], axe1);
        Assert.Equal(InventoryError.InsufficientFunds, r.Error);
        Assert.Equal(10, shop.Wallet.Get("gold"));
        Assert.NotNull(hero["backpack"].Find(axe2));
        Assert.Single(stock.Entries);
    }

    [Fact]
    public void ShopWallet_Unlimited_WhenNull()
    {
        var (hero, shop, _) = Setup();
        Assert.Null(shop.Wallet);
        var id = hero["backpack"].Add("leather").Id();
        Assert.True(TradeService.TrySell(shop, hero["backpack"], id).Ok);
        Assert.Equal(130, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void ShopWallet_IsCreditedByPurchases()
    {
        var (hero, shop, stock) = Setup();
        shop.Wallet = new Wallet();
        var id = stock.Add("sword").Id();
        Assert.True(InventoryOps.TryMove(stock, id, hero["backpack"]).Ok);
        Assert.Equal(40, shop.Wallet.Get("gold"));
    }

    [Fact]
    public void MovingInsideTheStock_IsFreeAndNeedsNoWallet()
    {
        var (_, _, stock) = Setup();
        var id = stock.Add("sword").Id();
        Assert.True(InventoryOps.TryMove(stock, id, stock, Placement.AtIndex(5)).Ok);
        Assert.Equal(Placement.AtIndex(5), stock.Find(id)!.Placement);
    }

    // ------------------------------------------------------------------ MoveOptions.Wallet and TradeService

    [Fact]
    public void MoveOptionsWallet_TakesPrecedenceOverTheOwnerWallet_WhenBuying()
    {
        var (hero, _, stock) = Setup();
        var other = new Wallet();
        other.Set("gold", 50);
        var id = stock.Add("sword").Id();
        var r = InventoryOps.TryMove(stock, id, hero["backpack"], default, null, new MoveOptions { Wallet = other });
        Assert.True(r.Ok);
        Assert.Equal(10, other.Get("gold"));
        Assert.Equal(100, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void MoveOptionsWallet_IsCheckedInsteadOfTheOwner()
    {
        var (hero, _, stock) = Setup();
        var poor = new Wallet();
        poor.Set("gold", 10);
        var id = stock.Add("sword").Id();
        var r = InventoryOps.TryMove(stock, id, hero["backpack"], default, null, new MoveOptions { Wallet = poor });
        Assert.Equal(InventoryError.InsufficientFunds, r.Error);
        Assert.Equal(100, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void MoveOptionsWallet_ReceivesTheSaleMoney()
    {
        var (hero, _, stock) = Setup();
        var other = new Wallet();
        var id = hero["backpack"].Add("sword").Id();
        Assert.True(InventoryOps.TryMove(hero["backpack"], id, stock, default, null, new MoveOptions { Wallet = other }).Ok);
        Assert.Equal(20, other.Get("gold"));
        Assert.Equal(100, hero.Wallet.Get("gold"));
    }

    [Fact]
    public void MoveOptionsWallet_MakesTradesWithOwnerlessContainersPossible()
    {
        var (_, _, stock) = Setup();
        var loose = Fx.Grid();
        var buyer = new Wallet();
        buyer.Set("gold", 100);
        var id = stock.Add("sword").Id();
        Assert.True(InventoryOps.TryMove(stock, id, loose, default, null, new MoveOptions { Wallet = buyer }).Ok);
        Assert.Equal(60, buyer.Get("gold"));
    }

    [Fact]
    public void TradeService_BuyAndSell_Wrappers()
    {
        var (hero, shop, stock) = Setup();
        var potions = stock.Add("potion", 5).Id();
        var r = TradeService.TryBuy(shop, potions, hero["backpack"], 2);
        Assert.True(r.Ok);
        Assert.Equal(80, hero.Wallet.Get("gold"));
        var sold = TradeService.TrySell(shop, hero["backpack"], r.Id(), 1);
        Assert.True(sold.Ok);
        Assert.Equal(85, hero.Wallet.Get("gold"));
        Assert.Equal(1, hero["backpack"].CountOf("potion"));
    }

    [Fact]
    public void TradeService_BuyerAndSellerWalletParameters()
    {
        var (_, shop, stock) = Setup();
        var loose = Fx.Grid();
        var buyer = new Wallet();
        buyer.Set("gold", 100);
        var id = stock.Add("sword").Id();
        var bought = TradeService.TryBuy(shop, id, loose, 1, default, buyer);
        Assert.True(bought.Ok);
        Assert.Equal(60, buyer.Get("gold"));
        Assert.True(TradeService.TrySell(shop, loose, bought.Id(), null, buyer).Ok);
        Assert.Equal(80, buyer.Get("gold"));
    }

    [Fact]
    public void TradeService_CanBuyAndCanSell_NeverMutate_AndMatch()
    {
        var (hero, shop, stock) = Setup(30);
        var sword = stock.Add("sword").Id();
        var potion = stock.Add("potion", 3).Id();
        var mine = hero["backpack"].Add("axe").Id();
        var before = Fx.State(hero.Containers.Append(stock), hero.Wallet);

        Assert.Equal(InventoryError.InsufficientFunds, TradeService.CanBuy(shop, sword, hero["backpack"]).Error);
        Assert.True(TradeService.CanBuy(shop, potion, hero["backpack"], 3).Ok);
        Assert.Equal(InventoryError.OutOfStock, TradeService.CanBuy(shop, potion, hero["backpack"], 4).Error);
        Assert.True(TradeService.CanSell(shop, hero["backpack"], mine).Ok);

        Assert.Equal(before, Fx.State(hero.Containers.Append(stock), hero.Wallet));
        Assert.True(TradeService.TryBuy(shop, potion, hero["backpack"], 3).Ok);
        Assert.True(TradeService.TrySell(shop, hero["backpack"], mine).Ok);
    }

    // ------------------------------------------------------------------ custom rules

    [Fact]
    public void CustomRule_NoSellingOfSomeItems()
    {
        var (hero, shop, stock) = Setup();
        stock.TransferRules.Add(new PredicateRule(ctx => ReferenceEquals(ctx.To, stock) && ctx.Definition.Id == "ring"
            ? InventoryResult.Fail(InventoryError.Vetoed, "Not for sale.") : InventoryResult.Pass));
        var ring = hero["backpack"].Add("ring").Id();
        var sword = hero["backpack"].Add("sword").Id();
        Assert.Equal(InventoryError.Vetoed, TradeService.TrySell(shop, hero["backpack"], ring).Error);
        Assert.True(TradeService.TrySell(shop, hero["backpack"], sword).Ok);
        Assert.Equal(120, hero.Wallet.Get("gold"));
    }

    private sealed class FlatPrice(long price) : IPriceProvider
    {
        public long BasePrice(ItemDefinition definition, ItemStack? stack) => price;
    }

    private sealed class PredicateRule(Func<TransferContext, InventoryResult> check) : ITransferRule
    {
        public InventoryResult Check(TransferContext context) => check(context);
        public void Apply(TransferContext context) { }
    }
}
