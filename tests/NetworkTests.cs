using Microsoft.Xna.Framework;
using NsTut.Automation;
using StardewValley;
using StardewValley.Objects;
using Placed = StardewValley.Object;

internal static class NetworkTests
{
    public static void Run(Action<string,bool> check)
    {
        var tiles = new Dictionary<Vector2, Ports>();
        var boxes = new Dictionary<Vector2, Placed>();
        var paths = new List<List<Network.Hop>>();
        var rotation = new Network.Rotation();
        Chest Box(int x, int y, int amount = 0)
        {
            var chest = new Chest { QualifiedItemId = "(BC)130", Space = 99 };
            for (int i = 0; i < amount; i++) chest.Items.Add(new Item { Stack = 1 });
            boxes[new(x,y)] = chest;
            return chest;
        }
        Network Run()
        {
            paths.Clear();
            var graph = new Network(tiles.Select(p => (p.Key, p.Value)), t => boxes.GetValueOrDefault(t));
            graph.Run(rotation, paths.Add);
            return graph;
        }
        void Clear()
        {
            tiles.Clear();
            boxes.Clear();
            rotation = new();
        }

        var start = new Ports().Set(Side.West, Port.Pull);
        var end = new Ports().Set(Side.East, Port.Auto);
        tiles[new(0,0)] = start;
        tiles[new(1,0)] = default;
        tiles[new(2,0)] = end;
        var a = Box(-1,0,9);
        var b = Box(3,0);
        Run();
        check("chain consumes once and animates in order", b.Stored == 1 && a.Items.Count == 8
            && paths.Single().Select(h => h.Tile.X).SequenceEqual(new float[]{0,1,2})
            && paths.Single().All(h => h.Flow == new Pipe(Side.West, Side.East)));
        tiles[new(1,0)] = new Ports().Set(Side.West, Port.Closed);
        tiles[new(0,0)] = start.Set(Side.East, Port.Link);
        var split = Run();
        check("one-sided cut overrides forced link at both ends", paths.Count == 0
            && split.Visible[new(0,0)].East == Port.Closed && split.Visible[new(1,0)].West == Port.Closed);
        tiles.Remove(new(1,0));
        Run();
        check("broken line stops", b.Stored == 1);
        tiles[new(1,0)] = default;
        Run();
        check("repaired line resumes", b.Stored == 2);
        tiles[new(0,0)] = start;
        tiles[new(0,1)] = start;
        tiles[new(1,1)] = default;
        tiles[new(2,1)] = end;
        var c = Box(-1,1,8);
        var d = Box(3,1);
        b.Space = 2;
        var parallel = Run();
        check("parallel automatic runs stay isolated", d.Stored == 1 && a.Items.Count == 7 && c.Items.Count == 7
            && Enumerable.Range(0,3).All(x => parallel.Visible[new(x,0)].South == Port.Closed));
        tiles[new(1,0)] = new Ports().Set(Side.South,Port.Link);
        Run();
        check("explicit tee connects adjacent runs", d.Stored == 3 && a.Items.Count == 6);
        tiles[new(1,1)] = new Ports().Set(Side.North,Port.Closed);
        Run();
        check("closing tee restores separation", d.Stored == 4 && a.Items.Count == 6);

        Clear();
        tiles[new(-1,0)] = start;
        tiles[new(1,0)] = end;
        tiles[new(0,-1)] = new Ports().Set(Side.North,Port.Pull);
        tiles[new(0,1)] = new Ports().Set(Side.South,Port.Auto);
        tiles[new(0,0)] = new Ports { Bridge = true };
        a = Box(-2,0,6);
        b = Box(2,0);
        c = Box(0,-2,6);
        d = Box(0,2);
        var bridge = Run();
        check("simultaneous crossing keeps lanes straight", paths.Count == 2 && b.Stored == 1 && d.Stored == 1
            && paths.All(p => p.Count == 3 && Ports.Opposite(p[1].Flow.Pull) == p[1].Flow.Output));
        b.Space = 1;
        Run();
        check("bridge never spills into available lane", a.Items.Count == 5 && d.Stored == 2);
        tiles[new(0,0)] = default;
        var joint = Run();
        check("junction routes both sources around blocked output", a.Items.Count == 4 && d.Stored == 4);
        check("bridge and junction have distinct frames", PipeArt.Shape(bridge.Visible[Vector2.Zero]) != PipeArt.Shape(joint.Visible[Vector2.Zero]));
        b.Space = 99;
        Run();
        Run();
        check("two inputs two outputs share throughput", b.Stored == 3 && d.Stored == 6);
        tiles.Remove(new(0,-1));
        Run();
        Run();
        check("one input alternates destinations", b.Stored == 4 && d.Stored == 7);

        Clear();
        var link = new Ports(Port.Link, Port.Link, Port.Link, Port.Link);
        tiles[new(0,0)] = link.Set(Side.West, Port.Pull);
        tiles[new(1,0)] = link.Set(Side.East, Port.Auto);
        tiles[new(0,1)] = link;
        tiles[new(1,1)] = link;
        a = Box(-1,0,2);
        b = Box(2,0);
        Run();
        check("loop uses shortest route once", paths.Single().Count == 2 && b.Stored == 1);
        tiles[new(1,0)] = link.Set(Side.East, Port.Auto).Set(Side.West, Port.Closed);
        Run();
        check("alternate route follows closed edge", paths.Single().Count == 4 && b.Stored == 2);
        Clear();
        tiles[new(0,0)] = new Ports(Port.Pull,Port.Link,Port.Closed,Port.Closed);
        tiles[new(1,0)] = link;
        tiles[new(1,-1)] = link.Set(Side.West, Port.Auto);
        a = Box(0,-1,3);
        Run();
        check("same chest cannot feed itself", paths.Count == 0 && a.Items.Count == 3);
        Clear();
        tiles[new(0,0)] = new Ports();
        a = Box(-1,0,3);
        b = Box(1,0);
        var neutral = Run();
        check("auto touches both chests with no transfer", paths.Count == 0 && a.Items.Count == 3
            && neutral.Visible[Vector2.Zero] == Ports.Shut.Set(Side.West, Port.Auto).Set(Side.East, Port.Auto));
        tiles[Vector2.Zero] = start;
        Run();
        check("pull feeds auto chest", b.Stored == 1 && a.Items.Count == 2);
        tiles[Vector2.Zero] = end;
        Run();
        check("an auto source never supplies items", a.Items.Count == 2 && b.Stored == 1);
        var furnace = new Placed { QualifiedItemId = "(BC)13" };
        boxes[new(1,0)] = furnace;
        tiles[Vector2.Zero] = start;
        furnace.LoadSucceeds = true;
        check("pull feeds auto machine", Run().Visible[Vector2.Zero].East == Port.Auto && furnace.Loads == 1 && a.Items.Count == 1);
        tiles[Vector2.Zero] = start.Set(Side.East, Port.Closed);
        check("closed overrides auto neighbor", Run().Visible[Vector2.Zero].East == Port.Closed);
        boxes.Remove(new(1,0));
        tiles[Vector2.Zero] = default;
        check("removed auto neighbor retracts", Run().Visible[Vector2.Zero].East == Port.Closed);
        a = Box(-1,0,3);
        b = Box(1,0);
        tiles[Vector2.Zero] = start.Set(Side.East, Port.Auto);
        var cached = new Network(tiles.Select(p => (p.Key, p.Value)), t => boxes.GetValueOrDefault(t));
        b.Space = 0;
        cached.Run(rotation, null, 0, 250);
        b.Space = 100;
        cached.Run(rotation, null, 250, 250);
        check("blocked network backs off", b.Stored == 0);
        cached.Wake(new(1,0));
        cached.Run(rotation, paths.Add, 250, 250);
        cached.Run(rotation, paths.Add, 500, 250);
        check("chest change wakes route and reuses animation path", b.Stored == 2 && ReferenceEquals(paths[0],paths[1]));
        boxes.Remove(new(1,0));
        cached.Run(rotation, null, 750, 250);
        check("stale chest reference never receives items", b.Stored == 2 && a.Items.Count == 1);
        Clear();
        var copper = new Rule(1,false,new[] { "(O)378" });
        var blockCopper = copper with { Exclude = true };
        Ports junction = new(Port.Auto, Port.Auto, Port.Auto, Port.Pull);
        tiles[Vector2.Zero] = junction with { Rules = new Routing(copper, copper, new Rule(-1), default) };
        a = Box(-1,0);
        b = Box(0,-1);
        c = Box(1,0);
        d = Box(0,1);
        a.Items.Add(new Item { QualifiedItemId = "(O)380", Stack = 5 });
        a.Items.Add(new Item { QualifiedItemId = "(O)378", Stack = 6 });
        var sorted = new Network(tiles.Select(t => (t.Key,t.Value)), t => boxes.GetValueOrDefault(t));
        for (int i = 0; i < 4; i++) sorted.Run(rotation,null);
        check("high filters skip other stacks and rotate within tier", b.Stored == 2 && c.Stored == 2 && d.Stored == 0
            && a.Items[0].Stack == 5 && b.Received == "(O)378");
        b.Space = c.Space = 2;
        sorted.Run(rotation,null);
        check("blocked high tier falls back to low", d.Stored == 1 && d.Received == "(O)380");
        check("both filters must agree", !Production.TryMove(a,d,copper,blockCopper) && d.Stored == 1);
        check("block list skips denied item", Production.TryMove(a,d,blockCopper,default) && d.Received == "(O)380");
        var loader = new Placed { QualifiedItemId = "(BC)13", LoadSucceeds = true };
        check("machine filter uses eligible input and restores hopper context", Production.TryMove(a,loader,default,copper)
            && loader.Loaded == "(O)378" && Placed.autoLoadFrom == null);

        Clear();
        tiles[Vector2.Zero] = new Ports(Port.Pull, Port.Auto, Port.Closed, Port.Pull)
            { Rules = new Routing(new Rule(-1), default, default, new Rule(1)) };
        a = Box(-1,0,2);
        c = Box(0,-1,2);
        b = Box(1,0);
        b.Space = 1;
        Run();
        check("high input wins last slot", a.Items.Count == 1 && c.Items.Count == 2);
        Clear();
        tiles[Vector2.Zero] = start.Set(Side.North, Port.Pull);
        a = Box(-1,0,10);
        c = Box(0,-1,10);
        b = Box(1,0);
        b.Space = 0;
        var intermittent = new Network(tiles.Select(t => (t.Key,t.Value)), t => boxes.GetValueOrDefault(t));
        for (int i = 0; i < 20; i++)
        {
            if (i % 2 == 0) b.Space++;
            intermittent.Run(rotation,null);
        }
        check("failed checks preserve equal source turns", a.Items.Count == 5 && c.Items.Count == 5);

        Clear();
        var allowWood = new Rule(0,false,new[] { "(O)388" });
        var allowStone = new Rule(0,false,new[] { "(O)390" });
        tiles[Vector2.Zero] = start with { Rules = new Routing(allowWood,default,default,default) };
        tiles[new(1,0)] = link;
        tiles[new(1,-1)] = link.Set(Side.West,Port.Auto) with { Rules = new Routing(default,default,default,allowStone) };
        a = Box(-1,0);
        b = Box(0,-1);
        a.Items.Add(new Item { QualifiedItemId = "(O)388", Stack = 1 });
        a.Items.Add(new Item { QualifiedItemId = "(O)390", Stack = 1 });
        Run();
        check("alternative Receive filters preserve first eligible slot and pulse", b.Received == "(O)388"
            && a.Items.Single().QualifiedItemId == "(O)390" && paths.Single().Count == 1);
        Run();
        check("both filtered routes to one chest work", b.Stored == 2 && a.Items.Count == 0);

        tiles[new(1,-1)] = link.Set(Side.West,Port.Pull);
        tiles[Vector2.Zero] = new Ports(Port.Pull,Port.Link,Port.Closed,Port.Auto)
            { Rules = new Routing(allowWood with { Exclude = true },default,default,default) };
        b.Items.Add(new Item { QualifiedItemId = "(O)388", Stack = 1 });
        Run();
        check("plain Pull cannot bypass blocked wood", a.Stored == 0);
        tiles[new(1,-1)] = link.Set(Side.West,Port.Pull) with
            { Rules = new Routing(default,default,default,allowWood with { Priority = 1 }) };
        b.Items.Add(new Item { QualifiedItemId = "(O)390", Stack = 1 });
        Run();
        check("multiple Pull tiers share one transfer budget", a.Stored == 1 && a.Received == "(O)388");
        Run();
        check("lower Pull tier remains usable", a.Stored == 2 && a.Received == "(O)390");

        tiles[new(1,-1)] = link.Set(Side.West,Port.Pull) with
            { Rules = new Routing(default,default,default,allowStone) };
        tiles[Vector2.Zero] = tiles[Vector2.Zero] with { Rules = new Routing(allowWood,default,default,default) };
        b.Items.Add(new Item { QualifiedItemId = "(O)388", Stack = 2 });
        b.Items.Add(new Item { QualifiedItemId = "(O)390", Stack = 1 });
        Run();
        check("alternative Pull filters preserve slot order", a.Received == "(O)388" && b.Items[0].Stack == 1);
        a.Reject = "(O)388";
        Run();
        check("alternative Pull skips rejected stack", a.Received == "(O)390" && b.Items.Count == 1
            && b.Items[0].QualifiedItemId == "(O)388" && paths.Single().Count == 3);

        var stale = new Placed { QualifiedItemId = "(BC)114", MinutesUntilReady = 30 };
        stale.lastInputItem.Value = new Placed { QualifiedItemId = "(O)388" };
        stale.lastOutputRuleId.Value = "Default";
        check("empty dark kiln accepts wood despite stale timer", Production.Idle(stale));
        stale.heldObject.Value = new Placed { QualifiedItemId = "(O)382" };
        check("kiln processing coal remains busy", !Production.Idle(stale));
        stale.heldObject.Value = null;
        stale.showNextIndex.Value = true;
        check("lit kiln remains busy", !Production.Idle(stale));
        stale.showNextIndex.Value = false;
        stale.readyForHarvest.Value = true;
        check("ready kiln remains busy", !Production.Idle(stale));
        stale.readyForHarvest.Value = false;
        stale.lastOutputRuleId.Value = "Custom";
        check("custom kiln recipe timer is respected", !Production.Idle(stale));
        stale.lastOutputRuleId.Value = "Default";
        stale.QualifiedItemId = "(BC)13";
        check("unknown furnace recipe stays busy", !Production.Idle(stale));
        stale.lastOutputRuleId.Value = "Default_CopperOre";
        check("mismatched input stays busy", !Production.Idle(stale));
        stale.lastInputItem.Value = new Placed { QualifiedItemId = "(O)378" };
        check("furnace accepts a fresh batch without mutating its timer", Production.Idle(stale) && stale.MinutesUntilReady == 30);
        stale.lastInputItem.Value = null;
        check("no previous input keeps timer", !Production.Idle(stale));

        var chipper = new WoodChipper { QualifiedItemId = "(BC)211" };
        var kiln = new Placed { QualifiedItemId = "(BC)114", Cost = 10 };
        var wood = new Placed { QualifiedItemId = "(O)388", Stack = 20 };
        chipper.heldObject.Value = wood;
        chipper.depositedItem.Value = new Placed();
        chipper.readyForHarvest.Value = true;
        check("invalid machine input untouched", !Production.TryMove(chipper,kiln) && wood.Stack == 20);
        chipper.MinutesUntilReady = 50;
        chipper.lastInputItem.Value = new Placed { QualifiedItemId = "(O)709" };
        chipper.lastOutputRuleId.Value = "Default";
        kiln.LoadSucceeds = true;
        kiln.MinutesUntilReady = 1;
        check("busy target preserves product", !Production.TryMove(chipper,kiln) && wood.Stack == 20);
        kiln.MinutesUntilReady = 0;
        check("handoff respects filter", !Production.TryMove(chipper,kiln,copper,default) && wood.Stack == 20);
        check("partial handoff leaves original stack ready", Production.TryMove(chipper,kiln) && wood.Stack == 10
            && ReferenceEquals(wood,chipper.heldObject.Value) && chipper.readyForHarvest.Value && chipper.MinutesUntilReady == 50 && chipper.depositedItem.Value != null);
        check("final handoff resets source", Production.TryMove(chipper,kiln) && chipper.heldObject.Value == null
            && !chipper.readyForHarvest.Value && chipper.Reset && chipper.MinutesUntilReady == 0 && chipper.depositedItem.Value == null);
        check("empty machine cannot duplicate", !Production.TryMove(chipper,kiln));
        Clear();
        tiles[new(0,0)] = start;
        tiles[new(1,0)] = default;
        tiles[new(2,0)] = default;
        a = Box(-1,0,4);
        b = Box(3,0);
        Run();
        check("one pull serves a remote automatic destination", b.Stored == 1 && paths.Single().Count == 3);
        tiles[new(1,0)] = new Ports().Set(Side.East,Port.Closed);
        Run();
        check("closed link stops automatic deliveries", b.Stored == 1);
        Clear();
        tiles[new(0,0)] = start.Set(Side.North, Port.Auto) with { Rules = new Routing(new Rule(-1,false,new[]{"(O)378"}),default,default,default) };
        tiles[new(1,0)] = default;
        tiles[new(1,-1)] = default;
        a = Box(-1,0,3);
        b = Box(0,-1);
        Run();
        check("second auto cannot bypass a filter on the same chest", b.Stored == 0 && a.Items.Count == 3);
        Clear();
        tiles[Vector2.Zero] = start with { Bridge = true };
        a = Box(-1,0,2);
        b = Box(1,0);
        c = Box(0,-1);
        Run();
        check("automatic receiving respects bridge lanes", b.Stored == 1 && c.Stored == 0);
        Clear();
        tiles[Vector2.Zero] = start.Set(Side.North,Port.Auto) with { Rules = new Routing(new Rule(1),default,default,default) };
        a = Box(-1,0,2);
        b = Box(1,0);
        c = Box(0,-1);
        c.Space = 1;
        Run();
        check("high auto preferred ahead of normal auto", c.Stored == 1 && b.Stored == 0);
        Run();
        check("auto receives overflow after high auto fills", b.Stored == 1);
        var clock = new TransferClock(250);
        int operations = 0;
        for (int frame = 0; frame <= 600; frame++)
            if (clock.Due(frame * 1000L / 60, true)) operations++;
        check("40 updates per 10 seconds at 60 fps", operations == 40);
        check("paused time cannot build up transfers", !clock.Due(20000,false)
            && !clock.Due(30000,true) && !clock.Due(30249,true) && clock.Due(30250,true));
        check("stall causes no catch-up burst", clock.Due(40000,true) && !clock.Due(40001,true));
        check("interval range", new TransferClock(0).Interval == 50 && new TransferClock(99999).Interval == 5000);
        Clear();
        for (int x = 0; x < 1000; x++) tiles[new(x,0)] = x == 0 ? start : x == 999 ? end : default;
        Box(-1,0,1);
        Box(1000,0);
        Run();
        check("1000-tile route without recursion", paths.Single().Count == 1000);
        var longLine = new Network(tiles.Select(p => (p.Key, p.Value)), t => boxes.GetValueOrDefault(t));
        var supply = (Chest)boxes[new(-1,0)];
        var target = (Chest)boxes[new(1000,0)];
        supply.Items.Add(new Item { Stack = 20000 });
        target.Space = 30000;
        Action<List<Network.Hop>> animate = _ => { };
        for (int i = 0; i < 1000; i++) longLine.Run(rotation, animate);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) longLine.Run(rotation, animate);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        timer.Stop();
        check("steady state long route preserves count", target.Stored == 11001 && supply.Items[0].Stack == 9000);
        Console.WriteLine($"Cached 1000-tile route, 10000 moves: {timer.Elapsed.TotalMilliseconds:F2} ms, {allocated / 10000.0:F1} B/move including simulated item");
    }
}
