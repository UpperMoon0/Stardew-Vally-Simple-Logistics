using Microsoft.Xna.Framework;
using Placed = StardewValley.Object;
using StardewValley.Objects;

namespace NsTut.Automation;

internal sealed class Network
{
    internal readonly record struct Lane(Vector2 Tile, bool Vertical);
    internal readonly record struct Hop(Vector2 Tile, Pipe Flow);
    private readonly record struct End(Lane Lane, Side Side, Vector2 Tile, Placed Item);
    private sealed class Node
    {
        public readonly List<(Side Side, Lane Next)> Links = new();
        public readonly List<End> Inputs = new(), Outputs = new();
    }

    private readonly Dictionary<Lane, Node> nodes = new();
    internal readonly Dictionary<Vector2, Ports> Visible = new();

    public static Vector2 Next(Vector2 tile, Side side)
    {
        var (x, y) = Pipe.Offset(side);
        return tile + new Vector2(x, y);
    }

    private static Lane Channel(Vector2 tile, Ports ports, Side side) =>
        new(tile, ports.Bridge && (side == Side.North || side == Side.South));

    public Network(IEnumerable<(Vector2 Tile, Ports Ports)> pieces, Func<Vector2, Placed?> lookup)
    {
        var cells = pieces.ToDictionary(p => p.Tile, p => p.Ports);
        bool Has(Vector2 tile, Side side)
        {
            var next = Next(tile, side);
            var mode = cells[tile][side];
            return mode switch
            {
                Port.Pull or Port.Send => Production.Endpoint(lookup(next)),
                Port.Auto or Port.Link => cells.TryGetValue(next, out var peer)
                    && peer[Ports.Opposite(side)] is Port.Auto or Port.Link,
                _ => false
            };
        }

        bool Parallel(Vector2 a, Vector2 b, Side side)
        {
            // Don't join two neighboring through runs sideways. A forced link overrides this.
            Side cross = side is Side.North or Side.South ? Side.West : Side.North;
            Side other = Ports.Opposite(cross);
            bool left = Has(a, cross) && Has(b, cross);
            bool right = Has(a, other) && Has(b, other);
            if (left && right) return true;
            // Also protect a pair of loose ends running alongside each other.
            return (left || right) && !Has(a, Ports.Opposite(side)) && !Has(b, side)
                && cells.ContainsKey(Next(a, left ? cross : other))
                && cells.ContainsKey(Next(b, left ? cross : other));
        }

        foreach (var (tile, cell) in cells)
        {
            var visible = Ports.Shut with { Bridge = cell.Bridge };
            foreach (var side in Ports.Sides)
            {
                if (!Has(tile, side)) continue;
                var next = Next(tile, side);
                var lane = Channel(tile, cell, side);
                var mode = cell[side];
                if (!nodes.TryGetValue(lane, out var node)) nodes[lane] = node = new Node();
                if (mode is Port.Pull or Port.Send)
                {
                    var endpoint = new End(lane, side, next, lookup(next)!);
                    (mode == Port.Pull ? node.Inputs : node.Outputs).Add(endpoint);
                }
                else
                {
                    var peer = cells[next];
                    if (mode == Port.Auto && peer[Ports.Opposite(side)] == Port.Auto
                        && !peer.Bridge && !cell.Bridge && Parallel(tile, next, side))
                        continue;
                    node.Links.Add((side, Channel(next, peer, side)));
                    mode = Port.Link;
                }
                visible = visible.Set(side, mode);
            }
            Visible.Add(tile, visible);
        }
    }

    // Build components iteratively. A bridge contributes two independent vertices.
    public void Run(Rotation rotation, Action<List<Hop>>? pulse)
    {
        var seen = new HashSet<Lane>();
        foreach (var start in nodes.Keys)
        {
            if (!seen.Add(start)) continue;
            var pending = new Queue<Lane>();
            pending.Enqueue(start);
            var inputs = new List<End>();
            var outputs = new List<End>();
            while (pending.TryDequeue(out var lane))
            {
                var node = nodes[lane];
                inputs.AddRange(node.Inputs);
                outputs.AddRange(node.Outputs);
                foreach (var link in node.Links)
                    if (seen.Add(link.Next)) pending.Enqueue(link.Next);
            }
            if (inputs.Count == 0 || outputs.Count == 0) continue;
            var sources = Ordered(inputs);
            var pulling = sources.Select(s => s.Tile).ToHashSet();
            // A chest cannot feed itself through a loop. Machines may be fed and emptied.
            var targets = Ordered(outputs.Where(t => t.Item is not Chest || !pulling.Contains(t.Tile)));
            if (targets.Length == 0) continue;
            var key = sources[0].Lane;
            int first = rotation.First.GetValueOrDefault(key) % sources.Length;
            rotation.First[key] = (first + 1) % sources.Length;
            int cursor = rotation.Destination.GetValueOrDefault(key) % targets.Length;
            int moved = 0;
            for (int i = 0; i < sources.Length; i++)
            {
                var source = sources[(i + first) % sources.Length];
                for (int j = 0; j < targets.Length; j++)
                {
                    int index = (cursor + j) % targets.Length;
                    var target = targets[index];
                    if (!Production.TryMove(source.Item, target.Item)) continue;
                    cursor = (index + 1) % targets.Length;
                    pulse?.Invoke(Path(source, target));
                    moved++;
                    break;
                }
            }
            if (moved > 0) rotation.Destination[key] = cursor;
        }
    }

    private static End[] Ordered(IEnumerable<End> ends) => ends.OrderBy(e => e.Tile.Y).ThenBy(e => e.Tile.X)
        .ThenBy(e => e.Lane.Tile.Y).ThenBy(e => e.Lane.Tile.X).DistinctBy(e => e.Tile).ToArray();

    internal sealed class Rotation
    {
        internal readonly Dictionary<Lane, int> First = new(), Destination = new();
    }

    private List<Hop> Path(End source, End target)
    {
        var previous = new Dictionary<Lane, (Lane Parent, Side Exit)> { [source.Lane] = default };
        var queue = new Queue<Lane>();
        queue.Enqueue(source.Lane);
        while (!previous.ContainsKey(target.Lane) && queue.TryDequeue(out var lane))
            foreach (var link in nodes[lane].Links)
                if (previous.TryAdd(link.Next, (lane, link.Side))) queue.Enqueue(link.Next);

        var result = new List<Hop>();
        var current = target.Lane;
        var exit = target.Side;
        while (current != source.Lane)
        {
            var (parent, side) = previous[current];
            result.Add(new(current.Tile, new Pipe(Ports.Opposite(side), exit)));
            current = parent;
            exit = side;
        }
        result.Add(new(current.Tile, new Pipe(source.Side, exit)));
        result.Reverse();
        return result;
    }
}
