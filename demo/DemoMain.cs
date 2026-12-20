using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using InventoryKit.Godot;
using InventoryKit.Godot.Ui;

namespace InventoryKit.Demo;

/// <summary>Builds a hero inventory, a merchant and the widgets that show them. Everything is created in code.</summary>
public partial class DemoMain : Control
{
    private const string SaveKey = "demo/hero";

    private ItemCatalog _catalog = new();
    private Inventory _hero = null!;
    private Shop _shop = null!;
    private InventoryNode _heroNode = null!;
    private readonly DropRouter _router = new();
    private readonly GodotFileInventoryStore _store = new();
    private readonly Label _gold = new();
    private readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(280, 48) };
    private readonly Random _random = new();

    public override void _Ready()
    {
        _catalog = GodotItemCatalogLoader.LoadFile("res://demo/items.json");
        BuildHero();
        BuildShop();
        BuildUi();
        SetStatus("Drag items between the panels. Shift = half stack, Ctrl = one unit, R = rotate.");
    }

    private void BuildHero()
    {
        _hero = new Inventory(SaveKey, _catalog);
        _hero.AddContainer(new ItemContainer("equipment", new SlotLayout(
            SlotDefinition.WithTags("weapon", "weapon"),
            SlotDefinition.WithTags("offhand", "offhand"),
            SlotDefinition.WithTags("armor", "armor"),
            SlotDefinition.WithTags("ring1", "ring"),
            SlotDefinition.WithTags("ring2", "ring")), _catalog,
            new IContainerConstraint[] { new MaxWithTagConstraint("ring", 2) }));
        _hero.AddContainer(new ItemContainer("backpack", new GridLayout(5, 4), _catalog,
            new IContainerConstraint[] { new MaxWeightConstraint(20) }));
        _hero.AddContainer(new ItemContainer("spellbook", new ListLayout(3), _catalog,
            new IContainerConstraint[] { new AllowedIdsConstraint(new[] { "spark", "frost", "heal", "haste" }) }));
        _hero.Wallet.Set("gold", 100);

        _hero["equipment"].Add("sword", 1, Placement.Slot("weapon"));
        _hero["backpack"].Add("potion", 3);
        _hero["backpack"].Add("arrows", 25);
        _hero["spellbook"].Add("spark");

        _heroNode = new InventoryNode { Inventory = _hero };
        AddChild(_heroNode);
    }

    private void BuildShop()
    {
        var stock = new ItemContainer("merchant", new ListLayout(), _catalog);
        _shop = new Shop("merchant", stock) { SellMultiplier = 0.5 };
        _shop.InfiniteStock.Add("potion");
        stock.Add("potion");
        foreach (var id in new[] { "axe", "shield", "armor", "ring_of_vigor", "ring_of_focus", "frost", "heal", "haste" })
            stock.Add(id);

        _router.Handler = new DirectDropHandler { Options = new MoveOptions { Wallet = _hero.Wallet } };
        _router.Dropped += r => SetStatus(r.Moved > 0 ? $"Moved {r.Moved}." : "Done.");
        _router.Rejected += r => SetStatus("Rejected: " + r.Detail);
    }

    private void BuildUi()
    {
        var margin = new MarginContainer { AnchorRight = 1, AnchorBottom = 1 };
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 12);
        AddChild(margin);

        var root = new HBoxContainer();
        root.AddThemeConstantOverride("separation", 24);
        margin.AddChild(root);

        // Hero column
        var heroColumn = new VBoxContainer();
        root.AddChild(heroColumn);

        heroColumn.AddChild(new Label { Text = "Equipment" });
        heroColumn.AddChild(Configure(new EquipmentView { Container = _hero["equipment"], Columns = 5, TooltipExtra = SellInfo }));

        heroColumn.AddChild(new Label { Text = "Backpack" });
        heroColumn.AddChild(Configure(new GridView { Container = _hero["backpack"], TooltipExtra = SellInfo }));
        heroColumn.AddChild(new CapacityBar { Container = _hero["backpack"] });

        heroColumn.AddChild(new Label { Text = "Spellbook (learn up to 3)" });
        heroColumn.AddChild(Configure(new SlotListView { Container = _hero["spellbook"], TooltipExtra = SellInfo }));
        heroColumn.AddChild(new CapacityBar { Container = _hero["spellbook"] });

        // Merchant column
        var shopColumn = new VBoxContainer { CustomMinimumSize = new Vector2(280, 0) };
        shopColumn.AddThemeConstantOverride("separation", 8);
        root.AddChild(shopColumn);

        shopColumn.AddChild(new Label { Text = "Merchant (drop your items here to sell)" });
        var shopView = Configure(new SlotListView { Container = _shop.Stock, TooltipExtra = (d, s) => $"Buy for {_shop.BuyPrice(d, 1, s)} {_shop.Currency}" });
        shopColumn.AddChild(shopView);

        _gold.Text = GoldText();
        shopColumn.AddChild(_gold);
        _heroNode.WalletChanged += (_, _) => _gold.Text = GoldText();

        var loot = new Button { Text = "Pick up random loot" };
        loot.Pressed += PickUpLoot;
        var save = new Button { Text = "Save" };
        save.Pressed += Save;
        var load = new Button { Text = "Load" };
        load.Pressed += Load;
        var buttons = new HBoxContainer();
        buttons.AddChild(loot); buttons.AddChild(save); buttons.AddChild(load);
        shopColumn.AddChild(buttons);
        shopColumn.AddChild(_status);
    }

    private T Configure<T>(T view) where T : ContainerView
    {
        view.Router = _router;
        return view;
    }

    private string SellInfo(ItemDefinition def, ItemStack stack) =>
        $"Sells for {_shop.SellPrice(def, 1, stack)} {_shop.Currency}";

    private string GoldText() => $"Gold: {_hero.Wallet.Get("gold")}";

    private void SetStatus(string text) => _status.Text = text;

    private void PickUpLoot()
    {
        var candidates = _catalog.All.Where(d => !d.HasTag("spell")).ToList();
        var def = candidates[_random.Next(candidates.Count)];
        int quantity = def.IsStackable ? _random.Next(1, 6) : 1;
        var result = InventoryOps.TryAdd(_hero["backpack"], def.Id, quantity);
        SetStatus(result.Ok ? $"Found {quantity} x {def.Name}." : $"Cannot pick up {def.Name}: {result.Detail}");
    }

    private void Save()
    {
        try
        {
            _store.SaveInventory(_hero);
            SetStatus($"Saved to {_store.PathFor(SaveKey)}");
        }
        catch (Exception ex) { SetStatus("Save failed: " + ex.Message); }
    }

    private void Load()
    {
        try
        {
            var report = _store.LoadInto(_hero);
            if (report == null) SetStatus("No save found.");
            else SetStatus(report.Clean ? "Loaded." : "Loaded with problems: " + report);
            _gold.Text = GoldText();
        }
        catch (Exception ex) { SetStatus("Load failed: " + ex.Message); }
    }
}
