using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Objects;
using StardewValley.Buildings;
using StardewValley.Mods;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

public sealed class ModEntry : Mod
{
    private const string PullKey = "NsTut.Automation/Pull";
    private const string OutputKey = "NsTut.Automation/Output";

    private const string ReceiveKey = "NsTut.Automation/ReceiveRules";
    private const string RulesKey = "NsTut.Automation/Rules";
    private const string PortsKey = "NsTut.Automation/Ports";
    private const string ShippingKey = "NsTut.Automation/Shipping/";
    private const string RevisionKey = "NsTut.Automation/Revision";
    private const string Guard = "Guard/1", Ready = "Ready/1";
    private const string Edit = "Edit/1", Conflict = "Conflict/1", Flow = "Flow/1";
    private static readonly PerScreen<ConditionalWeakTable<GameLocation, Layout>> Views = new(() => new());
    private static ConditionalWeakTable<GameLocation, Layout> Layouts => Views.Value;

    private readonly HashSet<GameLocation> Active = new();
    private TransferClock clock = null!;
    private bool reindex;

    private static IMonitor log = null!;

    // Moving a building changes its tile fields without removing it from the location.
    // Keep only the few connected building types in each screen's snapshot.
    private readonly record struct Footprint(int X, int Y, int Width, int Height, bool Ready);
    private static readonly PerScreen<ConditionalWeakTable<GameLocation, Dictionary<Building, Footprint>>> Sites = new(() => new());

    private static void RefreshBuildings(GameLocation location, Layout layout)
    {
        var known = Sites.Value.GetOrCreateValue(location);
        bool changed = false;
        int present = 0;
        foreach (var building in location.buildings)
        {
            if (!FarmPort.Supported(building)) continue;
            present++;
            var current = new Footprint(building.tileX.Value, building.tileY.Value, building.tilesWide.Value,
                building.tilesHigh.Value, !building.isUnderConstruction());
            if (known.TryGetValue(building, out var old))
            {
                if (current == old) continue;
                Disconnect(old);
            }
            known[building] = current;
            changed = true;
        }
        if (present != known.Count)
        {
            foreach (var (building, old) in known)
            {
                if (location.buildings.Contains(building)) continue;
                Disconnect(old);
                known.Remove(building);
                changed = true;
            }
        }
        if (changed) layout.Reset();

        void Disconnect(Footprint old)
        {
            if (!Context.IsMainPlayer || !old.Ready) return;
            for (int x = 0; x < old.Width; x++)
            for (int y = 0; y < old.Height; y++)
                if (x == 0 || y == 0 || x == old.Width-1 || y == old.Height-1)
                    UnplugNeighbors(location, new Vector2(old.X + x, old.Y + y));
        }
    }

    internal static bool Water(GameLocation location, Vector2 tile) =>
        location.map != null && location.isWaterTile((int)tile.X, (int)tile.Y);

    internal static Vector2 Neighbor(GameLocation location, Vector2 tile, Side side) =>
        Network.Neighbor(tile, side, pos => FarmPort.At(location, pos),
            pos => Water(location, pos));

    private static Network Scan(GameLocation location)
    {
        var network = new Network(
            location.Objects.Pairs.Where(pair => IsPipe(pair.Value)).Select(pair => (pair.Key, ConnectedSettings(location, pair.Key, pair.Value))),
            tile => FarmPort.At(location, tile), pos => Water(location, pos))
        {
            ReportFailure = (tile, error) => log.LogOnce(
                $"Transfer failed in {location.NameOrUniqueName} from {tile}. Skipping this source for this check. {error}",
                LogLevel.Error)
        };
        foreach (var (tile, obj) in location.Objects.Pairs)
            if (obj is Chest { QualifiedItemId: "(BC)275" } hopper
                && location.Objects.TryGetValue(tile + Vector2.UnitY, out var machine))
                network.RegisterHopper(tile, hopper, machine);
        return network;
    }

    private static Texture2D? sheet;

    private static bool AffectsLayout(GameLocation location, Vector2 tile, Placed obj)
    {
        if (IsPipe(obj) || Production.Endpoint(obj)) return true;
        // Placing or removing a non-endpoint on the bank can block a pot.
        foreach (var side in Ports.Sides)
        {
            var next = Network.Next(tile, side);
            if (location.Objects.TryGetValue(next, out var obj1) && obj1 is CrabPot) return true;
            if (location.Objects.TryGetValue(Network.Next(next,side), out var obj2) && obj2 is CrabPot) return true;
        }
        return false;
    }

