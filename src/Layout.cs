using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;

namespace NsTut.Automation;

internal sealed class Layout
{
    public static bool TryCurrent<T>(ConditionalWeakTable<T, Layout> views,
        [NotNullWhen(true)] T? room, [NotNullWhen(true)] out Layout? view) where T : class
    {
        view = null;
        return room is not null && views.TryGetValue(room, out view);
    }

    public Network? Map;
    public long NextNotice = 0;
    public readonly GuardReplies Replies = new();
    public readonly MachineSync Machines = new();
    public bool RefreshMachines = true;
    public List<(StardewValley.Object Pipe, string? Modes, string? Revision)>? RemoteModes;
    public Network.Rotation Rotation { get; private set; } = new();
    public readonly Dictionary<Vector2, List<(Pipe Flow, float Progress)>> Pulses = new();
    private readonly List<(List<Network.Hop> Path, long Start)> journeys = new();
    private readonly List<Vector2> lit = new();

    public void Reset()
    {
        Map = null;
        RefreshMachines = true;
        RemoteModes = null;
        Rotation = new();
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
