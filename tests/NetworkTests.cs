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
        var end = new Ports().Set(Side.East, Port.Send);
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
        tiles[new(0,1)] = new Ports().Set(Side.South,Port.Send);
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
        tiles[new(1,0)] = link.Set(Side.East, Port.Send);
        tiles[new(0,1)] = link;
        tiles[new(1,1)] = link;
        a = Box(-1,0,2);
        b = Box(2,0);
        Run();
        check("loop uses shortest route once", paths.Single().Count == 2 && b.Stored == 1);
        tiles[new(1,0)] = link.Set(Side.East, Port.Send).Set(Side.West, Port.Closed);
        Run();
        check("alternate route follows closed edge", paths.Single().Count == 4 && b.Stored == 2);
        Clear();
        tiles[new(0,0)] = new Ports(Port.Pull,Port.Link,Port.Closed,Port.Closed);
        tiles[new(1,0)] = link;
        tiles[new(1,-1)] = link.Set(Side.West, Port.Send);
        a = Box(0,-1,3);
        Run();
        check("same chest cannot feed itself", paths.Count == 0 && a.Items.Count == 3);
        Clear();
        tiles[new(0,0)] = new Ports();
        Box(-1,0,3);
        Box(1,0);
        Run();
        check("unconfigured endpoints never transfer", paths.Count == 0);
        Clear();
        for (int x = 0; x < 1000; x++) tiles[new(x,0)] = x == 0 ? start : x == 999 ? end : default;
        Box(-1,0,1);
        Box(1000,0);
        Run();
        check("1000-tile route without recursion", paths.Single().Count == 1000);
    }
}
