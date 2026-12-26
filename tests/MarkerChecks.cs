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

        foreach (var mode in new[] { Port.Pull, Port.Both })
        {
            Vector2 Offset(Side side, string id, bool tapper = false) =>
                PipeArt.PullFitting(side, Ports.Shut.Set(side, mode), false, 0f, "(BC)" + id, tapper).Offset;
            check($"{mode} follows machine recesses",
                Offset(Side.North, "211").Y == -20 && Offset(Side.North, "114").Y == -12
                && Offset(Side.North, "20").Y == -12 && Offset(Side.East, "17").X == 8
                && Offset(Side.West, "17").X == -8 && Offset(Side.North, "17").Y == 0
                && Offset(Side.East, "105", true).X == 12 && Offset(Side.West, "264", true).X == -8
                && Offset(Side.North, "264", true).Y == -8 && Offset(Side.North, "105", true).Y == -12);
        }
        foreach (var side in Ports.Sides)
        for (int distance = 1; distance <= Network.Reach; distance++)
        {
            var (dx, dy) = Pipe.Offset(side);
            var axis = new Vector2(dx, dy);
            var pot = new Vector2(0, 8);
            var pipe = pot - distance * axis;
            var bank = new Vector2(32, -42);
            var high = PipeArt.PotTube(side, pipe, pot, bank, Math.PI * 750);
            var low = PipeArt.PotTube(side, pipe, pot, bank, Math.PI * 250);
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
        const float depth = 4f / 20000f;
        foreach (bool chest in new[] { false, true })
        foreach (bool bridge in new[] { false, true })
        foreach (int mask in Enumerable.Range(0, 8))
        {
            var visible = new Ports((mask & 1) != 0 ? Port.Link : Port.Closed,
                (mask & 2) != 0 ? Port.Link : Port.Closed, Port.Pull,
                (mask & 4) != 0 ? Port.Link : Port.Closed, bridge);
            var (source, offset, z) = PipeArt.PullFitting(Side.South, visible, chest, depth);
            int engraving = 0;
            for (int y = 0; y < source.Height; y++)
            for (int x = 0; x < source.Width; x++)
            {
                var ink = sheet[(source.Y + y) * PipeArt.Width + source.X + x];
                if (ink.A == 0) continue;
                var top = offset.Y + y * 4;
                if ((bridge || mask >= 2) && top < 48)
                    throw new Exception("South collar overlaps the other pipe");
                if (top >= (chest ? 40 : 12) && z <= 128f / 20000f)
                    throw new Exception("South collar hidden under endpoint");
                if (ink == new Color(91, 42, 39)) engraving++;
            }
            if (engraving != 4) throw new Exception("Missing Pull chevron");
        }
        check("south fittings stay visible and clear of horizontal runs across all layouts", true);
    }
}
