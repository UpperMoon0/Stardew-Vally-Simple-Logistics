using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

public sealed class ModEntry : Mod
{
    private const string PullKey = "NsTut.Automation/Pull";
    private const string OutputKey = "NsTut.Automation/Output";

    private const string PortsKey = "NsTut.Automation/Ports";
    private static readonly ConditionalWeakTable<GameLocation, Layout> Layouts = new();

    private sealed class Layout
    {
        public Network? Map;
        public readonly Network.Rotation Rotation = new();
        public readonly Dictionary<Vector2, List<(Pipe Flow, long Start, int Duration)>> Pulses = new();

        public void Reset()
        {
            Map = null;
            Pulses.Clear();
        }

        public void Animate(List<Network.Hop> path)
        {
            long start = Environment.TickCount64;
            int duration = Math.Clamp(2400 / path.Count, 60, PipeArt.PulseMilliseconds);
            foreach (var hop in path)
            {
                if (!Pulses.TryGetValue(hop.Tile, out var events)) Pulses[hop.Tile] = events = new();
                events.Add((hop.Flow, start, duration));
                start += duration;
            }
        }
    }

    private static Network Scan(GameLocation location) => new(
        location.Objects.Pairs.Where(pair => IsPipe(pair.Value)).Select(pair => (pair.Key, Settings(pair.Value))),
        tile => location.Objects.TryGetValue(tile, out var obj) ? obj : null);

    private static Texture2D? sheet;

    public override void Entry(IModHelper helper)
    {
        helper.Events.Content.AssetRequested += PipeAssets.Request;
        helper.Events.Content.AssetsInvalidated += (_, e) =>
        {
            if (e.NamesWithoutLocale.Any(name => name.IsEquivalentTo(PipeAssets.Texture)))
                sheet = null;
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Layouts.Clear();
        helper.Events.World.ObjectListChanged += (_, e) =>
        {
            if (Layouts.TryGetValue(e.Location, out var layout)) layout.Reset();
        };
        var draw = AccessTools.Method(typeof(Placed), nameof(Placed.draw),
            new[] { typeof(SpriteBatch), typeof(int), typeof(int), typeof(float) });
        new Harmony(ModManifest.UniqueID).Patch(draw,
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(DrawPipe)));
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (!Context.IsMultiplayer && !Game1.player.craftingRecipes.ContainsKey(PipeAssets.Id))
                Game1.player.craftingRecipes.Add(PipeAssets.Id, 0);
        };
        helper.Events.Input.ButtonPressed += Configure;
        helper.Events.GameLoop.TimeChanged += Tick;
    }

    private static bool IsPipe(Placed obj) => obj.QualifiedItemId == "(BC)" + PipeAssets.Id;

    private static Ports Settings(Placed obj)
    {
        obj.modData.TryGetValue(PortsKey, out var data);
        obj.modData.TryGetValue(PullKey, out var pull);
        obj.modData.TryGetValue(OutputKey, out var output);
        return Ports.Read(data, pull, output);
    }

    // Only replace the placed pipe. Vanilla still draws inventory and placement previews.
    private static bool DrawPipe(Placed __instance, SpriteBatch __0, int __1, int __2, float __3)
    {
        if (__instance.ItemId != PipeAssets.Id || Context.IsMultiplayer || __instance.Location is not { } location)
            return true;

        var tile = new Vector2(__1, __2);
        var layout = Layouts.GetOrCreateValue(location);
        var map = layout.Map ??= Scan(location);
        if (!map.Visible.TryGetValue(tile, out var visible)) return true;
        sheet ??= Game1.content.Load<Texture2D>(PipeAssets.Texture);
        var position = Game1.GlobalToLocal(Game1.viewport, tile * 64);
        float depth = Math.Max(0, ((__2 + 1) * 64 - 24) / 10000f) + __1 * 0.00001f;
        bool hover = Context.IsPlayerFree && Game1.currentCursorTile == tile;
        var shape = PipeArt.Shape(visible);
        __0.Draw(sheet, position, shape, Color.White * __3, 0f, Vector2.Zero, 4f, SpriteEffects.None, depth);
        if (hover)
            foreach (Side side in Ports.Sides)
                if (visible[side] is Port.Pull or Port.Send)
                    __0.Draw(sheet, position, PipeArt.Arrow(side, visible[side]), Color.White * __3,
                        0f, Vector2.Zero, 4f, SpriteEffects.None, depth + .000001f);

        if (layout.Pulses.TryGetValue(tile, out var pulses))
        {
            long now = Environment.TickCount64;
            foreach (var pulse in pulses)
            {
                long age = now - pulse.Start;
                if (age < 0 || age >= pulse.Duration) continue;
                var bead = PipeArt.PulsePoint(pulse.Flow, (float)age / pulse.Duration, visible);
                if (visible.Bridge && (pulse.Flow.Pull is Side.North or Side.South) && Math.Abs(bead.Y - 6) < 4)
                    continue;
                var center = position + bead * 4;
                __0.Draw(Game1.staminaRect, new Rectangle((int)center.X - 5, (int)center.Y - 5, 10, 10),
                    null, new Color(30, 198, 172) * __3, 0f, Vector2.Zero, SpriteEffects.None, depth + .000002f);
                __0.Draw(Game1.staminaRect, new Rectangle((int)center.X - 3, (int)center.Y - 3, 6, 6),
                    null, new Color(208, 255, 242) * __3, 0f, Vector2.Zero, SpriteEffects.None, depth + .000003f);
            }
        }
        return false;
    }

    private void Configure(object? sender, ButtonPressedEventArgs e)
    {
        if (e.Button != SButton.MouseRight
            || !Context.IsPlayerFree || Context.IsMultiplayer)
            return;
        if (!Game1.currentLocation.Objects.TryGetValue(e.Cursor.GrabTile, out var obj) || !IsPipe(obj))
            return;

        Helper.Input.Suppress(e.Button);
        Game1.activeClickableMenu = new PipeMenu(Settings(obj), pipe =>
        {
            obj.modData[PortsKey] = pipe.Encode();
            Layouts.GetOrCreateValue(Game1.currentLocation).Reset();
        });
    }

    private static void Tick(object? sender, TimeChangedEventArgs e)
    {
        if (!Context.IsWorldReady || Context.IsMultiplayer || !Context.IsMainPlayer)
            return;

        Utility.ForEachLocation(location =>
        {
            var layout = Layouts.GetOrCreateValue(location);
            layout.Pulses.Clear();
            // A placement or removal can precede SMAPI's change event in the same tick.
            var map = layout.Map = Scan(location);
            map.Run(layout.Rotation, location == Game1.currentLocation ? layout.Animate : null);
            return true;
        });
    }
}
