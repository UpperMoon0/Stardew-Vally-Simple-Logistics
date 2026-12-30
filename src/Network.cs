using Microsoft.Xna.Framework;
using Placed = StardewValley.Object;
using StardewValley.Objects;

namespace NsTut.Automation;

internal sealed class Network
{
    internal readonly record struct Lane(Vector2 Tile, bool Vertical);
    internal readonly record struct Hop(Vector2 Tile, Pipe Flow);
    private readonly record struct End(Lane Lane, Side Side, Vector2 Tile, Placed Item, Rule Rule);
    private sealed class Node
    {
        public readonly List<(Side Side, Lane Next)> Links = new();
        public readonly List<End> Inputs = new(), Outputs = new();
    }

    // A contact groups equivalent sides so one rejected recipe is tried only once.
    private sealed record Contact(End Main, End[] Sides);
    private static Contact[] Contacts(IEnumerable<End> ends)
    {
        var groups = new List<List<End>>();
        foreach (var end in ends)
        {
            var group = groups.Find(g => Equivalent(g[0].Rule, end.Rule));
            if (group == null) groups.Add(new List<End> { end });
            else group.Add(end);
        }
        return groups.Select(g => new Contact(g[0],g.ToArray())).ToArray();
    }

    private sealed record Tier(int Priority, Contact[][] Entries);
    private static Tier[] Tiers(End[] ends) => ends.GroupBy(e => e.Rule.Priority)
        .OrderByDescending(g => g.Key).Select(g => new Tier(g.Key, g.GroupBy(e => e.Tile).Select(Contacts).ToArray())).ToArray();

    private sealed record Group(Tier[] Sources, Tier[] Targets, Lane Key)
    {
        public readonly Dictionary<Vector2,Rule[]> PullRules = new(), ReceiveRules = new();
        public readonly List<Group> Peers = new();
        public bool Due, FeedsMachine;
        public readonly HashSet<Vector2> Resume = new();
        public readonly HashSet<Vector2> Waiting = new();
        public readonly HashSet<Vector2> Served = new();
        public readonly HashSet<Vector2> Faulted = new();
        public readonly HashSet<Vector2> Unreliable = new();
        public readonly LinkedList<Vector2> Retries = new();
        public Vector2? Probe;
        public bool HealthyFirst;

        public void StartCheck()
        {
            Probe = null;
            if (Retries.First is not { } next)
            {
                HealthyFirst = false;
                return;
            }

            // Rotate one known failure per check, independent of its priority.
            // Alternate normal priority with a guaranteed healthy-first pass.
            HealthyFirst = !HealthyFirst;
            Probe = next.Value;
            // Advance only on normal passes so an even number of failed
            // endpoints cannot lock one into the fallback position forever.
            if (!HealthyFirst)
            {
                Retries.RemoveFirst();
                Retries.AddLast(next);
            }
        }
        public int Misses;
        public long RetryAt;
    }

    private readonly record struct Offer(Group Group, Contact[] Routes, Contact[] Exits, LinkedListNode<int> Node);
    private readonly Dictionary<Vector2,List<Offer>> offers = new();
    private readonly HashSet<(Contact[], Contact[])> tried = new();
    private readonly HashSet<Vector2> loaded = new();
    private readonly List<Production.Supply> supplies = new();
    private readonly Dictionary<int,string> used = new();
    private readonly HashSet<Vector2> changed = new();
    private readonly List<Group> active = new();
    private readonly List<Group> groups = new();
    private readonly Dictionary<Vector2, List<Group>> watchers = new();
    private readonly Dictionary<(Vector2 From, Vector2 To, Lane Entry, Lane Exit, Side FromSide, Side ToSide), List<Hop>> paths = new();
    private int cachedHops;
    private readonly Func<Vector2, Placed?> lookup;
    private readonly Dictionary<Lane, Node> nodes = new();
    internal readonly Dictionary<Vector2, int> MissingPulls = new();
    internal readonly Dictionary<Vector2, Ports> Visible = new();
    private readonly HashSet<Vector2> fedHoppers = new();
    private readonly Dictionary<Vector2,(Chest Hopper, Placed Machine)> hopperPairs = new();
    private readonly HashSet<Vector2> hopperWake = new();
    private readonly HashSet<Vector2> loading = new(), collecting = new();

