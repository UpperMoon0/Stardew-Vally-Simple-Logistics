using Microsoft.Xna.Framework;
using NsTut.Automation;
using StardewValley;
using StardewValley.Objects;
using Machine = StardewValley.Object;

internal static class DestinationReview
{
    static Chest Box(string? item = null)
    {
        var chest = new Chest { QualifiedItemId = "(BC)130", Space = 100 };
        if (item != null) chest.Items.Add(new Item { QualifiedItemId = item, Stack = 100 });
        return chest;
    }

    public static void Run(Action<string,bool> check)
    {
        const string wood = "(O)388", stone = "(O)390";
        var results = new List<(string label, bool ok)>();
        foreach (bool reverse in new[] { false, true })
        {
            var a = Box(wood);
            var b = Box(stone);
            var sinks = new[] { Box(), Box(), Box() };
            var world = new Dictionary<Vector2,Chest> {
                [new(0,-1)] = reverse ? b : a, [new(2,-1)] = reverse ? a : b
            };
            var pipes = new List<(Vector2,Ports)>();
            for (int x = 0; x < 3; x++)
            {
                world[new(x,1)] = sinks[x];
                var rule = new Rule(Items:new[] { x == 2 ? stone : wood });
                pipes.Add((new Vector2(x,0), new Ports(x == 1 ? Port.Closed : Port.Pull,
                    Port.Auto, Port.Auto, Port.Auto) { Rules = default(Routing).Set(Side.South,rule) }));
            }
            var network = new Network(pipes, t => world.GetValueOrDefault(t));
            var rotation = new Network.Rotation();
            for (int i=1; i<=20; i++) network.Run(rotation,null,i*250,250);
            var counts = sinks.Select(s => s.Stored).ToArray();
            Console.WriteLine($"Reversed={reverse}, delivered {string.Join(",",counts)}");
            results.Add(($"equal wood destinations split 20 deliveries, reversed={reverse}",
                counts.SequenceEqual(new[] { 10,10,20 }) && a.Items[0].Stack == 80 && b.Items[0].Stack == 80));
        }

        // A simulated loader failure in the first disconnected line must not stop the second.
        var sink = Box();
        var objects = new Dictionary<Vector2,Machine> {
            [new(-1,0)] = Box("(O)378"), [new(1,0)] = new Machine { QualifiedItemId="(BC)13", ThrowOnLoad=true },
            [new(-1,5)] = Box(wood), [new(1,5)] = sink
        };
        var p = default(Ports).Set(Side.West,Port.Pull);
        var map = new Network(new[] { (Vector2.Zero,p), (new Vector2(0,5),p) }, t => objects.GetValueOrDefault(t));
        var turns = new Network.Rotation();
        int errors = 0, reported = 0;
        map.ReportFailure = (tile, error) =>
        {
            if (tile == new Vector2(-1,0) && error.Message == "loader") reported++;
        };
        for (int i=1; i<=10; i++)
        {
            try { map.Run(turns, null, i*250, 250); }
            catch (InvalidOperationException e) when (e.Message == "loader") { errors++; }
        }
        Console.WriteLine($"Escaped loader failures={errors}, healthy deliveries={sink.Stored}");
        results.Add(("loader failures reported locally with retry backoff", errors == 0 && reported > 0
            && reported < 10 && reported == objects[new(1,0)].Loads));
        results.Add(("healthy line continues during unrelated loader failure", sink.Stored==10));
        var furnace = new Machine { QualifiedItemId="(BC)13", ThrowOnLoad=true };
        var woodSink = Box();
        var mixed = new Dictionary<Vector2,Machine> {
            [new(0,-1)] = Box(wood), [new(1,-1)] = Box(), [new(2,-1)] = Box("(O)378"),
            [new(0,1)] = woodSink, [new(2,1)] = furnace
        };
        var pull = default(Ports).Set(Side.North,Port.Pull);
        var left = pull with { Rules = default(Routing).Set(Side.South,new Rule(Items:new[] { wood })) };
        var trunk = new Network(new[] { (Vector2.Zero,left), (new Vector2(1,0),pull),
            (new Vector2(2,0),pull) }, t => mixed.GetValueOrDefault(t));
        var order = new Network.Rotation();
        trunk.Run(order,null,250,250);
        results.Add(("source order stays a permutation", order.Order.Values.Single().OrderBy(i => i)
            .SequenceEqual(new[] {0,1,2})));
        furnace.ThrowOnLoad = false;
        furnace.MinutesUntilReady = 100;
        for (int i=2; i<=11; i++) trunk.Run(order,null,i*250,250);
        Console.WriteLine($"Wood deliveries including initial success={woodSink.Stored}, expected 11");
        results.Add(("successful source remains scheduled after a later loader error",woodSink.Stored==11));

        // A machine can consume a recipe before throwing. A second Pull on the
        // same chest must not use the inventory again during this check.
        var ore = Box("(O)378");
        var loader = new Machine { QualifiedItemId="(BC)13", LoadSucceeds=true, Cost=5, ThrowAfterConsumption=true };
        var filter = new Rule(1,false,new[] { "(O)378" });
        var first = pull with { Rules = default(Routing).Set(Side.North,filter) };
        var second = default(Ports).Set(Side.West,Port.Pull) with
            { Rules = default(Routing).Set(Side.West,filter with { Priority = -1 }) };
        var devices = new Dictionary<Vector2,Machine> { [new(0,-1)] = ore, [new(0,1)] = loader };
        var failing = new Network(new[] { (Vector2.Zero,first), (new Vector2(1,0),default(Ports)),
            (new Vector2(1,-1),second) }, t => devices.GetValueOrDefault(t));
        var healthy = Box();
        var otherSource = Box(wood);
        var other = new Network(new[] { (Vector2.Zero,p) }, t =>
            t == new Vector2(-1,0) ? otherSource : t == new Vector2(1,0) ? healthy : null);
        var failedTurns = new Network.Rotation();
        var previous = Machine.autoLoadFrom;
        failing.Run(failedTurns,null);
        other.Run(new(),null);
        results.Add(("partial loader failure stops same-check retries and restores hopper",
            ore.Items.Single().Stack == 95 && Machine.autoLoadFrom == previous));
        results.Add(("different location continues after partial consumption", healthy.Stored == 1));
        loader.ThrowAfterConsumption = false;
        failing.Run(failedTurns,null);
        results.Add(("recovered recipe resumes once per check", ore.Items.Single().Stack == 90));

        // Deterministic stress run with independently varying input and capacity.
        var random = new Random(776);
        var supplies = new[] { Box(wood), Box(stone) };
        var receivers = new[] { Box(), Box(), Box() };
        var line = new Dictionary<Vector2,Chest> { [new(0,-1)] = supplies[0], [new(2,-1)] = supplies[1] };
        for (int i = 0; i < receivers.Length; i++) line[new(i,1)] = receivers[i];
        Ports To(string item) => pull with { Rules = default(Routing).Set(Side.South,new Rule(Items:new[] { item })) };
        var stress = new Network(new[] { (Vector2.Zero,To(wood)), (new Vector2(1,0),To(wood)),
            (new Vector2(2,0),To(stone)) }, t => line.GetValueOrDefault(t));
        var schedule = new Network.Rotation();
        int[] added = { 100, 100 };
        for (int tick = 0; tick < 10000; tick++)
        {
            for (int i=0; i<2; i++)
            {
                int count = random.Next(3);
                added[i] += count;
                if (supplies[i].Items.Count == 0) supplies[i].Items.Add(new Item { QualifiedItemId = i==0 ? wood : stone });
                supplies[i].Items[0].Stack += count;
            }
            foreach (var chest in receivers) chest.Space = chest.Stored + random.Next(2);
            stress.Run(schedule,null);
            if (supplies[0].Items.Sum(i=>i.Stack) + receivers[0].Stored + receivers[1].Stored != added[0]
                || supplies[1].Items.Sum(i=>i.Stack) + receivers[2].Stored != added[1])
                throw new Exception($"Conservation failed at check {tick}");
        }
        results.Add(("10000 randomized checks conserve wood and stone",
            receivers.All(r => r.Stored > 0) && receivers[0].Received == wood
            && receivers[1].Received == wood && receivers[2].Received == stone));

        foreach (int amount in new[] { 10, 14 })
        {
            var chipper = new WoodChipper { QualifiedItemId="(BC)211" };
            chipper.heldObject.Value = new Machine { QualifiedItemId=wood, Stack=amount };
            chipper.readyForHarvest.Value = true;
            chipper.depositedItem.Value = new Machine();
            var kiln = new Machine { QualifiedItemId="(BC)114", Cost=10, LoadSucceeds=true, ThrowAfterConsumption=true };
            var overflow = Box();
            bool threw = false;
            try { Production.TryMove(chipper,kiln); }
            catch (InvalidOperationException ex) when (ex.Message=="after consumption") { threw = true; }
            bool ready = chipper.readyForHarvest.Value;
            Production.TryMove(chipper,overflow);
            results.Add(($"direct handoff reconciles {amount} wood after a loader error", threw
                && kiln.Loaded == wood && ready == (amount > 10) && overflow.Stored == amount-10
                && chipper.depositedItem.Value == null && Machine.autoLoadFrom == previous));
        }

        foreach (int sourceCount in new[] { 1, 2 })
        {
            var broken = new Machine { QualifiedItemId="(BC)114", ThrowOnLoad=true };
            var overflow = Box();
            var lineItems = new Dictionary<Vector2,Machine> {
                [new(-1,0)] = Box(wood), [new(0,-1)] = broken, [new(1,0)] = overflow
            };
            if (sourceCount == 2) lineItems[new(0,1)] = Box(wood);
            var shared = new Network(new[] { (Vector2.Zero,p.Set(Side.South,Port.Pull)) },
                t => lineItems.GetValueOrDefault(t));
            var queue = new Network.Rotation();
            for (int tick=0; tick<20; tick++) shared.Run(queue,null);
            results.Add(($"healthy destination progresses with {sourceCount} source(s) and a throwing kiln",
                broken.Loads == 10 && overflow.Stored == 20*sourceCount - broken.Loads));
            broken.ThrowOnLoad = false;
            broken.LoadSucceeds = true;
            shared.Run(queue,null);
            results.Add(("recovered destination reenters rotation", broken.Loaded == wood));
        }

        foreach (bool high in new[] { false, true })
        {
            var north = new Machine { QualifiedItemId="(BC)114", ThrowOnLoad=true };
            var east = new Machine { QualifiedItemId="(BC)114", ThrowOnLoad=true };
            var south = Box();
            var west = Box(wood);
            var endpoints = new Dictionary<Vector2,Machine> {
                [new(0,-1)] = north, [new(1,0)] = east, [new(0,1)] = south, [new(-1,0)] = west
            };
            var rank = new Rule(high ? 1 : 0);
            var ports = p with { Rules = new Routing(rank,rank,default,default) };
            var shared = new Network(new[] { (Vector2.Zero, ports) }, t => endpoints.GetValueOrDefault(t));
            var queue = new Network.Rotation();
            for (int tick=0; tick<100; tick++) shared.Run(queue,null,tick*250,250);
            Console.WriteLine($"Two faulty receivers high={high}: {north.Loads}, {east.Loads}, healthy={south.Stored}");
            results.Add(($"multiple faulty receivers cannot starve storage high={high}",
                north.Loads > 0 && east.Loads > 0 && south.Stored >= 30
                && south.Stored + west.Items.Sum(item => item.Stack) == 100));
            east.ThrowOnLoad = false;
            east.LoadSucceeds = true;
            for (int tick=100; tick<110; tick++) shared.Run(queue,null,tick*250,250);
            results.Add(($"second receiver recovers while first still throws high={high}", east.Loaded == wood));
        }

        foreach (var result in results) check(result.label,result.ok);
    }
}