    public override void Entry(IModHelper helper)
    {
        log = Monitor;
        var config = helper.ReadConfig<ModConfig>();
        clock = new TransferClock(config.TransferIntervalMs);
        config.TransferIntervalMs = clock.Interval;
        StationArt.Configure(config, Monitor);
        helper.WriteConfig(config);
        helper.Events.Content.AssetRequested += PipeAssets.Request;
        helper.Events.Content.AssetsInvalidated += (_, e) =>
        {
            StationArt.Clear();
            if (e.NamesWithoutLocale.Any(name => name.IsEquivalentTo(PipeAssets.Texture)))
                sheet = null;
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            Layouts.Clear();
            Sites.Value.Clear();
            StationArt.Clear();
            if (!Context.IsMainPlayer) return;
            Active.Clear();
            clock.Due(0, false);
        };
        helper.Events.GameLoop.DayStarted += (_, _) => { if (Context.IsMainPlayer) reindex = true; };
        helper.Events.World.LocationListChanged += (_, _) => { if (Context.IsMainPlayer) reindex = true; };
        helper.Events.World.BuildingListChanged += (_, e) =>
        {
            if (Layouts.TryGetValue(e.Location, out var view)) view.Reset();
            if (Context.IsMainPlayer) reindex = true;
        };
        helper.Events.Multiplayer.ModMessageReceived += Receive;
        helper.Events.Multiplayer.PeerDisconnected += (_, e) =>
        {
            if (!Context.IsMainPlayer) return;
            foreach (var room in Active)
                if (Layouts.TryGetValue(room, out var layout)) layout.Machines.Leave(e.Peer.PlayerID);
        };
        helper.Events.Player.Warped += (_, e) =>
        {
            if (!e.IsLocalPlayer) return;
            if (!Context.IsMainPlayer) Layouts.Clear();
            else if (e.NewLocation is StardewValley.Locations.FarmHouse or StardewValley.Locations.IslandFarmHouse)
                Layouts.GetOrCreateValue(e.NewLocation).Reset();
        };
        helper.Events.World.ChestInventoryChanged += (_, e) =>
        {
            if (Layouts.TryGetValue(e.Location, out var layout)) layout.Map?.Wake(e.Chest.TileLocation);
        };
        helper.Events.World.ObjectListChanged += (_, e) =>
        {
            if (!Context.IsWorldReady) return;
            if (!Context.IsMainPlayer)
            {
                if (Layouts.TryGetValue(e.Location, out var view)
                    && e.Added.Concat(e.Removed).Any(p => AffectsLayout(e.Location, p.Key, p.Value)))
                    view.Reset();
                return;
            }
            foreach (var pair in e.Added)
            {
                if (pair.Value is Chest && Production.Shipping(pair.Value))
                    pair.Value.modData[MiniBinKey] = Guid.NewGuid().ToString("N");
                if (IsPipe(pair.Value)) Stamp(pair.Value);
                // A moved machine must not inherit its old location's guard.
                else if (Production.Machine(pair.Value)) pair.Value.modData.Remove(MachineSync.Key);
            }
            foreach (var pair in e.Removed)
            {
                if (!Production.Endpoint(pair.Value)) continue;
                UnplugNeighbors(e.Location, pair.Key);
                if (pair.Value is CrabPot) UnplugShore(e.Location, pair.Key);
            }
            bool relevant = false;
            foreach (var pair in e.Added.Concat(e.Removed))
            {
                if (IsPipe(pair.Value) || (Active.Contains(e.Location) && AffectsLayout(e.Location, pair.Key, pair.Value)))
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
        // Vanilla harvest and insertion mutate the local farmer immediately.
        // A farmhand can still see a previous machine state after a host tick.
        foreach (var type in new[] { typeof(Placed), typeof(WoodChipper), typeof(CrabPot) })
        {
            harmony.Patch(AccessTools.DeclaredMethod(type, nameof(Placed.checkForAction)),
                prefix: new HarmonyMethod(typeof(ModEntry), nameof(AllowHarvest)));
            harmony.Patch(AccessTools.DeclaredMethod(type, nameof(Placed.performObjectDropInAction)),
                prefix: new HarmonyMethod(typeof(ModEntry), nameof(AllowInsertion)));
        }
        foreach (var type in new[] { typeof(Placed), typeof(Cask) })
            harmony.Patch(AccessTools.DeclaredMethod(type, nameof(Placed.performToolAction)),
                prefix: new HarmonyMethod(typeof(ModEntry), nameof(AllowTool)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(FishPond), nameof(FishPond.doAction)),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(AllowPond)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Building), nameof(Building.PerformBuildingChestAction)),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(AllowMill)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CrabPot), nameof(CrabPot.draw)),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(RefreshPot)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameLocation), nameof(GameLocation.draw), new[] { typeof(SpriteBatch) }),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(DrawDistant)));
        harmony.Patch(draw,
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(DrawPipe)));
        var menuDraw = AccessTools.Method(typeof(Placed), nameof(Placed.drawInMenu),
            new[] { typeof(SpriteBatch), typeof(Vector2), typeof(float), typeof(float), typeof(float),
                typeof(StackDrawType), typeof(Color), typeof(bool) });
        harmony.Patch(menuDraw, prefix: new HarmonyMethod(typeof(ModEntry), nameof(DrawIcon)));
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            Layouts.Clear();
            if (Context.IsMainPlayer) reindex = true;
            if (!Game1.player.craftingRecipes.ContainsKey(PipeAssets.Id))
                Game1.player.craftingRecipes.Add(PipeAssets.Id, 0);
        };
        helper.Events.Input.ButtonPressed += Configure;
        helper.Events.GameLoop.UpdateTicked += Tick;
    }

    // The pot's sprite index isn't a NetField. A remote screen can still
    // show a catch after the host has harvested and rebaited the pot.
    private static void RefreshPot(CrabPot __instance)
    {
        if (__instance.lidFlapping) return;
        if (__instance.heldObject.Value != null)
        {
            __instance.tileIndexToShow = 714;
            return;
        }
        __instance.tileIndexToShow = __instance.bait.Value == null ? 710 : 713;
        __instance.shakeTimer = 0;
        __instance.shake = Vector2.Zero;
    }

    private static bool AllowHarvest(Placed __instance, Farmer __0, bool __1)
    {
        if (__instance is CrabPot pot) RefreshPot(pot);
        if (__1 || Context.IsMainPlayer || __0 != Game1.player) return true;
        if (Production.Grabber(__instance)) return AllowManual(__instance, true);
        if (__instance is CrabPot && !__instance.readyForHarvest.Value)
            return AllowManual(__instance, false) && AllowManual(__instance, true);
        return !__instance.readyForHarvest.Value || AllowManual(__instance, true);
    }

    private static bool AllowInsertion(Placed __instance, bool __1, Farmer __2) =>
        __1 || Context.IsMainPlayer || __2 != Game1.player || AllowManual(__instance, false);

    private static bool AllowTool(Placed __instance, Tool __0) =>
        Context.IsMainPlayer || __0 == null || !__0.isHeavyHitter() || __0 is StardewValley.Tools.MeleeWeapon
        || __0.getLastFarmerToUse() != Game1.player
        || (AllowManual(__instance, true) && AllowManual(__instance, false));

    private static bool AllowManual(Placed machine, bool harvest)
    {
        if (!Context.IsWorldReady || !Production.Machine(machine) || machine.Location is not { } location)
            return true;
        return AllowManual(location, machine.TileLocation, machine.modData, harvest);
    }

    private static bool AllowPond(FishPond __instance, Farmer __1) =>
        Context.IsMainPlayer || __1 != Game1.player || __instance.output.Value == null
        || AllowBuilding(__instance, true);

    private static bool AllowMill(Building __instance, string __0, Farmer __1)
    {
        if (Context.IsMainPlayer || __1 != Game1.player || __instance.buildingType.Value != "Mill") return true;
        var recipe = __instance.GetData()?.ItemConversions?.FirstOrDefault();
        return recipe == null || (__0 != recipe.DestinationChest && __0 != recipe.SourceChest)
            || AllowBuilding(__instance, __0 == recipe.DestinationChest);
    }

    private static bool AllowBuilding(Building building, bool harvest) =>
        !Context.IsWorldReady || building.GetParentLocation() is not { } location
        || AllowManual(location, new Vector2(building.tileX.Value, building.tileY.Value), building.modData, harvest);

    private static bool AllowManual(GameLocation location, Vector2 tile, ModDataDictionary data, bool harvest)
    {
        var view = Layouts.GetOrCreateValue(location);
        RefreshView(view);
        var map = view.Map ??= ScanView(location, view);
        data.TryGetValue(MachineSync.Key, out var stamp);
        if (!MachineSync.Blocks(stamp, harvest) && !map.Automates(tile, harvest)) return true;
        long now = Environment.TickCount64;
        if (now >= view.NextNotice)
        {
            Game1.showRedMessage("Pipes are handling this machine. Close the pipe connection to use it by hand.");
            view.NextNotice = now + 2000;
        }
        return false;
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
        obj.modData.TryGetValue(ReceiveKey, out var secondary);
        return ((encoded != null && secondary != null) || data?.Contains('5') != true) && Routing.TryRead(encoded, out var rules)
            && Routing.TryRead(secondary, out var receive)
            ? Ports.Read(data, pull, output) with { Rules = rules, ReceiveRules = receive } : Ports.Shut;
    }

    // An Allow list for bait, storage or a different bin must never become a
    // sale instruction. Bind each side to the saved building identity.
    private const string MiniBinKey = "NsTut.Automation/MiniBin";
    private static Guid BinAt(GameLocation location, Vector2 tile, Side side)
    {
        var obj = FarmPort.At(location, Network.Next(tile, side));
        if (obj is FarmPort { Shipping: true } bin) return bin.BuildingId;
        if (obj is not Chest || !Production.Shipping(obj)) return Guid.Empty;
        if (obj.modData.TryGetValue(MiniBinKey, out var saved) && Guid.TryParseExact(saved, "N", out var id)
            && id != Guid.Empty) return id;
        if (!Context.IsMainPlayer) return Guid.Empty;
        id = Guid.NewGuid();
        obj.modData[MiniBinKey] = id.ToString("N");
        return id;
    }

    private static Guid[] ShippingBins(GameLocation location, Vector2 tile) =>
        Ports.Sides.Select(side => BinAt(location, tile, side)).ToArray();

    private static Ports ConnectedSettings(GameLocation location, Vector2 tile, Placed pipe)
    {
        var ports = Settings(pipe);
        foreach (var side in Ports.Sides)
        {
            var bin = BinAt(location, tile, side);
            pipe.modData.TryGetValue(ShippingKey + side, out var saved);
            if (bin == Guid.Empty ? saved != null : saved != bin.ToString("N"))
                ports = ports.Unplug(side);
        }
        return ports;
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

    // A pipe outside the viewport can change an on-screen junction. Read
    // actual replicated data, since object list events don't cover modData.
    private static Network ScanView(GameLocation location, Layout layout)
    {
        layout.RemoteModes = new();
        foreach (var pair in location.Objects.Pairs)
        {
            if (!IsPipe(pair.Value)) continue;
            pair.Value.modData.TryGetValue(PortsKey, out var modes);
            // A shipping allowlist can enable or remove the last valid destination
            // without changing the pipe's visual modes.
            pair.Value.modData.TryGetValue(RevisionKey, out var revision);
            layout.RemoteModes.Add((pair.Value, modes, revision));
        }
        return Scan(location);
    }

    private static void RefreshView(Layout layout)
    {
        if (layout.RemoteModes == null) return;
        foreach (var (pipe, cached, stamp) in layout.RemoteModes)
        {
            pipe.modData.TryGetValue(PortsKey, out var modes);
            pipe.modData.TryGetValue(RevisionKey, out var revision);
            if (cached == modes && stamp == revision) continue;
            layout.Reset();
            return;
        }
    }

    // Vanilla culls objects by origin tile. Complete only the extended runs
    // whose origin was skipped, in the same depth-sorted world batch.
    private static void DrawDistant(GameLocation __instance, SpriteBatch __0)
    {
        if (!Context.IsWorldReady || __instance.objects.Length == 0
            || Game1.eventUp && __instance.currentEvent?.showGroundObjects != true) return;
        var layout = Layouts.GetOrCreateValue(__instance);
        var map = layout.Map ??= Context.IsMainPlayer ? Scan(__instance) : ScanView(__instance, layout);
        var view = Game1.viewport;
        foreach (var origin in map.ExtendedOrigins)
        {
            if (origin.X >= view.X / 64 - 1 && origin.X <= (view.X + view.Width) / 64
                && origin.Y >= view.Y / 64 - 1 && origin.Y <= (view.Y + view.Height) / 64 + 2) continue;
            if (origin.X < view.X / 64 - 6 || origin.X > (view.X + view.Width) / 64 + 6
                || origin.Y < view.Y / 64 - 6 || origin.Y > (view.Y + view.Height) / 64 + 6) continue;
            if (__instance.Objects.TryGetValue(origin, out var pipe) && IsPipe(pipe))
                DrawPipe(pipe, __0, (int)origin.X, (int)origin.Y, 1f);
        }
    }

    // Only replace placed pipes. Vanilla still handles placement previews.
    private static bool DrawPipe(Placed __instance, SpriteBatch __0, int __1, int __2, float __3)
    {
        if (__instance.ItemId != PipeAssets.Id || __instance.Location is not { } location)
            return true;

        var tile = new Vector2(__1, __2);
        var layout = Layouts.GetOrCreateValue(location);
        var map = layout.Map ??= Context.IsMainPlayer ? Scan(location) : ScanView(location, layout);
        if (!map.Visible.TryGetValue(tile, out var visible)) return true;
        sheet ??= Game1.content.Load<Texture2D>(PipeAssets.Texture);
        var position = Game1.GlobalToLocal(Game1.viewport, tile * 64);
        // Ground layer, above flooring and below characters.
        float depth = (__2 * 64 + 4) / 20000f;
        // A tall station below can cover even the opposite pipe mouth.
        // Lift the small markers only, keeping the walkable pipe on the ground.
        float markerFloor = depth + .000004f;
        var below = tile + Vector2.UnitY;
        if (location.Objects.TryGetValue(below, out var cover) && cover.bigCraftable.Value && !IsPipe(cover))
            markerFloor = Math.Max(markerFloor, StationArt.Front(below, cover.IsTapper()));
        bool hover = Context.IsPlayerFree && Game1.currentCursorTile == tile;
        int southTop = cover is not null && !IsPipe(cover) && PipeArt.HasSouthFitting(visible.South, hover)
            && (visible.South != Port.Auto || Production.CanLoad(cover)) ? StationArt.For(cover).Top : 0;
        var shape = PipeArt.Shape(visible);
        __0.Draw(sheet, position, shape, Color.White * __3, 0f, Vector2.Zero, 4f, SpriteEffects.None, depth);
        map.MissingPulls.TryGetValue(tile, out int missing);
        foreach (var side in Ports.Sides)
        {
            var mode = visible[side];
            var marker = PipeArt.Marker(side, mode, missing, hover);
            if (mode == Port.Link) continue;
            if (mode == Port.Closed)
            {
                if (marker.HasValue)
                {
                    var warning = side == Side.North ? new Vector2(0, PipeArt.NorthOffset(0, southTop)) : Vector2.Zero;
                    __0.Draw(sheet, position + warning, marker.Value, Color.White * __3, 0f, Vector2.Zero,
                        4f, SpriteEffects.None, markerFloor);
                }
                continue;
            }
            if (map.Extensions.TryGetValue((tile,side), out var potTile)
                && location.Objects.TryGetValue(potTile, out var device) && device is CrabPot pot)
            {
                var bank = pot.directionOffset.Value;
                var (start, bend, exit, rim) = PipeArt.PotTube(side, tile, potTile, bank, pot.shake,
                    Game1.currentGameTime.TotalGameTime.TotalMilliseconds,
                    StationArt.Special(pot.QualifiedItemId, ConnectorProfile.Pot));
                void Sleeve(Vector2 from, Vector2 to, float layer)
                {
                    if (from == to) return;
                    bool vertical = from.X == to.X;
                    var origin = Vector2.Min(from, to) - (vertical ? new Vector2(32, 0) : new Vector2(0, 32));
                    var scale = vertical ? new Vector2(4, Math.Abs(to.Y - from.Y) / 16)
                        : new Vector2(Math.Abs(to.X - from.X) / 16, 4);
                    __0.Draw(sheet, Game1.GlobalToLocal(Game1.viewport, origin),
                        PipeArt.Straight(vertical ? Side.South : Side.East), Color.White * __3,
                        0f, Vector2.Zero, scale, SpriteEffects.None, layer);
                }
                var axis = PipeArt.Direction(side);
                if (bend == exit)
                    Sleeve(start, rim, depth);
                else
                {
                    Sleeve(start, bend + axis * 16, depth);
                    Sleeve(exit - axis * 16, rim, depth);
                    // Join the copper interiors over both 4px inner outlines.
                    var (a, b) = PipeArt.CrossSleeve(bend, exit);
                    Sleeve(a, b, depth + .000001f);
                }
                if (marker.HasValue)
                {
                    // Vanilla draws the moving water lip in front of the pot.
                    float front = (potTile.Y * 64 + bank.Y + potTile.X % 4) / 9999f + .00001f;
                    __0.Draw(sheet, Game1.GlobalToLocal(Game1.viewport, rim), PipeArt.Arrow(side, mode),
                        Color.White * __3, 0f, new Vector2(8) + axis * 8, 4f, SpriteEffects.None, front);
                }
                continue;
            }
            var adjacent = Network.Next(tile, side);
            if (FarmPort.At(location, adjacent) is not { } target) continue;
            var profile = target is Chest && !location.Objects.ContainsKey(adjacent)
                ? StationArt.Special("KitchenFridge", ConnectorProfile.Flush) : StationArt.For(target);
            var (tube, source, offset) = PipeArt.Connection(side, mode, profile);
            if (tube.Width > 0 && tube.Height > 0)
            {
                tube.Offset((int)position.X, (int)position.Y);
                __0.Draw(sheet, tube, PipeArt.Straight(side), Color.White * __3,
                    0f, Vector2.Zero, SpriteEffects.None, depth);
            }
            // Tall lids cut through the curve of a two-way elbow. Carry the
            // incoming lane straight to the collar before the lid hides it.
            if (side == Side.South && profile.Top <= -32 && !visible.Bridge
                && visible.North == Port.Closed && (visible.West == Port.Closed) != (visible.East == Port.Closed))
            {
                var neck = new Rectangle((int)position.X + (visible.West == Port.Closed ? 32 : 0),
                    (int)position.Y - 4, 32, 64);
                __0.Draw(sheet, neck, PipeArt.Straight(Side.East), Color.White * __3,
                    0f, Vector2.Zero, SpriteEffects.None, depth + .000001f);
            }
            if (!marker.HasValue || mode == Port.Auto && !Production.CanLoad(target)) continue;
            if (mode is Port.Pull or Port.Both && target is FarmPort building
                && map.Outlets.TryGetValue(building.Anchor, out var outlet) && building.Outlet is { } output)
            {
                if (outlet.Pipe != tile || outlet.Side != side) continue;
                var lip = output * 64 + new Vector2(0, building.Pond ? 24 : 40);
                __0.Draw(sheet, Game1.GlobalToLocal(Game1.viewport, lip), PipeArt.Arrow(Side.North, outlet.Mode),
                    Color.White * __3, 0f, Vector2.Zero, 4f, SpriteEffects.None, ((output.Y + 1) * 64 + 2) / 10000f);
                continue;
            }
            if (side == Side.North) offset.Y = PipeArt.NorthOffset(offset.Y, southTop);
            // The animated lid must occlude the last row of its own fitting.
            // Other markers still need to clear unrelated sprites below them.
            float frontDepth = side == Side.South && target is Chest && profile.Top > -48 && location.Objects.ContainsKey(adjacent)
                ? depth + .000004f
                : Math.Max(markerFloor, StationArt.Front(adjacent, target is not FarmPort && target.IsTapper()));
            __0.Draw(sheet, position + offset, source, Color.White * __3,
                0f, Vector2.Zero, 4f, SpriteEffects.None, frontDepth);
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

    private static void Stamp(Placed obj) => obj.modData[RevisionKey] = Guid.NewGuid().ToString("N");

    private bool Apply(GameLocation location, PipeEdit edit)
    {
        if (!SaveEdit(location, edit)) return false;
        Layouts.GetOrCreateValue(location).Reset();
        Active.Add(location);
        return true;
    }

    private static bool SaveEdit(GameLocation location, PipeEdit edit)
    {
        var tile = new Vector2(edit.X, edit.Y);
        if (!location.Objects.TryGetValue(tile, out var obj) || !IsPipe(obj)
            || !obj.modData.TryGetValue(RevisionKey, out var revision)
            || !edit.TryApply(location.NameOrUniqueName, revision, out var ports)) return false;

        var bins = ShippingBins(location, tile);
        if (edit.ShippingBins is not { Length: 4 } || !bins.SequenceEqual(edit.ShippingBins)) return false;
        foreach (var side in Ports.Sides)
        {
            var bin = bins[(int)side - 1];
            if (bin == Guid.Empty) obj.modData.Remove(ShippingKey + side);
            else obj.modData[ShippingKey + side] = bin.ToString("N");
        }
        Store(obj, ports);
        return true;
    }

    private static void UnplugShore(GameLocation location, Vector2 removed)
    {
        foreach (var side in Ports.Sides)
        {
            var pos = removed;
            for (int distance = 1; distance <= Network.Reach; distance++)
            {
                pos = Network.Next(pos, Ports.Opposite(side));
                // An ordinary obstruction can hide an existing shoreline link.
                // A closer endpoint or pipe owns its own connection.
                if (FarmPort.At(location, pos) is not { } pipe || (!IsPipe(pipe) && !Production.Endpoint(pipe))) continue;
                if (distance > 1 && IsPipe(pipe) && (distance == 2 || Water(location, Network.Next(removed, Ports.Opposite(side)))))
                    Store(pipe, Settings(pipe).Unplug(side));
                break;
            }
        }
    }

    private static void UnplugNeighbors(GameLocation location, Vector2 removed)
    {
        foreach (var side in Ports.Sides)
        {
            var tile = Network.Next(removed, Ports.Opposite(side));
            if (!location.Objects.TryGetValue(tile, out var pipe) || !IsPipe(pipe)) continue;
            var before = Settings(pipe);
            var after = before.Unplug(side);
            if (after != before) Store(pipe, after);
            else Stamp(pipe); // Invalidate open editors even for a default Receive side.
        }
    }

    private static void RepairPulls(GameLocation location, Vector2 tile, Placed pipe)
    {
        var original = Settings(pipe);
        var ports = original;
        foreach (var side in Ports.Sides)
            if (ports[side] is Port.Pull or Port.Both && FarmPort.At(location, Neighbor(location, tile, side)) == null)
                ports = ports.Unplug(side);
        if (ports != original) Store(pipe, ports);
    }

    private static void Store(Placed obj, Ports ports)
    {
        obj.modData[ReceiveKey] = ports.ReceiveRules.Encode();
        obj.modData[RulesKey] = ports.Rules.Encode();
        obj.modData[PortsKey] = ports.Encode();
        Stamp(obj);
    }

    private static void Changed() =>
        Game1.showRedMessage("This pipe changed. Reopen it to edit the latest settings.");

    private bool Compatible(long playerId) =>
        Helper.Multiplayer.GetConnectedPlayer(playerId)?.GetMod(ModManifest.UniqueID)
            ?.Version.ToString() == ModManifest.Version.ToString();

    private void Configure(object? sender, ButtonPressedEventArgs e)
    {
        if (e.Button != SButton.MouseRight || !Context.IsPlayerFree) return;
        if (Game1.currentLocation is not { } location) return;
        var tile = e.Cursor.GrabTile;
        if (!location.Objects.TryGetValue(tile, out var obj) || !IsPipe(obj)) return;
        Helper.Input.Suppress(e.Button);
        if (!Context.IsMainPlayer && !Compatible(Game1.MasterPlayer.UniqueMultiplayerID))
        {
            Game1.showRedMessage("The host needs the same version of Simple Logistics.");
            return;
        }
        if (!obj.modData.TryGetValue(RevisionKey, out var revision))
        {
            Game1.showRedMessage("Waiting for this pipe to sync. Try again shortly.");
            return;
        }
        var bins = ShippingBins(location, tile);
        Game1.activeClickableMenu = PipeEditor.Create(location, tile, ConnectedSettings(location, tile, obj), pipe =>
        {
            var edit = new PipeEdit {
                Location = location.NameOrUniqueName, X = (int)tile.X, Y = (int)tile.Y,
                Revision = revision, ShippingBins = bins, Modes = pipe.Encode(), Rules = pipe.Rules.Encode(), ReceiveRules = pipe.ReceiveRules.Encode()
            };
            if (Game1.currentLocation != location) Changed();
            else if (!Context.IsMainPlayer)
                Send(edit, Edit, new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            else if (!Apply(location, edit)) Changed();
        });
    }

    private void Send<T>(T value, string type, long[] players) =>
        Helper.Multiplayer.SendMessage(value, type, new[] { ModManifest.UniqueID }, players);

    private void Receive(object? sender, ModMessageReceivedEventArgs e)
    {
        if (!Context.IsWorldReady || e.FromModID != ModManifest.UniqueID) return;
        if (Context.IsMainPlayer)
        {
            if (e.Type != Edit && e.Type != Ready) return;
            var farmer = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == e.FromPlayerID);
            if (farmer?.currentLocation is not { } location) return;
            if (e.Type == Ready)
            {
                if (Layouts.TryGetValue(location, out var layout))
                    layout.Machines.Confirm(e.FromPlayerID, e.ReadAs<string[]>());
                return;
            }
            if (!Compatible(e.FromPlayerID)
                || e.ReadAs<PipeEdit>() is not { } edit || !Apply(location, edit))
                Send(true, Conflict, new[] { e.FromPlayerID });
            return;
        }
        if (e.FromPlayerID != Game1.MasterPlayer.UniqueMultiplayerID) return;
        if (e.Type == Guard)
        {
            var request = e.ReadAs<MachineSync.Request>();
            var room = Game1.currentLocation;
            if (room is null || request?.Location != room.NameOrUniqueName || request.Entries is not { Count: <= 128 }) return;
            Layouts.GetOrCreateValue(room).Replies.Observe(request, Game1.ticks, MatchesGuard);
            return;
        }
        if (e.Type == Conflict) Changed();
        if (e.Type == Flow && Game1.currentLocation is { } destination)
        {
            e.ReadAs<PulseBatch>()?.Play(destination.NameOrUniqueName, Layouts.GetOrCreateValue(destination).Animate);
        }
    }

    private static bool MatchesGuard(MachineSync.Entry entry)
    {
        if (Game1.currentLocation is not { } location) return false;
        var tile = new Vector2(entry.X, entry.Y);
        var endpoint = FarmPort.At(location, tile);
        if (endpoint is FarmPort { MenuOpen: true } || endpoint != null && Production.Grabber(endpoint)
            && Production.Busy(endpoint)) return false;
        var data = location.Objects.TryGetValue(tile, out var machine) ? machine.modData : location.getBuildingAt(tile)?.modData;
        return data?.TryGetValue(MachineSync.Key, out var stamp) == true && stamp == entry.Stamp;
    }

    private void ConfirmGuards(string[] stamps) => Send(stamps, Ready, new[] { Game1.MasterPlayer.UniqueMultiplayerID });

    private static void SyncMachines(GameLocation location, Layout layout, Network map)
    {
        var current = new HashSet<Vector2>();
        foreach (var (tile, machine) in location.Objects.Pairs)
            if (Production.Machine(machine)) Sync(tile, machine.modData);
        foreach (var building in location.buildings)
            if (FarmPort.Supported(building) && building is not ShippingBin)
                Sync(new Vector2(building.tileX.Value, building.tileY.Value), building.modData);

        void Sync(Vector2 tile, ModDataDictionary data)
        {
            var load = map.Automates(tile, false);
            var harvest = map.Automates(tile, true);
            if (!load && !harvest)
            {
                data.Remove(MachineSync.Key);
                return;
            }
            current.Add(tile);
            char role = load ? harvest ? 'B' : 'L' : 'H';
            if (!data.TryGetValue(MachineSync.Key, out var stamp) || stamp.Length != 33 || stamp[0] != role)
                data[MachineSync.Key] = stamp = role + Guid.NewGuid().ToString("N");
            layout.Machines.Set(tile, stamp);
        }
        layout.Machines.Prune(current);
        map.PendingMachine = current.Count == 0 ? null : layout.Machines.Pending;
        layout.RefreshMachines = false;
    }

    private void RequestGuard(long player, MachineSync.Request request)
    {
        try { Send(request, Guard, new[] { player }); }
        catch (Exception error) { Monitor.LogOnce($"Will retry machine sync: {error}", LogLevel.Warn); }
    }

    private void RunLocation(GameLocation location, Layout layout, Network map, long now)
    {
        bool local = location == Game1.currentLocation;
        List<long>? viewers = null;
        Farmer? incompatible = null;
        if (Context.IsMultiplayer)
        {
            foreach (var farmer in location.farmers)
            {
                if (farmer == Game1.player) continue;
                if (Compatible(farmer.UniqueMultiplayerID)) (viewers ??= new()).Add(farmer.UniqueMultiplayerID);
                else incompatible = farmer;
            }
        }
        bool warned = layout.Machines.Incompatible;
        layout.Machines.Update(location.NameOrUniqueName, viewers, now, RequestGuard, incompatible != null);
        if (layout.Machines.Incompatible && !warned)
        {
            string message = $"Machine pipes paused in {location.NameOrUniqueName}. {incompatible!.Name} needs Simple Logistics {ModManifest.Version}.";
            Monitor.Log(message, LogLevel.Warn);
            Game1.showRedMessage(message);
        }
        if (viewers == null)
        {
            map.Run(layout.Rotation, local ? layout.Animate : null, now, clock.Interval);
            return;
        }
        PulseBatch? batch = null;
        map.Run(layout.Rotation, path =>
        {
            if (local) layout.Animate(path);
            (batch ??= new PulseBatch { Location = location.NameOrUniqueName }).Add(path);
        }, now, clock.Interval);
        if (batch?.Paths.Count > 0)
        {
            // A peer can leave after a transfer. Losing a cosmetic update
            // must never interrupt automation in other locations.
            try { Send(batch, Flow, viewers.ToArray()); }
            catch (Exception error) { Monitor.LogOnce($"Could not send pipe animation: {error}", LogLevel.Warn); }
        }
    }

    private void Tick(object? sender, UpdateTickedEventArgs e)
    {
        if (!Context.IsWorldReady) return;
        long now = Environment.TickCount64;
        // A split-screen warp can leave this screen between rooms while the world is ready.
        // Skip only its view, not the host's automation in other locations.
        var room = Game1.currentLocation;
        if (Layout.TryCurrent(Layouts, room, out var current))
        {
            if (!Context.IsMainPlayer)
            {
                if (e.IsMultipleOf(6))
                {
                    RefreshBuildings(room, current);
                    RefreshView(current);
                }
                if (current.Replies.Any)
                    current.Replies.Flush(room.NameOrUniqueName, Game1.ticks, MatchesGuard, ConfirmGuards);
            }
            current.Advance(now);
        }
        if (!Context.IsMainPlayer) return;
        if (reindex)
        {
            reindex = false;
            Active.Clear();
            Utility.ForEachLocation(location =>
            {
                bool found = location.buildings.Any(b => b.modData.ContainsKey(MachineSync.Key));
                foreach (var pair in location.Objects.Pairs)
                {
                    if (!IsPipe(pair.Value))
                    {
                        if (pair.Value.modData.ContainsKey(MachineSync.Key)) found = true;
                        continue;
                    }
                    // Repair orphaned pulls saved before endpoint removal was handled.
                    RepairPulls(location, pair.Key, pair.Value);
                    if (!pair.Value.modData.TryGetValue(RevisionKey, out var stamp) || !Guid.TryParseExact(stamp, "N", out _))
                        Stamp(pair.Value);
                    found = true;
                }
                if (found)
                {
                    Active.Add(location);
                    Layouts.GetOrCreateValue(location).Reset();
                }
                return true;
            });
        }

        if (!clock.Due(now, Active.Count > 0 && Game1.shouldTimePass())) return;
        foreach (var location in Active)
        {
            var layout = Layouts.GetOrCreateValue(location);
            RefreshBuildings(location, layout);
            var map = layout.Map ??= Scan(location);
            if (layout.RefreshMachines) SyncMachines(location, layout, map);
            if (map.Visible.Count == 0)
            {
                Active.Remove(location);
                continue;
            }
            RunLocation(location, layout, map, now);
        }
    }
}
