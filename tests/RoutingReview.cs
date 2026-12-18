// Both checks run before reporting failures. Uses the repository's existing doubles.
using Microsoft.Xna.Framework;
using NsTut.Automation;
using StardewValley;
using StardewValley.Objects;

internal static class RoutingReview
{
    public static void Run(Action<string,bool> check)
    {
        Chest Box(string? id = null)
        {
            var chest = new Chest { QualifiedItemId = "(BC)130", Space = 100 };
            if (id != null) chest.Items.Add(new Item { QualifiedItemId = id, Stack = 100 });
            return chest;
        }
        const string wood = "(O)388", stone = "(O)390";
        var a = Box(wood);
        var b = Box(wood);
        var c = Box(stone);
        var x = Box();
        var y = Box();
        var boxes = new Dictionary<Vector2, Chest>
        {
            [new(0,-1)] = a, [new(1,-1)] = b, [new(2,-1)] = c,
            [new(0,1)] = x, [new(2,1)] = y
        };
        Ports Pull(string? filter = null)
        {
            var pipe = default(Ports).Set(Side.North, Port.Pull);
            if (filter == null) return pipe;
            return pipe with { Rules = default(Routing).Set(Side.South, new Rule(Items: new[] { filter })) };
        }
        var line = new Network(new[] {
            (Vector2.Zero, Pull(wood)), (new Vector2(1,0), Pull()), (new Vector2(2,0), Pull(stone))
        }, t => boxes.GetValueOrDefault(t));
        var rotation = new Network.Rotation();
        for (int i = 1; i <= 20; i++)
        {
            x.Space = i;
            line.Wake(new(0,1));
            line.Run(rotation, null, i * 250, 250);
        }
        int Sent(Chest chest) => 100 - chest.Items.Sum(item => item.Stack);
        Console.WriteLine($"Mixed outputs, sent A={Sent(a)}, B={Sent(b)}, C={Sent(c)}");
        bool fair = Sent(a) == 10 && Sent(b) == 10 && Sent(c) == 20 && x.Stored == 20 && y.Stored == 20;

        var sink = Box();
        boxes = new() { [new(-1,0)] = Box(wood), [new(0,-1)] = sink };
        var route = new Network(new[] {
            (Vector2.Zero, default(Ports).Set(Side.West, Port.Pull)),
            (new Vector2(1,0), default(Ports)), (new Vector2(1,-1), default(Ports))
        }, t => boxes.GetValueOrDefault(t));
        var lengths = new List<int>();
        route.Run(new(), path => lengths.Add(path.Count));
        Console.WriteLine($"Pulse lengths [{string.Join(",", lengths)}], expected [1]");
        bool direct = sink.Stored == 1 && lengths.SequenceEqual(new[] { 1 });
        check("equal wood sources share constrained output while stone flows", fair);
        check("nearest equivalent connection to the same chest wins", direct);

        boxes = new() { [new(-1,0)] = Box(), [new(0,-1)] = Box(wood) };
        var reversed = new[] {
            (Vector2.Zero, Pull()), (new Vector2(1,0), default(Ports)),
            (new Vector2(1,-1), default(Ports).Set(Side.West,Port.Pull))
        };
        lengths.Clear();
        new Network(reversed,t => boxes.GetValueOrDefault(t)).Run(new(), path => lengths.Add(path.Count));
        check("nearest equivalent Pull wins", lengths.SequenceEqual(new[] { 1 }));
        var machine = new StardewValley.Object { QualifiedItemId = "(BC)13" };
        var rejected = new Network(reversed,t => t == new Vector2(-1,0) ? machine : boxes.GetValueOrDefault(t));
        rejected.Run(new(),null);
        check("equivalent sides try a rejected recipe once", machine.Loads == 1);
    }
}
