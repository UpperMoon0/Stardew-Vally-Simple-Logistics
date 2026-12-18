using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using Machine = StardewValley.Object;

namespace NsTut.Automation;

internal static class EndpointChecks
{
    internal static void Run(Action<string, bool> check)
    {
        var copper = new Rule(1, false, new[] { "(O)378" });
        var coal = new Rule(0, false, new[] { "(O)382" });
        foreach (var side in Ports.Sides)
        {
            var other = Ports.Opposite(side);
            var original = new Ports { Bridge = true, Rules = new Routing().Set(side, copper).Set(other, coal) }
                .Set(side, Port.Pull).Set(other, Port.Pull);
            var unplugged = original.Unplug(side);
            check($"unplug only {side}", unplugged[side] == Port.Auto && unplugged.Rules[side] == default
                && unplugged.Bridge && unplugged[other] == Port.Pull && unplugged.Rules[other] == coal
                && original.Set(side, Port.Auto).Unplug(side) == unplugged
                && original.Set(side, Port.Closed).Unplug(side)[side] == Port.Closed);
        }
        check("pull collars align with sprite bases", PipeArt.PullOffset(Side.North, false).Y == -12
            && PipeArt.PullOffset(Side.West, true).X == -4 && PipeArt.PullOffset(Side.East, true).X == 4
            && PipeArt.PullOffset(Side.South, true).Y == -24);

        var chest = new Chest { QualifiedItemId = "(BC)130" };
        var ore = new Item { QualifiedItemId = "(O)378", Stack = 6 };
        chest.Items.Add(ore);
        var kiln = new Machine { QualifiedItemId = "(BC)114" };
        var fuel = new Machine { QualifiedItemId = "(O)382", Stack = 1 };
        kiln.heldObject.Value = fuel;
        kiln.readyForHarvest.Value = true;
        var furnace = new Machine { QualifiedItemId = "(BC)13", Cost = 5, Fuel = 1, LoadSucceeds = true };
        var west = new Vector2(-1,0);
        var north = new Vector2(0,-1);
        var oreSide = Ports.Shut.Set(Side.West, Port.Pull).Set(Side.East, Port.Auto)
            with { Rules = new Routing().Set(Side.East, copper) };
        var fuelSide = Ports.Shut.Set(Side.North, Port.Pull).Set(Side.South, Port.Auto)
            with { Rules = new Routing().Set(Side.South, coal) };
        var items = new Dictionary<Vector2, Machine> { [west*2] = chest, [north*2] = kiln, [Vector2.Zero] = furnace };
        Network Make(Ports settings) => new(new[] { (north, settings), (west, oreSide) }, t => items.GetValueOrDefault(t));
        int pulses = 0;
        void RunNet(Network map) => map.Run(new(), _ => pulses++);
        bool waiting() => pulses == 0 && ore.Stack == 6 && kiln.heldObject.Value == fuel && furnace.Loaded == null;
        RunNet(Make(fuelSide with { Rules = fuelSide.Rules.Set(Side.North,copper) }));
        RunNet(Make(fuelSide with { Rules = fuelSide.Rules.Set(Side.South,copper) }));
        RunNet(Make(fuelSide.Set(Side.South, Port.Closed)));
        check("kiln respects filters and closed feeds", waiting());
        var net = Make(fuelSide);
        net.PendingMachine = tile => tile == north*2;
        RunNet(net);
        net.PendingMachine = null;
        chest.Locked = true;
        RunNet(net);
        chest.Locked = false;
        furnace.MinutesUntilReady = 20;
        RunNet(net);
        furnace.MinutesUntilReady = 0;
        items.Remove(north*2);
        RunNet(net);
        items[north*2] = kiln;
        check("no split load with pending, locked, busy or stale endpoints", waiting());
        var old = Machine.autoLoadFrom;
        RunNet(net);
        check("two independent feeds supply one furnace", pulses == 2 && ore.Stack == 1
            && furnace.Loaded == ore.QualifiedItemId && !kiln.readyForHarvest.Value
            && kiln.heldObject.Value == null && Machine.autoLoadFrom == old);

        var junction = new Ports().Set(Side.North, Port.Pull).Set(Side.West, Port.Pull);
        items[west] = chest;
        items[north] = kiln;
        items[new(1,0)] = furnace;
        var joined = new Network(new[] { (Vector2.Zero, junction) }, t => items.GetValueOrDefault(t));
        kiln.heldObject.Value = fuel;
        kiln.readyForHarvest.Value = true;
        fuel.Stack = 2;
        ore.Stack = 5;
        furnace.ThrowAfterConsumption = true;
        bool fault = false;
        joined.ReportFailure = (_,_) => fault = true;
        RunNet(joined);
        check("joint load accounts for consumption after exception", fault && chest.Items.Count == 0
            && fuel.Stack == 1 && kiln.readyForHarvest.Value && Machine.autoLoadFrom == old);
    }
}
