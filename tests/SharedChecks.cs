using Microsoft.Xna.Framework;
using NsTut.Automation;
using StardewValley;
using StardewValley.Objects;
using Machine = StardewValley.Object;

internal static class SharedChecks
{
    public static void Run(Action<string, bool> check)
    {
        var revision = Guid.NewGuid().ToString("N");
        var edit = new PipeEdit {
            Location = "Shed_A", X = 7, Y = 8, Revision = revision, Modes = "B0002",
            Rules = new Routing().Set(Side.West, new Rule(1, false, new[] { "(O)388" })).Encode()
        };
        check("shared bridge edit preserves priority and filter",
            edit.TryApply("Shed_A", revision, out var ports) && ports.Bridge && ports.West == Port.Pull
            && ports.Rules.West.Priority == 1 && !ports.Rules.West.Accepts("(O)390"));
        check("other building cannot accept same tile edit", !edit.TryApply("Shed_B", revision, out _));
        check("replaced or edited pipe rejects stale request", !edit.TryApply("Shed_A", Guid.NewGuid().ToString("N"), out _));
        check("uninitialized pipe rejects requests", !edit.TryApply("Shed_A", null, out _));
        edit.Modes = "B0003";
        check("legacy mode cannot arrive via network", !edit.TryApply("Shed_A", revision, out _));
        edit.Modes = "J0002";
        edit.Rules = "{}";
        check("invalid rules fail closed", !edit.TryApply("Shed_A", revision, out _));

        var pulses = new PulseBatch { Location = "Farm" };
        var route = new List<Network.Hop> {
            new(new(5,4), new(Side.West, Side.North)),
            new(new(5,3), new(Side.South, Side.East)),
            new(new(6,3), new(Side.West, Side.East))
        };
        pulses.Add(route);
        int count = 0;
        pulses.Play("Town", _ => count++);
        check("ignore pulse after warp", count == 0);
        pulses.Play("Farm", path => { if (path.SequenceEqual(route)) count++; });
        check("turning pulse roundtrip", count == 1);
        for (int i = 0; i < 100; i++) pulses.Add(route);
        check("bounded pulse count", pulses.Paths.Count == 64);
        pulses.Paths[0].Directions = "12X";
        pulses.Play("Farm", _ => count++);
        check("invalid directions ignored", count == 1);

        var a = new Chest { QualifiedItemId = "(BC)130", Locked = true };
        var b = new Chest { QualifiedItemId = "(BC)232", Space = 5 };
        a.Items.Add(new Item { Stack = 3 });
        var kiln = new Machine { QualifiedItemId = "(BC)114", LoadSucceeds = true };
        check("open input blocks hopper and chest transfers", !Production.CanSupply(a)
            && !Production.TryMove(a, kiln) && kiln.Loads == 0 && !Production.TryMove(a, b));
        a.Locked = false;
        b.Locked = true;
        kiln.readyForHarvest.Value = true;
        kiln.heldObject.Value = new Machine { Stack = 1 };
        check("open output blocks harvest and alternate slot transfer", !Production.TryMove(kiln, b)
            && kiln.readyForHarvest.Value && !Production.MoveSlot(a, b, 0) && a.Items[0].Stack == 3);
        b.Locked = false;
        var product = kiln.heldObject.Value;
        var stock = new Chest { QualifiedItemId = "(BC)130", Space = 1 };
        check("harvest is staged before moving between network parents",
            Production.TryMove(kiln, stock) && stock.Stored == 1 && !ReferenceEquals(stock.Last, product));
        var single = new Item { Stack = 1 };
        a.Items.Add(single);
        check("rejected singleton returns to original slot", !Production.MoveSlot(a, stock, 1)
            && a.Items.Count == 2 && ReferenceEquals(a.Items[1], single));
        var sparse = new Chest { QualifiedItemId = "(BC)130", Space = 1 };
        for (int i = 0; i < sparse.GetActualCapacity(); i++)
            sparse.Items.Add(i == 7 ? null! : new Item { Stack = 1 });
        bool detached = false;
        sparse.BeforeAdd = item => detached = !a.Items.Contains(item);
        check("singleton detached before chest compacts a vacant slot",
            Production.MoveSlot(a, sparse, 1) && detached && ReferenceEquals(single, sparse.Last));
        check("closed chest resumes without losing items", Production.TryMove(a, b)
            && a.Items[0].Stack == 2 && b.Stored == 1);
    }
}
