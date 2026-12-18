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
