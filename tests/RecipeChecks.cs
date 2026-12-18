using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using Machine = StardewValley.Object;

namespace NsTut.Automation;

internal static class RecipeChecks
{
    public static void Run(Action<string,bool> check)
    {
        const string copper = "(O)378", coal = "(O)382", wood = "(O)388";
        static Machine Source(bool machine, string id, int count, int quality = 0)
        {
            var item = new Machine { QualifiedItemId = id, Stack = count, Quality = quality };
            if (!machine)
            {
                var box = new Chest { QualifiedItemId = "(BC)130" };
                box.Items.Add(item);
                return box;
            }
            var result = new Machine { QualifiedItemId = "(BC)211" };
            result.heldObject.Value = item;
            result.readyForHarvest.Value = true;
            return result;
        }
        static int Left(Machine source) => source is Chest box ? box.Items.Sum(i => i.Stack)
            : source.heldObject.Value?.Stack ?? 0;
        static Machine Furnace() => new() { QualifiedItemId = "(BC)13", Cost = 5, Fuel = 1, LoadSucceeds = true };
        var join = new Ports().Set(Side.North, Port.Pull).Set(Side.West, Port.Pull);
        static Network Line(Ports ports, Machine north, Machine west, Machine east, Machine? south = null) =>
            new(new[] { (Vector2.Zero, ports) }, t => t.Y < 0 ? north : t.X < 0 ? west : t.X > 0 ? east : south);

        foreach (bool machineA in new[] { false, true })
        foreach (bool machineB in new[] { false, true })
        foreach (bool reverse in new[] { false, true })
        foreach (int priority in new[] { -1, 1 })
        {
            var ore = Source(machineA,copper,7);
            var fuel = Source(machineB,coal,2);
            var furnace = Furnace();
            var overflow = new Chest { QualifiedItemId = "(BC)130", Space = 10 };
            var ports = join with { Rules = new Routing().Set(Side.East,new Rule(priority))
                .Set(Side.South,new Rule(-priority,false,new[]{ coal })) };
            Line(ports, reverse ? ore : fuel, reverse ? fuel : ore, furnace, overflow).Run(new(),null);
            bool smelt = priority == 1;
            check($"mixed suppliers {machineA}/{machineB} order {reverse} furnace priority {priority}",
                Left(ore) == (smelt ? 2 : 7) && Left(fuel) == (smelt ? 1 : machineB ? 0 : 1)
                && overflow.Stored == (smelt ? 0 : machineB ? 2 : 1) && (furnace.Loaded == copper) == smelt);
        }

        var a = Source(true,wood,4);
        var b = Source(true,wood,8);
        var kiln = new Machine { QualifiedItemId = "(BC)114", Cost = 10, LoadSucceeds = true };
        Line(join,a,b,kiln).Run(new(),null);
        check("combine two partial machine outputs", Left(a) == 0 && Left(b) == 2 && kiln.Loaded == wood);
        a = Source(true,wood,4,1);
        b = Source(false,wood,8);
        Line(join,a,b,kiln).Run(new(),null);
        check("incompatible qualities stay separate", Left(a) == 4 && Left(b) == 8);

        var first = Source(false,copper,2);
        var second = Source(false,copper,3);
        var third = Source(true,coal,1);
        int pulses = 0;
        Line(join.Set(Side.South,Port.Pull), first, second, Furnace(), third).Run(new(), _ => pulses++);
        check("three suppliers exactly consumed", Left(first)+Left(second)+Left(third) == 0 && pulses == 3);
    }
}
