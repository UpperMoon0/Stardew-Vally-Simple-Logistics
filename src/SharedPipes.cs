using Microsoft.Xna.Framework;

namespace NsTut.Automation;

// A request describes a pipe, never the player who placed it or any inventory changes.
internal sealed class PipeEdit
{
    public string Location { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public string Revision { get; set; } = "";
    public string Modes { get; set; } = "";
    public string Rules { get; set; } = "";

    public bool TryApply(string location, string? revision, out Ports ports)
    {
        ports = Ports.Shut;
        if (Location != location || !Guid.TryParseExact(revision, "N", out _) || Revision != revision
            || Modes is not { Length: 5 } || Rules is not { Length: > 0 and <= 32768 }
            || !Routing.TryRead(Rules, out var rules)) return false;
        var parsed = Ports.Read(Modes, null, null);
        if (parsed.Encode() != Modes) return false;
        ports = parsed with { Rules = rules };
        return true;
    }
}

// Only send the starting tile and directions. The next inlet is always the
// previous outlet reversed. Visual traffic is bounded independently of transfers.
internal sealed class PulseBatch
{
    public string Location { get; set; } = "";
    public List<Trace> Paths { get; set; } = new();
    private int remaining = 4096;

    public sealed class Trace
    {
        public int X { get; set; }
        public int Y { get; set; }
        public string Directions { get; set; } = "";
    }

    public void Add(List<Network.Hop> path)
    {
        if (path.Count == 0 || path.Count > remaining || Paths.Count >= 64) return;
        remaining -= path.Count;
        Paths.Add(new Trace {
            X = (int)path[0].Tile.X, Y = (int)path[0].Tile.Y,
            Directions = string.Create(path.Count + 1, path, (chars, hops) =>
            {
                chars[0] = (char)('0' + (int)hops[0].Flow.Pull);
                for (int i = 0; i < hops.Count; i++)
                    chars[i+1] = (char)('0' + (int)hops[i].Flow.Output);
            })
        });
    }

    public void Play(string location, Action<List<Network.Hop>> animate)
    {
        if (Location != location || Paths is not { Count: <= 64 }) return;
        int budget = 4096;
        foreach (var trace in Paths)
        {
            if (trace?.Directions is not { Length: >= 2 } dirs || (budget -= dirs.Length - 1) < 0
                || dirs.Any(c => c is < '1' or > '4')) return;
            var path = new List<Network.Hop>(dirs.Length - 1);
            var tile = new Vector2(trace.X, trace.Y);
            var inlet = (Side)(dirs[0] - '0');
            for (int i = 1; i < dirs.Length; i++)
            {
                var outlet = (Side)(dirs[i] - '0');
                if (outlet == inlet) return;
                path.Add(new(tile, new Pipe(inlet, outlet)));
                tile = Network.Next(tile, outlet);
                inlet = Ports.Opposite(outlet);
            }
            animate(path);
        }
    }
}