    internal Func<Vector2, bool>? PendingMachine { get; set; }

    internal bool Automates(Vector2 tile, bool harvest) =>
        (harvest ? collecting : loading).Contains(tile);

    public static Vector2 Next(Vector2 tile, Side side)
    {
        var (x, y) = Pipe.Offset(side);
        return tile + new Vector2(x, y);
    }

    private static Lane Channel(Vector2 tile, Ports ports, Side side) =>
        new(tile, ports.Bridge && (side == Side.North || side == Side.South));

    // A building can have many perimeter connections but only one output.
    internal readonly Dictionary<Vector2, (Vector2 Pipe, Side Side, Port Mode)> Outlets = new();

    // A pipe can refill the Hopper or empty the machine underneath it.
    // Register both ends for the same co-op load guard as a direct pipe.
    internal void RegisterHopper(Vector2 tile, Chest hopper, Placed machine)
    {
        var below = tile + Vector2.UnitY;
        if ((!fedHoppers.Contains(tile) && !collecting.Contains(below))
            || machine is Chest or FarmPort or CrabPot || !Production.Enabled(machine, default)) return;
        hopperPairs[below] = (hopper, machine);
        // A rebuild may interrupt a delivery waiting for a lock or co-op acknowledgement.
        hopperWake.Add(below);
        loading.Add(below);
    }

    private void WakeHopper(Vector2 source, Vector2 destination)
    {
        if (hopperPairs.ContainsKey(source)) hopperWake.Add(source);
        if (hopperPairs.ContainsKey(destination + Vector2.UnitY)) hopperWake.Add(destination + Vector2.UnitY);
    }

    private void LoadHoppers()
    {
        foreach (var tile in hopperWake.ToArray())
        {
            var (hopper, machine) = hopperPairs[tile];
            if (PendingMachine?.Invoke(tile) == true || Production.Busy(hopper)) continue;
            hopperWake.Remove(tile);
            if (loaded.Contains(tile) || !ReferenceEquals(lookup(tile), machine)
                || !ReferenceEquals(lookup(tile - Vector2.UnitY), hopper)) continue;
            try
            {
                if (Production.Idle(machine)) Production.TryMove(hopper, machine);
            }
            catch (Exception error) { ReportFailure?.Invoke(tile, error); }
        }
    }

    internal const int Reach = 3;
    internal readonly HashSet<Vector2> ExtendedOrigins = new();
    internal readonly Dictionary<(Vector2,Side),Vector2> Extensions = new();

    // One bank tile, then water only. The first occupied tile blocks the
    // reach, even if it is another pot. No objects are placed on the water.
    internal static Vector2 Neighbor(Vector2 tile, Side side, Func<Vector2,Placed?> lookup, Func<Vector2,bool>? water)
    {
        var first = Next(tile, side);
        if (water == null || lookup(first) != null) return first;
        var pos = first;
        for (int distance = 2; distance <= Reach; distance++)
        {
            pos = Next(pos, side);
            if (!water(pos)) break;
            if (lookup(pos) is { } found) return found is CrabPot ? pos : first;
        }
        return first;
    }

