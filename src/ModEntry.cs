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

    private const string RulesKey = "NsTut.Automation/Rules";
    private const string PortsKey = "NsTut.Automation/Ports";
    private static readonly ConditionalWeakTable<GameLocation, Layout> Layouts = new();

    private static readonly HashSet<GameLocation> Active = new();
    private TransferClock clock = null!;
    private bool reindex;

    private sealed class Layout
    {
        public Network? Map;
        public readonly Network.Rotation Rotation = new();
        public readonly Dictionary<Vector2, List<(Pipe Flow, float Progress)>> Pulses = new();
        private readonly List<(List<Network.Hop> Path, long Start)> journeys = new();
        private readonly List<Vector2> lit = new();

        public void Reset()
        {
            Map = null;
            Pulses.Clear();
            journeys.Clear();
            lit.Clear();
        }

        public void Animate(List<Network.Hop> path)
        {
            if (journeys.Count < 256) journeys.Add((path, Environment.TickCount64));
        }

        // One bead per transfer, independent of route length. Reuse the per-tile lists.
        public void Advance(long now)
        {
            foreach (var tile in lit) Pulses[tile].Clear();
            lit.Clear();
            for (int i = journeys.Count - 1; i >= 0; i--)
            {
                var (path, start) = journeys[i];
                int duration = Math.Min(1200, 220 * path.Count);
                float progress = (now - start) / (float)duration;
                if (progress >= 1)
                {
                    journeys.RemoveAt(i);
                    continue;
                }
                float position = Math.Max(0, progress) * path.Count;
                var hop = path[Math.Min((int)position, path.Count - 1)];
                if (!Pulses.TryGetValue(hop.Tile, out var events)) Pulses[hop.Tile] = events = new();
                if (events.Count == 0) lit.Add(hop.Tile);
                events.Add((hop.Flow, position - (int)position));
            }
        }
    }

    private static Network Scan(GameLocation location) => new(
        location.Objects.Pairs.Where(pair => IsPipe(pair.Value)).Select(pair => (pair.Key, Settings(pair.Value))),
        tile => location.Objects.TryGetValue(tile, out var obj) ? obj : null);

    private static Texture2D? sheet;

    public override void Entry(IModHelper helper)
    {
        var config = helper.ReadConfig<ModConfig>();
        clock = new TransferClock(config.TransferIntervalMs);
        config.TransferIntervalMs = clock.Interval;
        helper.WriteConfig(config);
        helper.Events.Content.AssetRequested += PipeAssets.Request;
        helper.Events.Content.AssetsInvalidated += (_, e) =>
        {
            if (e.NamesWithoutLocale.Any(name => name.IsEquivalentTo(PipeAssets.Texture)))
                sheet = null;
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            Active.Clear();
            Layouts.Clear();
            clock.Due(0, false);
        };
        helper.Events.GameLoop.DayStarted += (_, _) => reindex = true;
        helper.Events.World.LocationListChanged += (_, _) => reindex = true;
        helper.Events.World.BuildingListChanged += (_, _) => reindex = true;
        helper.Events.World.ChestInventoryChanged += (_, e) =>
        {
            if (Layouts.TryGetValue(e.Location, out var layout)) layout.Map?.Wake(e.Chest.TileLocation);
        };
        helper.Events.World.ObjectListChanged += (_, e) =>
        {
            if (!Context.IsWorldReady || Context.IsMultiplayer) return;
            bool relevant = false;
            foreach (var pair in e.Added.Concat(e.Removed))
            {
                if (IsPipe(pair.Value) || (Active.Contains(e.Location) && Production.Endpoint(pair.Value)))
                {
                    relevant = true;
                    break;
                }
            }
            if (!relevant) return;
            Active.Add(e.Location);
            Layouts.GetOrCreateValue(e.Location).Reset();
        };
        var draw = AccessTools.Method(typeof(Placed), nameof(Placed.draw),
            new[] { typeof(SpriteBatch), typeof(int), typeof(int), typeof(float) });
        var harmony = new Harmony(ModManifest.UniqueID);
        harmony.Patch(AccessTools.Method(typeof(Placed), nameof(Placed.isPassable)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(WalkOverPipe)));
        harmony.Patch(draw,
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(DrawPipe)));
        var menuDraw = AccessTools.Method(typeof(Placed), nameof(Placed.drawInMenu),
            new[] { typeof(SpriteBatch), typeof(Vector2), typeof(float), typeof(float), typeof(float),
                typeof(StackDrawType), typeof(Color), typeof(bool) });
        harmony.Patch(menuDraw, prefix: new HarmonyMethod(typeof(ModEntry), nameof(DrawIcon)));
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            reindex = true;
            if (!Context.IsMultiplayer && !Game1.player.craftingRecipes.ContainsKey(PipeAssets.Id))
                Game1.player.craftingRecipes.Add(PipeAssets.Id, 0);
        };
        helper.Events.Input.ButtonPressed += Configure;
        helper.Events.GameLoop.UpdateTicked += Tick;
    }

    // Preserve the object's tile, interaction bounds and tool handling.
    private static void WalkOverPipe(Placed __instance, ref bool __result)
    {
        if (!__result && __instance.ItemId == PipeAssets.Id && IsPipe(__instance))
            __result = true;
    }

    private static bool IsPipe(Placed obj) => obj.QualifiedItemId == "(BC)" + PipeAssets.Id;

    internal static Ports Settings(Placed obj)
    {
        obj.modData.TryGetValue(PortsKey, out var data);
        obj.modData.TryGetValue(PullKey, out var pull);
        obj.modData.TryGetValue(OutputKey, out var output);
        obj.modData.TryGetValue(RulesKey, out var encoded);
        return Routing.TryRead(encoded, out var rules)
            ? Ports.Read(data, pull, output) with { Rules = rules } : Ports.Shut;
    }

    // Big craftables normally render a half-scale 16x32 cell. Use a square icon
    // for this item only, retaining the game's recipe fade and stack overlays.
    private static bool DrawIcon(Placed __instance, SpriteBatch __0, Vector2 __1, float __2,
        float __3, float __4, StackDrawType __5, Color __6)
    {
        if (__instance.ItemId != PipeAssets.Id || !IsPipe(__instance)) return true;
        float scale = __2, opacity = __3;
        __instance.AdjustMenuDrawForRecipes(ref opacity, ref scale);
        sheet ??= Game1.content.Load<Texture2D>(PipeAssets.Texture);
        __0.Draw(sheet, __1 + new Vector2(32), PipeArt.MenuIcon, __6 * opacity,
            0f, new Vector2(8), 4f * scale, SpriteEffects.None, __4);
        __instance.DrawMenuIcons(__0, __1, scale, opacity, __4, __5, __6);
        return false;
    }

    // Only replace placed pipes. Vanilla still handles placement previews.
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
        // Ground layer, above flooring and below characters, including the markers.
        float depth = (__2 * 64 + 4) / 20000f;
        bool hover = Context.IsPlayerFree && Game1.currentCursorTile == tile;
        var shape = PipeArt.Shape(visible);
        __0.Draw(sheet, position, shape, Color.White * __3, 0f, Vector2.Zero, 4f, SpriteEffects.None, depth);
        map.MissingPulls.TryGetValue(tile, out int missing);
        foreach (var side in Ports.Sides)
        {
            var marker = PipeArt.Marker(side, visible[side], missing, hover);
            if (marker.HasValue)
                __0.Draw(sheet, position, marker, Color.White * __3,
                    0f, Vector2.Zero, 4f, SpriteEffects.None, depth + .000004f);
        }

        if (layout.Pulses.TryGetValue(tile, out var pulses))
        {
            foreach (var pulse in pulses)
            {
                var bead = PipeArt.PulsePoint(pulse.Flow, pulse.Progress, visible);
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
        Game1.activeClickableMenu = PipeEditor.Create(Game1.currentLocation, e.Cursor.GrabTile, Settings(obj), pipe =>
        {
            obj.modData[RulesKey] = pipe.Rules.Encode();
            obj.modData[PortsKey] = pipe.Encode();
            Layouts.GetOrCreateValue(Game1.currentLocation).Reset();
        });
    }

    private void Tick(object? sender, UpdateTickedEventArgs e)
    {
        if (!Context.IsWorldReady || Context.IsMultiplayer || !Context.IsMainPlayer) return;
        if (reindex)
        {
            reindex = false;
            Active.Clear();
            Utility.ForEachLocation(location =>
            {
                if (location.Objects.Pairs.Any(pair => IsPipe(pair.Value)))
                {
                    Active.Add(location);
                    Layouts.GetOrCreateValue(location).Reset();
                }
                return true;
            });
        }

        long now = Environment.TickCount64;
        if (Layouts.TryGetValue(Game1.currentLocation, out var current)) current.Advance(now);
        if (!clock.Due(now, Active.Count > 0 && Game1.shouldTimePass())) return;
        foreach (var location in Active)
        {
            var layout = Layouts.GetOrCreateValue(location);
            var map = layout.Map ??= Scan(location);
            if (map.Visible.Count == 0)
            {
                Active.Remove(location);
                continue;
            }
            map.Run(layout.Rotation, location == Game1.currentLocation ? layout.Animate : null, now, clock.Interval);
        }
    }
}
