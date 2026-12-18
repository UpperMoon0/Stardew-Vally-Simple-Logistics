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
        var machineTile = new Vector2(1, 0);
        Network Line(Ports modes) => new(new[] { (Vector2.Zero, modes) },
            t => t == machineTile ? kiln : t == new Vector2(-1, 0) ? a : null);
        var feed = Line(new Ports { West = Port.Pull });
        var drain = Line(new Ports { East = Port.Pull });
        check("farmhand can harvest a machine fed by pipes", feed.Automates(machineTile, false)
            && !feed.Automates(machineTile, true));
        check("farmhand can load a machine emptied by pipes", drain.Automates(machineTile, true)
            && !drain.Automates(machineTile, false));
        check("incomplete and disconnected lines allow manual use",
            !Line(default).Automates(machineTile, false)
            && !Line(new Ports { East = Port.Pull, West = Port.Closed }).Automates(machineTile, true));
        var sync = new MachineSync();
        var harvestStamp = "H" + Guid.NewGuid().ToString("N");
        var loadStamp = "L" + Guid.NewGuid().ToString("N");
        sync.Set(machineTile, harvestStamp);
        int requests = 0;
        void Request(long id, MachineSync.Request request)
        {
            if (request.Location == "Farm" && request.Entries.Count == 1) requests++;
        }
        sync.Update("Farm", new() { 10, 11 }, 0, Request);
        check("newly connected machine waits for both farmhands", sync.Pending(machineTile)
            && requests == 2 && !sync.Pending(Vector2.Zero));
        drain.PendingMachine = sync.Pending;
        drain.Run(new Network.Rotation(), null);
        check("unconfirmed machine cannot be harvested", kiln.readyForHarvest.Value && a.Stored == 0);
        sync.Confirm(10, new[] { harvestStamp });
        sync.Update("Farm", new() { 10, 11 }, 500, Request);
        check("retry only the missing farmhand", sync.Pending(machineTile) && requests == 3);
        sync.Update("Farm", new() { 10 }, 501, Request);
        check("leaving the location releases a pending transfer", !sync.Pending(machineTile));
        sync.Set(machineTile, loadStamp);
        sync.Confirm(10, new[] { harvestStamp });
        check("previous role receipt cannot enable new direction", sync.Pending(machineTile));
        feed.PendingMachine = sync.Pending;
        kiln.readyForHarvest.Value = false;
        var savedProduct = kiln.heldObject.Value;
        kiln.heldObject.Value = null;
        feed.Run(new Network.Rotation(), null);
        check("unconfirmed machine cannot consume ingredients", kiln.Loads == 0 && a.Items[0].Stack == 3);
        kiln.readyForHarvest.Value = true;
        kiln.heldObject.Value = savedProduct;
        sync.Confirm(10, new[] { loadStamp });
        check("current role receipt releases input", !sync.Pending(machineTile));
        check("host stamp protects stale replica after local disconnection",
            MachineSync.Blocks(harvestStamp, true) && !MachineSync.Blocks(harvestStamp, false)
            && MachineSync.Blocks(loadStamp, false) && !MachineSync.Blocks(null, true));
        int previousRequests = requests;
        sync.Update("Farm", null, 600, Request, incompatible: true);
        check("incompatible peer pauses only machines without impossible requests",
            sync.Incompatible && sync.Pending(machineTile) && !sync.Pending(Vector2.Zero) && requests == previousRequests);
        sync.Update("Farm", null, 610, Request);
        check("incompatible peer departure resumes machines", !sync.Pending(machineTile));
        sync.Update("Farm", new() { 10 }, 620, Request);
        sync.Confirm(10, new[] { loadStamp });
        sync.Leave(10);
        sync.Update("Farm", new() { 10 }, 630, Request);
        check("reconnected farmer must confirm again", sync.Pending(machineTile));
        sync.Set(machineTile, harvestStamp);
        sync.Prune(new());
        check("removed machine leaves no pending guard", !sync.Pending(machineTile));
        var replies = new GuardReplies();
        MachineSync.Request Ask() => new() { Location = "Farm",
            Entries = new() { new() { Stamp = loadStamp }, new() { Stamp = harvestStamp } } };
        var received = new List<string>();
        replies.Observe(Ask(), 100, entry => entry.Stamp == loadStamp);
        replies.Flush("Farm", 105, _ => true, received.AddRange);
        check("manual changes have time to replicate before acknowledgement", received.Count == 0);
        replies.Flush("Farm", 106, _ => true, received.AddRange);
        check("only previously seen roles acknowledged", received.SequenceEqual(new[] { loadStamp }));
        replies.Observe(Ask(), 200, _ => true);
        replies.Flush("Farm", 206, _ => false, received.AddRange);
        replies.Observe(Ask(), 300, _ => true);
        replies.Flush("Town", 306, _ => true, received.AddRange);
        check("changed guards and warped farmhands cannot acknowledge", received.Count == 1 && !replies.Any);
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