    public Network(IEnumerable<(Vector2 Tile, Ports Ports)> pieces, Func<Vector2, Placed?> lookup,
        Func<Vector2,bool>? water = null)
    {
        this.lookup = lookup;
        var cells = pieces.ToDictionary(p => p.Tile, p => p.Ports);
        Vector2 Resolve(Vector2 tile, Side side)
        {
            var adjacent = Next(tile, side);
            if (water == null || cells.ContainsKey(adjacent)) return adjacent;
            return Neighbor(tile, side, lookup, water);
        }
        bool Has(Vector2 tile, Side side)
        {
            var mode = cells[tile][side];
            if (mode == Port.Closed) return false;
            var next = Resolve(tile, side);
            return mode switch
            {
                Port.Pull => lookup(next) is { } obj && Production.Endpoint(obj) && Production.CanPull(obj),
                Port.Both => Production.Endpoint(lookup(next)),
                Port.Auto when !cells.ContainsKey(next) => Production.Endpoint(lookup(next)),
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
                if (!Has(tile, side))
                {
                    if (cell[side] is Port.Pull or Port.Both)
                        MissingPulls[tile] = MissingPulls.GetValueOrDefault(tile) | Ports.Bit(side);
                    continue;
                }
                var next = Resolve(tile, side);
                if (!cells.ContainsKey(next) && lookup(next) is CrabPot) Extensions[(tile,side)] = next;
                var lane = Channel(tile, cell, side);
                var mode = cell[side];
                if (!nodes.TryGetValue(lane, out var node)) nodes[lane] = node = new Node();
                if (!cells.ContainsKey(next))
                {
                    var item = lookup(next)!;
                    var endpoint = new End(lane, side, item is FarmPort port ? port.Anchor : next, item, cell.Rules[side]);
                    if (mode is Port.Pull or Port.Both && Production.CanPull(item))
                    {
                        node.Inputs.Add(endpoint);
                        if (item is FarmPort building && (!Outlets.ContainsKey(building.Anchor) || mode == Port.Both))
                            Outlets[building.Anchor] = (tile, side, mode);
                    }
                    var receive = cell.Receive(side);
                    if (mode is Port.Auto or Port.Both && Production.Enabled(item, receive))
                        node.Outputs.Add(endpoint with { Rule = receive });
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
                if (mode == Port.Both && lookup(next) is { } station)
                    mode = !Production.CanPull(station) ? Port.Auto : !Production.CanLoad(station) ? Port.Pull : mode;
                visible = visible.Set(side, mode);
            }
            Visible.Add(tile, visible);
        }
        BuildGroups();
        foreach (var key in Extensions.Keys) ExtendedOrigins.Add(key.Item1);
        foreach (var outlet in Outlets.Values) ExtendedOrigins.Add(outlet.Pipe);

    }

    // Build components iteratively. A bridge contributes two independent vertices.
    private void BuildGroups()
    {
        var feeders = new Dictionary<Vector2,List<Group>>();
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
            // The two lids of a Junimo Chest route point into one global
            // inventory. Keep each physical lane, but schedule one source.
            var inventories = new Dictionary<object, End>(ReferenceEqualityComparer.Instance);
            var aliases = new Dictionary<Vector2, HashSet<Vector2>>();
            void ShareInventory(List<End> ends)
            {
                for (int i = 0; i < ends.Count; i++)
                {
                    if (ends[i].Item is not Chest chest || !Production.Storage(chest)) continue;
                    var inventory = chest.GetItemsForPlayer();
                    if (inventories.TryGetValue(inventory, out var owner))
                    {
                        if (!aliases.TryGetValue(owner.Tile, out var tiles)) aliases[owner.Tile] = tiles = new();
                        tiles.Add(ends[i].Tile);
                        ends[i] = ends[i] with { Tile = owner.Tile, Item = owner.Item };
                    }
                    else inventories.Add(inventory, ends[i]);
                }
            }
            ShareInventory(inputs);
            ShareInventory(outputs);
            var sources = Ordered(inputs);
            var pulling = sources.Select(s => s.Tile).ToHashSet();
            // A chest cannot feed itself through a loop. Machines may be fed and emptied.
            var targets = Ordered(outputs.Where(t => t.Item is not Chest || !pulling.Contains(t.Tile)
                || Visible[t.Lane.Tile][t.Side] == Port.Both));
            if (targets.Length == 0) continue;
            var group = new Group(Tiers(sources), Tiers(targets), sources[0].Lane);
            groups.Add(group);
            foreach (var chest in targets.Where(t => t.Item is Chest && pulling.Contains(t.Tile)).GroupBy(t => t.Tile))
            {
                group.PullRules[chest.Key] = sources.Where(s => s.Tile == chest.Key).Select(s => s.Rule).ToArray();
                group.ReceiveRules[chest.Key] = chest.Select(t => t.Rule).ToArray();
            }
            foreach (var target in targets.DistinctBy(e => e.Tile))
            {
                if (target.Item is Chest) continue;
                group.FeedsMachine = true;
                if (!feeders.TryGetValue(target.Tile, out var peers)) feeders[target.Tile] = peers = new();
                foreach (var peer in peers)
                {
                    group.Peers.Add(peer);
                    peer.Peers.Add(group);
                }
                peers.Add(group);
            }
            // Only guard the direction handled by a complete route. A lone
            // pipe or a path back into the very same machine cannot move items.
            var distinctTargets = targets.Select(t => t.Tile).ToHashSet();
            foreach (var source in sources)
                if (source.Item is not Chest && (distinctTargets.Count > 1 || !distinctTargets.Contains(source.Tile)))
                    collecting.Add(source.Tile);
            foreach (var target in targets)
            {
                if (pulling.Count == 1 && pulling.Contains(target.Tile)) continue;
                if (target.Item is Chest { QualifiedItemId: "(BC)275" }) fedHoppers.Add(target.Tile);
                else if (target.Item is not Chest) loading.Add(target.Tile);
            }
            // Inventory change events carry the physical lid's tile, not our
            // canonical scheduler identity. Every participating lid can wake it.
            var watched = sources.Concat(targets).Select(e => e.Tile).ToHashSet();
            foreach (var tile in watched.ToArray())
                if (aliases.TryGetValue(tile, out var physical)) watched.UnionWith(physical);
            foreach (var tile in watched)
            {
                if (!watchers.TryGetValue(tile, out var list)) watchers[tile] = list = new();
                list.Add(group);
            }
        }
    }

