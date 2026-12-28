using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

internal static class StationArt
{
    private static readonly Dictionary<(string Id, int Index, int Frame, int Lid), ConnectorProfile> Profiles = new();
    private static Dictionary<string, ConnectorOverride> overrides = new();
    private static IMonitor monitor = null!;

    internal static void Configure(ModConfig config, IMonitor log)
    {
        monitor = log;
        overrides = config.ConnectorOverrides ?? new();
        Clear();
    }

    internal static void Clear() => Profiles.Clear();

    internal static ConnectorProfile Special(string key, ConnectorProfile fallback) =>
        fallback.Apply(overrides.GetValueOrDefault(key));

    internal static ConnectorProfile For(Placed station)
    {
        if (station is FarmPort building) return Special("Building/" + building.Label, new ConnectorProfile(32, 32, 32, 32));
        string id = station.QualifiedItemId;
        int frame = station is Chest ? 0 : station is WoodChipper ? (station.readyForHarvest.Value ? 1 : 0)
            : station.showNextIndex.Value ? 1 : 0;
        if (station.heldObject.Value is { } egg && station.GetMachineData()?.IsIncubator == true)
            frame = FarmAnimal.GetAnimalDataFromEgg(egg, station.Location)?.IncubatorParentSheetOffset ?? 1;
        // Chest.draw composites a separate lid over the base. Anchor to the
        // closed silhouette so opening the lid never moves the pipe.
        int lid = station is Chest chest && chest.playerChest.Value ? chest.startingLidFrame.Value : 0;
        var key = (id, station.ParentSheetIndex, frame, lid);
        if (Profiles.TryGetValue(key, out var cached)) return cached;

        var profile = ConnectorProfile.Default;
        try
        {
            var data = ItemRegistry.GetData(id);
            if (data != null)
            {
                var texture = data.GetTexture();
                var rect = data.GetSourceRect(frame, station.ParentSheetIndex);
                if (texture.Format == SurfaceFormat.Color && rect.Width == 16 && rect.Height == 32
                    && texture.Bounds.Contains(rect))
                {
                    var pixels = new Color[512];
                    texture.GetData(0, rect, pixels, 0, pixels.Length);
                    if (lid > 0 && data.GetSourceRect(0, lid) is { Width: 16, Height: 32 } lidRect
                        && texture.Bounds.Contains(lidRect))
                    {
                        var overlay = new Color[pixels.Length];
                        texture.GetData(0, lidRect, overlay, 0, overlay.Length);
                        for (int i = 0; i < pixels.Length; i++)
                            if (overlay[i].A > pixels[i].A) pixels[i] = overlay[i];
                    }
                    profile = ConnectorProfile.Measure(pixels);
                }
            }
        }
        catch (Exception error)
        {
            // A pack with a custom sprite format must not break the draw loop.
            monitor.LogOnce($"Using default pipe fittings for {id}. {error.Message}", LogLevel.Warn);
        }
        return Profiles[key] = Special(id, profile);
    }

    // Keep the face visible over south-side overhangs and tree-mounted tappers.
    internal static float Front(Vector2 tile, bool tapper) =>
        Math.Max(0, ((tile.Y + 1) * 64 + (tapper ? 2 : -24)) / 10000f)
        + tile.X * (tapper ? .000001f : .00001f) + .00003f;
}
