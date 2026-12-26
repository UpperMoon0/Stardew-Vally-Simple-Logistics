using Microsoft.Xna.Framework;

namespace NsTut.Automation;

internal static class MarkerChecks
{
    internal static void Run(Action<string, bool> check)
    {
        var rule = new Rule(1, false, new[] { "(O)382" });
        var closed = Ports.Shut with { Rules = new Routing().Set(Side.South, rule).Set(Side.West, rule) };
        var removed = closed.Unplug(Side.South);
        check("manual closure survives removal but its old filter does not",
            removed.South == Port.Closed && removed.Rules.South == default && removed.Rules.West == rule
            && removed.Set(Side.South, Port.Auto).Rules.South == default);

        var pixels = new Color[512];
        for (int y = 9; y < 27; y++)
        for (int x = 3; x < 14; x++) pixels[y * 16 + x] = Color.White;
        pixels[31 * 16 + 7] = Color.White;
        pixels[24 * 16] = pixels[25 * 16] = new Color(0,0,0,60);
        var measured = ConnectorProfile.Measure(pixels);
        check("ignore shadows and flecks, measure asymmetry and overhang",
            measured == new ConnectorProfile(-24,12,24,16));
        check("transparent sprite falls back", ConnectorProfile.Measure(new Color[512]) == ConnectorProfile.Default);
        check("partial override keeps measured faces and bounds bad values",
            measured.Apply(new ConnectorOverride { Left = 8, Right = 99, Top = -50 })
                == new ConnectorProfile(-32,32,24,8));

        foreach (var side in Ports.Sides)
        foreach (var mode in new[] { Port.Pull, Port.Both, Port.Auto })
        foreach (int inset in new[] { 0, 4, 12, 24, 32 })
        {
            var profile = new ConnectorProfile(inset,inset,inset,inset);
            var (tube, marker, offset) = PipeArt.Connection(side,mode,profile,Ports.Shut.Set(side,mode));
            var (dx, dy) = Pipe.Offset(side);
            var expected = new Vector2(32) + new Vector2(dx,dy) * (32 + inset);
            var markerTip = offset + new Vector2(marker.Width * 2 * (1 + dx), marker.Height * 2 * (1 + dy));
            var tubeTip = new Vector2(tube.X + tube.Width * (1 + dx) / 2, tube.Y + tube.Height * (1 + dy) / 2);
            if (markerTip != expected || tubeTip != expected)
                throw new Exception($"Disconnected {side} {mode} at {inset}");
        }
        check("tube and head share one contact for every face and mode", true);
        foreach (var side in Ports.Sides)
        for (int distance = 1; distance <= Network.Reach; distance++)
        {
            var (dx, dy) = Pipe.Offset(side);
            var axis = new Vector2(dx, dy);
            var pot = new Vector2(0, 8);
            var pipe = pot - distance * axis;
            var bank = new Vector2(32, -42);
            var high = PipeArt.PotTube(side, pipe, pot, bank, Math.PI * 750, ConnectorProfile.Pot);
            var low = PipeArt.PotTube(side, pipe, pot, bank, Math.PI * 250, ConnectorProfile.Pot);
            var forward = new Vector2(-MathF.Sin(high.Rotation), MathF.Cos(high.Rotation));
            check($"pot fitting follows shore and bob {side} at {distance}",
                low.Rim - high.Rim == new Vector2(0,16)
                && high.Rim == pot * 64 + bank + new Vector2(32) - axis * (side == Side.North ? 16 : 24)
                && Vector2.Distance(forward, Vector2.Normalize(high.Rim - high.Start)) < .00001f);
        }
        var building = new FarmPort { Anchor = new Vector2(3, 4) };
        var edges = new[] { (Vector2.Zero, Ports.Shut.Set(Side.East, Port.Pull)),
            (new Vector2(0,1), Ports.Shut.Set(Side.East, Port.Both)) };
        foreach (var order in new[] { edges, edges.Reverse().ToArray() })
        {
            var map = new Network(order, tile => tile.X == 1 ? building : null);
            check("one shared building outlet prefers Both regardless of scan order",
                map.Outlets.Count == 1 && map.Outlets[building.Anchor] == (new Vector2(0,1), Side.East, Port.Both)
                && map.Visible[Vector2.Zero].East == Port.Pull);
        }

        var sheet = PipeArt.Build();
        foreach (var profile in new[] { measured, ConnectorProfile.Flush })
        foreach (bool bridge in new[] { false, true })
        foreach (int mask in Enumerable.Range(0, 8))
        {
            var visible = new Ports((mask & 1) != 0 ? Port.Link : Port.Closed,
                (mask & 2) != 0 ? Port.Link : Port.Closed, Port.Pull,
                (mask & 4) != 0 ? Port.Link : Port.Closed, bridge);
            var (_, source, offset) = PipeArt.Connection(Side.South, Port.Pull, profile, visible);
            if (!bridge && mask < 2 && offset.Y + 16 != 64 + profile.Top)
                throw new Exception("Straight pipe missed machine overhang");
            int engraving = 0;
            for (int y = 0; y < source.Height; y++)
            for (int x = 0; x < source.Width; x++)
            {
                var ink = sheet[(source.Y + y) * PipeArt.Width + source.X + x];
                if (ink.A == 0) continue;
                var top = offset.Y + y * 4;
                if ((bridge || mask >= 2) && top < 48)
                    throw new Exception("South collar overlaps the other pipe");
                if (ink == new Color(91, 42, 39)) engraving++;
            }
            if (engraving != 4) throw new Exception("Missing Pull chevron");
        }
        check("south fittings stay visible and clear of horizontal runs across all layouts", true);
    }
}