    public void Wake(Vector2 tile)
    {
        if (!watchers.TryGetValue(tile, out var list)) return;
        foreach (var group in list)
        {
            group.Misses = 0;
            group.RetryAt = 0;
        }
    }

    public Action<Vector2, Exception>? ReportFailure { get; set; }

    public void Run(Rotation rotation, Action<List<Hop>>? pulse, long now = 0, int interval = 0)
    {
        active.Clear();
        loaded.Clear();
        tried.Clear();
        offers.Clear();
        foreach (var group in groups)
        {
            group.Due = now >= group.RetryAt;
            if (group.Due) active.Add(group);
        }
        // A wake on one feed must include all other feeds of that machine.
        // Otherwise offset idle backoffs can prevent offers from ever meeting.
        for (int i = 0; i < active.Count; i++)
            foreach (var peer in active[i].Peers)
                if (!peer.Due)
                {
                    peer.Due = true;
                    active.Add(peer);
                }
        foreach (var group in active)
        {
            group.Resume.Clear();
            group.Served.Clear();
            group.Faulted.Clear();
            group.Waiting.Clear();
            group.StartCheck();
        }

        // Give every source its preferred destinations before trying overflow.
        // A rejected single-stack load waits for other offers at that machine.
        // Each deferral consumes a distinct route pair, bounding the loop.
        bool first = true, flush = false;
        while (true)
        {
            bool deferredStorage = false;
            for (int priority = 1; priority >= -1; priority--)
            foreach (var group in active)
            foreach (var tier in group.Sources)
            {
                if (tier.Priority != priority) continue;
                var sources = tier.Entries;
                var key = (group.Key, tier.Priority);
                if (!rotation.Order.TryGetValue(key, out var order) || order.Length != sources.Length)
                    rotation.Order[key] = order = Enumerable.Range(0, sources.Length).ToArray();
                foreach (int index in order)
                {
                    var routes = sources[index];
                    var source = routes[0].Main;
                    if ((!first && !group.Resume.Contains(source.Tile)) || group.Served.Contains(source.Tile) || group.Faulted.Contains(source.Tile)
                        || group.Waiting.Contains(source.Tile)) continue;
                    try
                    {
                        if (Available(source) && Dispatch(group, routes, rotation, pulse, first, flush, ref deferredStorage))
                            group.Served.Add(source.Tile);
                    }
                    catch (Exception error)
                    {
                        group.Faulted.Add(source.Tile);
                        ReportFailure?.Invoke(source.Tile, error);
                    }
                }
            }
            first = false;
            foreach (var group in active) group.Waiting.Clear();
            if (changed.Count > 0)
            {
                Resolve(pulse);
                flush = false;
            }
            else if (deferredStorage) flush = true;
            else break;
        }
        supplies.Clear();
        if (hopperWake.Count != 0) LoadHoppers();

        foreach (var group in active)
        {
            // Rotate after all contributions are known, including secondary
            // ingredients consumed in a different network.
            foreach (var tier in group.Sources)
            {
                var order = rotation.Order[(group.Key, tier.Priority)];
                rotation.Waiting.Clear();
                rotation.Winners.Clear();
                foreach (int index in order)
                {
                    var tile = tier.Entries[index][0].Main.Tile;
                    (group.Served.Contains(tile) ? rotation.Winners : rotation.Waiting).Add(index);
                }
                rotation.Waiting.AddRange(rotation.Winners);
                rotation.Waiting.CopyTo(order);
            }
            if (group.Served.Count != 0)
            {
                group.Misses = 0;
                group.RetryAt = 0;
            }
            else
            {
                group.Misses = Math.Min(5, group.Misses + 1);
                group.RetryAt = now + Math.Min(1000, interval << group.Misses);
            }
        }
    }

