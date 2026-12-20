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

    public Guid[] ShippingBins { get; set; } = new Guid[4];
    public string? ReceiveRules { get; set; }

    public bool TryApply(string location, string? revision, out Ports ports)
    {
        ports = Ports.Shut;
        if (Location != location || !Guid.TryParseExact(revision, "N", out _) || Revision != revision
            || Modes is not { Length: 5 } || Rules is not { Length: > 0 and <= 32768 }
            || !Routing.TryRead(Rules, out var rules) || ReceiveRules?.Length > 32768
            || !Routing.TryRead(ReceiveRules, out var receive)) return false;
        var parsed = Ports.Read(Modes, null, null);
        if (parsed.Encode() != Modes || (Modes.Contains('5') && ReceiveRules == null)) return false;
        ports = parsed with { Rules = rules, ReceiveRules = receive };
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

// A machine's active directions travel with its replicated inventory. A
// farmhand closing a local pipe must wait for the host to release that side.
internal sealed class MachineSync
{
    public const string Key = "NsTut.Automation/Machine";
    public sealed class Request
    {
        public string Location { get; set; } = "";
        public List<Entry> Entries { get; set; } = new();
    }

    public sealed class Entry
    {
        public int X { get; set; }
        public int Y { get; set; }
        public string Stamp { get; set; } = "";
    }

    public static bool Blocks(string? stamp, bool harvest) =>
        stamp is { Length: 33 } && (stamp[0] == 'B' || stamp[0] == (harvest ? 'H' : 'L'));

    private readonly Dictionary<Vector2, Entry> guards = new();
    private readonly Dictionary<long, HashSet<string>> waiting = new();
    private long retryAt;
    public bool Incompatible { get; private set; }

    public void Leave(long player) => waiting.Remove(player);

    public void Set(Vector2 tile, string? stamp)
    {
        if (guards.TryGetValue(tile, out var old))
        {
            if (old.Stamp == stamp) return;
            foreach (var pending in waiting.Values) pending.Remove(old.Stamp);
            guards.Remove(tile);
        }
        if (stamp == null) return;
        guards[tile] = new Entry { X = (int)tile.X, Y = (int)tile.Y, Stamp = stamp };
        foreach (var pending in waiting.Values) pending.Add(stamp);
        retryAt = 0;
    }

    public void Prune(HashSet<Vector2> current)
    {
        foreach (var tile in guards.Keys)
            if (!current.Contains(tile)) Set(tile, null);
    }

    public bool Pending(Vector2 tile)
    {
        if (!guards.TryGetValue(tile, out var entry)) return false;
        if (Incompatible) return true;
        foreach (var pending in waiting.Values)
            if (pending.Contains(entry.Stamp)) return true;
        return false;
    }

    public void Confirm(long player, string[] stamps)
    {
        if (waiting.TryGetValue(player, out var pending) && stamps is { Length: <= 128 })
            pending.ExceptWith(stamps);
    }

    public void Update(string location, List<long>? viewers, long now, Action<long, Request> send, bool incompatible = false)
    {
        Incompatible = incompatible && guards.Count > 0;
        if (viewers == null || guards.Count == 0)
        {
            waiting.Clear();
            return;
        }
        foreach (var player in waiting.Keys)
            if (!viewers.Contains(player)) waiting.Remove(player);
        foreach (var player in viewers)
            if (!waiting.ContainsKey(player))
            {
                waiting[player] = guards.Values.Select(e => e.Stamp).ToHashSet();
                retryAt = 0;
            }
        if (now < retryAt) return;
        retryAt = now + 500;
        foreach (var (player, pending) in waiting)
        {
            if (pending.Count == 0) continue;
            var request = new Request { Location = location };
            foreach (var guard in guards.Values)
            {
                if (!pending.Contains(guard.Stamp)) continue;
                request.Entries.Add(guard);
                if (request.Entries.Count < 128) continue;
                send(player, request);
                request = new Request { Location = location };
            }
            if (request.Entries.Count != 0) send(player, request);
        }
    }
}

// Vanilla location changes are broadcast every three game ticks. Let any
// last manual action flush before telling the host it may start transferring.
internal sealed class GuardReplies
{
    private readonly Queue<(int Seen, MachineSync.Request Request)> queue = new();

    public void Observe(MachineSync.Request request, int tick, Func<MachineSync.Entry, bool> matches)
    {
        request.Entries.RemoveAll(entry => !matches(entry));
        if (request.Entries.Count != 0) queue.Enqueue((tick, request));
    }

    public void Flush(string location, int tick, Func<MachineSync.Entry, bool> matches, Action<string[]> reply)
    {
        while (queue.TryPeek(out var head) && unchecked(tick - head.Seen) >= 6)
        {
            queue.Dequeue();
            if (location != head.Request.Location) continue;
            var stamps = head.Request.Entries.Where(matches).Select(entry => entry.Stamp).ToArray();
            if (stamps.Length > 0) reply(stamps);
        }
    }

    public bool Any => queue.Count > 0;
}
