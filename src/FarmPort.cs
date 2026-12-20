using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

// A transient adapter, never placed or saved. The building owns every NetField
// and every item. All tiles in its footprint share one scheduler identity.
internal sealed class FarmPort : Placed
{
    private static readonly ConditionalWeakTable<Building, FarmPort> Ports = new();
    private readonly Building building;
    private readonly GameLocation location;
    private FarmPort(Building building, GameLocation location) => (this.building, this.location) = (building, location);
    internal Vector2 Anchor => new(building.tileX.Value, building.tileY.Value);
    internal Guid BuildingId => building.id.Value;
    internal bool Shipping => building is ShippingBin;
    internal bool Pond => building is FishPond;
    internal string Label => building.buildingType.Value;
    internal string Icon => Pond ? "(O)812" : Shipping ? "(BC)248" : "(O)246";
    internal static bool Supported(Building b) => b is FishPond or ShippingBin || b.buildingType.Value == "Mill";

    internal static Placed? At(GameLocation location, Vector2 tile)
    {
        if (location.Objects.TryGetValue(tile, out var item)) return item;
        if (location.getBuildingAt(tile) is not { } b || !Supported(b) || !b.occupiesTile(tile)
            || b.isUnderConstruction()) return null;
        if (Ports.TryGetValue(b, out var cached) && cached.location == location) return cached;
        Ports.Remove(b);
        var port = new FarmPort(b, location);
        Ports.Add(b, port);
        return port;
    }

    private Chest? MillChest(bool input)
    {
        if (building.buildingType.Value != "Mill" || building.GetData()?.ItemConversions?.FirstOrDefault() is not { } recipe)
            return null;
        return building.GetBuildingChest(input ? recipe.SourceChest : recipe.DestinationChest);
    }

    internal Chest? Output => MillChest(false);
    // Vanilla mill collection can open a grab menu without locking the chest.
    internal bool MenuOpen => Game1.activeClickableMenu is StardewValley.Menus.ItemGrabMenu menu
        && Output is { } output && ReferenceEquals(menu.ItemsToGrabMenu?.actualInventory, output.Items);
    internal bool Locked => MenuOpen || Output?.GetMutex().IsLocked() == true || MillChest(true)?.GetMutex().IsLocked() == true;
    internal Placed? Catch => (building as FishPond)?.output.Value as Placed;
    internal void Collected() => ((FishPond)building).output.Value = null;

    internal bool Deposit(Placed item, Rule receive)
    {
        if (Shipping)
        {
            // Never sell through a default connection, empty list or block list.
            if (!receive.HasFilter || receive.Exclude || !receive.Accepts(item.QualifiedItemId)
                || !item.canBeShipped() || location is not Farm farm) return false;
            var copy = item.getOne();
            var bin = farm.getShippingBin(Game1.MasterPlayer);
            if (farm.lastItemShipped is { } last && last.Stack < last.maximumStackSize()
                && last.canStackWith(copy) && bin.Contains(last)) last.Stack++;
            else
            {
                bin.Add(copy);
                farm.lastItemShipped = copy;
            }
            return true;
        }
        if (MillChest(true) is not { } input || building.GetItemConversionForItem(item, input)?.RequiredCount != 1)
            return false;
        return input.addItem(item.getOne()) == null;
    }

    internal static void RestartTapper(Placed machine, Placed product)
    {
        if (machine.IsTapper() && machine.Location?.terrainFeatures.TryGetValue(machine.TileLocation, out var feature) == true
            && feature is Tree tree) tree.UpdateTapperProduct(machine, product);
    }
}