    private bool Dispatch(Group group, Contact[] routes, Rotation rotation, Action<List<Hop>>? pulse, bool first, bool flush, ref bool deferredStorage)
    {
        int passes = group.HealthyFirst && group.Probe.HasValue ? 2 : 1;
        for (int pass = 0; pass < passes; pass++)
        foreach (var tier in group.Targets)
        {
            var targets = tier.Entries;
            var key = (group.Key, tier.Priority);
            if (!rotation.Destination.TryGetValue(key, out var order) || order.Count != targets.Length)
                rotation.Destination[key] = order = new LinkedList<int>(Enumerable.Range(0, targets.Length));
            for (var node = order.First; node != null; node = node.Next)
            {
                var exits = targets[node.Value];
                var target = exits[0].Main;
                bool retry = group.Unreliable.Contains(target.Tile);
                if (retry && group.Probe != target.Tile) continue;
                if ((retry && group.HealthyFirst) != (pass == 1)) continue;
                if (PendingMachine?.Invoke(target.Tile) == true) continue;
                if (!ReferenceEquals(lookup(target.Tile), target.Item) || Production.Busy(target.Item)) continue;
                try
                {
                    if (loaded.Contains(target.Tile) || (!first && tried.Contains((routes, exits)))) continue;
                    var source = routes[0].Main;
                    if (!first && !flush && target.Item is Chest)
                    {
                        deferredStorage = true;
                        group.Waiting.Add(source.Tile);
                        return false;
                    }
                    bool waiting = offers.TryGetValue(target.Tile, out var list);
                    if (!waiting && TryPair(group, routes, exits, pulse))
                    {
                        WakeHopper(source.Tile, target.Tile);
                        if (target.Item is not Chest) loaded.Add(target.Tile);
                        Delivered(group, target.Tile, node);
                        return true;
                    }
                    if (target.Item is Chest)
                    {
                        if (group.FeedsMachine) tried.Add((routes, exits));
                        continue;
                    }
                    if (!Production.Idle(target.Item) || ReferenceEquals(source.Item, target.Item)) continue;
                    if (list == null) offers[target.Tile] = list = new();
                    list.Add(new(group, routes, exits, node));
                    changed.Add(target.Tile);
                    group.Waiting.Add(source.Tile);
                    group.Resume.Add(source.Tile);
                    tried.Add((routes, exits));
                    return false;
                }
                catch
                {
                    if (group.Unreliable.Add(target.Tile)) group.Retries.AddLast(target.Tile);
                    if (retry) group.Probe = null;
                    throw;
                }
            }
        }
        return false;
    }

    private bool Available(End source) => PendingMachine?.Invoke(source.Tile) != true
        && ReferenceEquals(lookup(source.Tile), source.Item) && Production.CanSupply(source.Item);

    private static void Delivered(Group group, Vector2 tile, LinkedListNode<int> node)
    {
        if (group.Unreliable.Remove(tile))
        {
            group.Retries.Remove(tile);
            group.Probe = null;
        }
        if (node.Next == null) return;
        var order = node.List!;
        order.Remove(node);
        order.AddLast(node);
    }

