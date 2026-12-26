using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Objects;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

internal static class PipeEditor
{
    public static PipeMenu Create(GameLocation location, Vector2 tile, Ports ports, Action<Ports> save)
    {
        var icons = new Dictionary<string, Item>();
        var neighbors = new Dictionary<Side, string>();
        var pipeSides = new HashSet<Side>();
        var harvest = new HashSet<Side>();
        var receive = new HashSet<Side>();
        var samples = new List<string>();
        void Sample(Item? item)
        {
            if (item == null || !icons.TryAdd(item.QualifiedItemId, item)) return;
            samples.Add(item.QualifiedItemId);
        }
        foreach (var side in Ports.Sides)
        {
            if (FarmPort.At(location, ModEntry.Neighbor(location, tile, side)) is not { } obj) continue;
            if (obj is FarmPort port)
            {
                string key = "Building/" + port.Label;
                neighbors[side] = key;
                icons[key] = ItemRegistry.Create(port.Icon);
                Sample(port.Catch);
                if (port.Output is { } output)
                    foreach (var product in output.Items) Sample(product);
                continue;
            }
            if (obj.ItemId != PipeAssets.Id && !Production.Endpoint(obj)) continue;
            neighbors[side] = obj is Chest && !location.Objects.ContainsKey(Network.Next(tile, side))
                ? "(BC)216" : obj.QualifiedItemId;
            if (obj.ItemId == PipeAssets.Id) pipeSides.Add(side);
            else if (!Production.CanPull(obj)) receive.Add(side);
            else if (!Production.CanLoad(obj)) harvest.Add(side);
            if (Production.InventoryOf(obj) is { } chest)
            {
                foreach (var item in chest.GetItemsForPlayer()) Sample(item);
            }
            else Sample(obj.heldObject.Value);
        }
        foreach (var item in Game1.player.Items) Sample(item);
        foreach (var id in neighbors.Values)
            if (!icons.ContainsKey(id)) icons[id] = ItemRegistry.Create(id);
        foreach (var side in Ports.Sides)
            foreach (var id in (ports.Rules[side].Items ?? Array.Empty<string>()).Concat(ports.ReceiveRules[side].Items ?? Array.Empty<string>()))
                if (!icons.ContainsKey(id)) icons[id] = ItemRegistry.Create(id);

        var labels = new Dictionary<string,string>();
        string Label(string id)
        {
            if (id.StartsWith("Building/")) return id[9..];
            if (labels.TryGetValue(id, out var label)) return label;
            return labels[id] = icons.TryGetValue(id, out var icon) ? icon.DisplayName
                : ItemRegistry.GetData(id)?.DisplayName ?? id;
        }
        var atlas = Game1.content.Load<Texture2D>(PipeAssets.Texture);
        void DrawItem(SpriteBatch batch, string id, Rectangle slot)
        {
            var pos = new Vector2(slot.Center.X - 32, slot.Center.Y - 32);
            if (!icons.ContainsKey(id)) icons[id] = ItemRegistry.Create(id);
            icons[id].drawInMenu(batch, pos, slot.Width / 64f, 1f, .9f, StackDrawType.Hide);
        }
        // Parallel-run detection examines each neighbor and the tiles bordering it.
        // Snapshot that small area once, then preview edits with the real routing rules.
        var nearby = new Dictionary<Vector2, Ports>();
        foreach (var side in pipeSides)
        {
            var adjacent = Network.Next(tile, side);
            foreach (var key in Ports.Sides.Select(s => Network.Next(adjacent, s)).Append(adjacent))
                if (key != tile && location.Objects.TryGetValue(key, out var piece) && piece.ItemId == PipeAssets.Id)
                    nearby[key] = ModEntry.Settings(piece);
        }
        Ports Preview(Ports draft)
        {
            nearby[tile] = draft;
            var map = new Network(nearby.Select(p => (p.Key, p.Value)),
                pos => FarmPort.At(location, pos), pos => ModEntry.Water(location, pos));
            return map.Visible[tile];
        }

        return new PipeMenu(ports, save, neighbors, samples, Label, DrawItem,
            (batch, rect, shape) => batch.Draw(atlas, rect, PipeArt.Shape(shape), Color.White),
            () => Game1.objectData.Keys.Select(id => "(O)" + id)
                .Concat(Game1.bigCraftableData.Keys.Select(id => "(BC)" + id))
                .Concat(DataLoader.Trinkets(Game1.content).Keys.Select(id => "(TR)" + id)), pipeSides, Preview,
            // Stardew uses category -999 for breakable stones and other debris.
            id => ItemRegistry.GetData(id)?.Category == -999, harvest, receive);
    }
}