    private void Resolve(Action<List<Hop>>? pulse)
    {
        foreach (var tile in changed)
        {
            var list = offers[tile];
            var machine = list[0].Exits[0].Main.Item;
            if (loaded.Contains(tile) || !ReferenceEquals(lookup(tile), machine)
                || PendingMachine?.Invoke(tile) == true || !Production.Idle(machine)) continue;
            supplies.Clear();
            used.Clear();
            var products = new Dictionary<Placed, Placed?>(ReferenceEqualityComparer.Instance);
            try
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var offer = list[i];
                    var source = offer.Routes[0].Main;
                    if (offer.Group.Served.Contains(source.Tile) || offer.Group.Faulted.Contains(source.Tile)
                        || !Available(source)) continue;
                    if (Production.InventoryOf(source.Item) is { } chest)
                    {
                        var items = chest.GetItemsForPlayer();
                        for (int slot = 0; slot < items.Count; slot++)
                            if (items[slot] is { Stack: > 0 } item && Accepts(offer, item.QualifiedItemId))
                                supplies.Add(new(chest, item, i));
                    }
                    else
                    {
                        if (!products.TryGetValue(source.Item, out var product))
                            products[source.Item] = product = Production.Product(source.Item);
                        if (product is { Stack: > 0 } && Accepts(offer, product.QualifiedItemId))
                            supplies.Add(new(source.Item, product, i));
                    }
                }
                try { Production.LoadTogether(machine, supplies, used); }
                finally
                {
                    foreach (var offer in list) Production.RefreshGrabber(offer.Routes[0].Main.Item);
                }
                if (used.Count == 0)
                {
                    // Later offers waited behind the first instead of loading
                    // directly. Preserve native single-source recipes (including
                    // a filtered chest's local auxiliary fuel) as a fallback.
                    for (int i = 1; i < list.Count; i++)
                    {
                        var offer = list[i];
                        var source = offer.Routes[0].Main;
                        if (offer.Group.Served.Contains(source.Tile) || offer.Group.Faulted.Contains(source.Tile)
                            || !Available(source) || !TryPair(offer.Group, offer.Routes, offer.Exits, pulse)) continue;
                        loaded.Add(tile);
                        WakeHopper(source.Tile, tile);
                        offer.Group.Served.Add(source.Tile);
                        Delivered(offer.Group, tile, offer.Node);
                        break;
                    }
                    continue;
                }
                loaded.Add(tile);
                foreach (var (index, id) in used)
                {
                    var offer = list[index];
                    WakeHopper(offer.Routes[0].Main.Tile, tile);
                    offer.Group.Served.Add(offer.Routes[0].Main.Tile);
                    Delivered(offer.Group, tile, offer.Node);
                    if (pulse == null) continue;
                    pulse(Shortest(offer.Routes.First(c => c.Main.Rule.Accepts(id)).Sides,
                        offer.Exits.First(c => c.Main.Rule.Accepts(id)).Sides));
                }
            }
            catch (Exception error)
            {
                loaded.Add(tile);
                foreach (var supply in supplies)
                {
                    var offer = list[supply.Route];
                    if (used.Count == 0 || used.ContainsKey(supply.Route))
                        offer.Group.Faulted.Add(offer.Routes[0].Main.Tile);
                    if (offer.Group.Unreliable.Add(tile)) offer.Group.Retries.AddLast(tile);
                    if (offer.Group.Probe == tile) offer.Group.Probe = null;
                }
                ReportFailure?.Invoke(list[0].Routes[0].Main.Tile, error);
            }
        }
        changed.Clear();

        static bool Accepts(Offer offer, string id) =>
            offer.Routes.Any(c => c.Main.Rule.Accepts(id)) && offer.Exits.Any(c => c.Main.Rule.Accepts(id));
    }

    private bool TryPair(Group group, Contact[] routes, Contact[] exits, Action<List<Hop>>? pulse)
    {
        var source = routes[0].Main.Item;
        var target = exits[0].Main.Item;
        if (ReferenceEquals(source, target)) return false;

        // Equal-priority alternatives on the same chest form one set of eligible
        // slots. Try each slot once, even if several connections accept it.
        if (Production.InventoryOf(source) is { } input && target is Chest output && Production.Storage(output))
        {
            var items = input.GetItemsForPlayer();
            if (ReferenceEquals(items, output.GetItemsForPlayer())) return false;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is not { Stack: > 0 } item) continue;
                var entry = Accepting(routes, item.QualifiedItemId);
                if (entry == null) continue;
                var exit = Accepting(exits, item.QualifiedItemId);
                if (exit == null) continue;
                // A reversible chest-to-chest route would bounce this item forever.
                if (group.PullRules.TryGetValue(exit.Main.Tile, out var reversePull)
                    && group.ReceiveRules.TryGetValue(entry.Main.Tile, out var reverseReceive)
                    && Array.Exists(reversePull, r => r.Accepts(item.QualifiedItemId))
                    && Array.Exists(reverseReceive, r => r.Accepts(item.QualifiedItemId))) continue;
                if (!Production.MoveSlot(input, output, i)) continue;
                Production.RefreshGrabber(source);
                pulse?.Invoke(Shortest(entry.Sides, exit.Sides));
                return true;
            }
            return false;
        }

        foreach (var entry in routes)
        foreach (var exit in exits)
        {
            if (!Production.TryMove(source, target, entry.Main.Rule, exit.Main.Rule)) continue;
            pulse?.Invoke(Shortest(entry.Sides, exit.Sides));
            return true;
        }
        return false;

        static Contact? Accepting(Contact[] contacts, string id)
        {
            foreach (var contact in contacts)
                if (contact.Main.Rule.Accepts(id)) return contact;
            return null;
        }
    }

    // Keep all filtered alternatives. A priority-only side cannot bypass a filter.
    // With no filters, explicit priorities override Normal, then High wins over Low.
    private static End[] Ordered(IEnumerable<End> ends) => ends
        .OrderByDescending(e => e.Rule.Priority).ThenBy(e => e.Tile.Y).ThenBy(e => e.Tile.X)
        .ThenBy(e => e.Lane.Tile.Y).ThenBy(e => e.Lane.Tile.X)
        .GroupBy(e => e.Tile).SelectMany(g =>
        {
            if (g.Any(e => e.Rule.HasFilter)) return g.Where(e => e.Rule.HasFilter);
            int priority = g.FirstOrDefault(e => e.Rule.Priority != 0).Rule.Priority;
            return g.Where(e => e.Rule.Priority == priority);
        }).ToArray();

    internal sealed class Rotation
    {
        internal readonly Dictionary<(Lane, int), int[]> Order = new();
        internal readonly List<int> Waiting = new(), Winners = new();
        internal readonly Dictionary<(Lane, int), LinkedList<int>> Destination = new();
    }

    // Equivalent connections differ only in the route used for the pulse.
    // Compare after moving so blocked inventories never trigger pathfinding.
    private List<Hop> Shortest(End[] routes, End[] exits)
    {
        var best = Path(routes[0], exits[0]);
        if (best.Count == 1 || (routes.Length == 1 && exits.Length == 1)) return best;
        foreach (var entry in routes)
        foreach (var exit in exits)
        {
            if (entry.Lane == routes[0].Lane && exit.Lane == exits[0].Lane) continue;
            var path = Path(entry, exit);
            if (path.Count < best.Count) best = path;
            if (best.Count == 1) return best;
        }
        return best;
    }

    private static bool Equivalent(Rule a, Rule b) => (!a.HasFilter && !b.HasFilter)
        || (a.HasFilter && b.HasFilter && a.Exclude == b.Exclude
            && a.Items!.ToHashSet().SetEquals(b.Items!));

    private List<Hop> Path(End source, End target)
    {
        var key = (source.Tile, target.Tile, source.Lane, target.Lane, source.Side, target.Side);
        if (paths.TryGetValue(key, out var cached)) return cached;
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
        if (cachedHops + result.Count <= 8192)
        {
            paths[key] = result;
            cachedHops += result.Count;
        }
        return result;
    }
}
