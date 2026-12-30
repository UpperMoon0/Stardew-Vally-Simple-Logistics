using Microsoft.Xna.Framework;
using StardewValley.Objects;
using Machine = StardewValley.Object;

namespace NsTut.Automation;

internal static class StationChecks
{
    internal static void Run(Action<string, bool> check)
    {
        static Chest Box(string id = "130") => new() { QualifiedItemId = "(BC)" + id, Space = 36 };
        static Machine Device(string id) => new() { QualifiedItemId = "(BC)" + id };
        foreach (string id in "154 DeluxeWormBin 10 117 246 231 9 280 127 160 128 MushroomLog 105 264 165".Split(' '))
        {
            var obj = Device(id);
            check(id + " output only", Production.Endpoint(obj) && Production.CanPull(obj) && !Production.CanLoad(obj));
        }
        foreach (string id in new[] { "101", "254", "156" })
        {
            var nest = Device(id);
            nest.readyForHarvest.Value = true;
            nest.heldObject.Value = new Machine { Stack = 1 };
            check(id + " keeps egg", Production.CanLoad(nest) && !Production.CanSupply(nest)
                && !Production.TryMove(nest,Box()) && nest.heldObject.Value != null);
        }

        var line = Ports.Shut.Set(Side.North, Port.Pull).Set(Side.South, Port.Both);
        foreach (string id in new[] { "154", "DeluxeWormBin" })
        {
            var bin = Device(id);
            bin.heldObject.Value = new Machine { QualifiedItemId = id == "154" ? "(O)685" : "(O)DeluxeBait",
                Category = -21, Stack = 2 };
            bin.readyForHarvest.Value = true;
            var pot = new CrabPot();
            var map = new Network(new[] { (Vector2.Zero, line) },
                t => t == -Vector2.UnitY ? bin : t == Vector2.UnitY * 3 ? pot : null, t => t.Y > 1);
            int starts = NativeStation.Restarts;
            map.Run(new(), null);
            map.Run(new(), null);
            check(id + " partial bait stays ready", pot.bait.Value != null && bin.heldObject.Value?.Stack == 1
                && bin.readyForHarvest.Value && NativeStation.Restarts == starts);
            pot.bait.Value = null;
            map.Run(new(), null);
            check(id + " restarts once after final bait", pot.bait.Value != null && bin.heldObject.Value == null
                && !bin.readyForHarvest.Value && NativeStation.Restarts == starts + 1);
        }

        var a = Box("256");
        var b = Box("256");
        b.Items = a.Items;
        a.Items.Add(new Machine { Stack = 3, QualifiedItemId = "(O)184" });
        check("shared inventory rejects self-transfer", !Production.TryMove(a,b) && a.Items[0].Stack == 3);
        var sink = Box();
        var shared = new Network(new[] { (Vector2.Zero, line.Set(Side.West,Port.Pull).Set(Side.South,Port.Auto)) },
            t => t == -Vector2.UnitY ? a : t == -Vector2.UnitX ? b : t == Vector2.UnitY ? sink : null);
        shared.Run(new(),null);
        check("two Junimo lids get one transfer turn", sink.Stored == 1 && a.Items[0].Stack == 2);
        var wakeTurns = new Network.Rotation();
        a.Items.Clear();
        shared.Run(wakeTurns, null, 0, 250);
        b.Items.Add(new Machine { Stack = 1, QualifiedItemId = "(O)184" });
        shared.Run(wakeTurns, null, 250, 250);
        check("empty shared inventory network backs off", sink.Stored == 1);
        shared.Wake(-Vector2.UnitX);
        shared.Run(wakeTurns, null, 250, 250);
        check("noncanonical Junimo lid wakes source network immediately", sink.Stored == 2 && a.Items.Count == 0);
        a.Items.Add(new Machine { Stack = 2, QualifiedItemId = "(O)184" });
        var incoming = Box();
        incoming.Items.Add(new Machine { Stack = 1, QualifiedItemId = "(O)184" });
        var southLid = Box("256");
        var westLid = Box("256");
        westLid.Items = southLid.Items;
        westLid.Space = southLid.Space = 0;
        var receiveShared = new Network(new[] { (Vector2.Zero, line.Set(Side.West, Port.Auto).Set(Side.South, Port.Auto)) },
            t => t == -Vector2.UnitY ? incoming : t == -Vector2.UnitX ? westLid : t == Vector2.UnitY ? southLid : null);
        var receiveTurns = new Network.Rotation();
        receiveShared.Run(receiveTurns, null, 0, 250);
        westLid.Space = southLid.Space = 36;
        receiveShared.Run(receiveTurns, null, 250, 250);
        check("full shared destination backs off", incoming.Items.Count == 1);
        receiveShared.Wake(-Vector2.UnitX);
        receiveShared.Run(receiveTurns, null, 250, 250);
        check("noncanonical Junimo lid wakes destination network immediately", incoming.Items.Count == 0
            && southLid.Stored + westLid.Stored == 1);
        var other = Box("256");
        other.Items.Add(new Machine { Stack = 1, QualifiedItemId = "(O)185" });
        var routes = line.Set(Side.West, Port.Pull).Set(Side.South, Port.Auto) with {
            Rules = new Routing().Set(Side.North, new Rule(Items:new[]{"(O)184"}))
                .Set(Side.West, new Rule(Items:new[]{"(O)185"})) };
        var separate = Box();
        new Network(new[] { (Vector2.Zero,routes) }, t => t == -Vector2.UnitY ? a
            : t == -Vector2.UnitX ? other : t == Vector2.UnitY ? separate : null).Run(new(),null);
        check("distinct global inventories stay separate", separate.Stored == 2 && other.Items.Count == 0);
        a.Items[0].Stack = 2;
        var left = Box("256");
        left.Items.Add(new Machine { Stack = 1, QualifiedItemId = "(O)184" });
        left.Items.Add(new Machine { Stack = 1, QualifiedItemId = "(O)185" });
        var right = Box("256");
        right.Items = left.Items;
        var filtered = new Network(new[] { (Vector2.Zero, routes) }, t => t == -Vector2.UnitY ? left
            : t == -Vector2.UnitX ? right : t == Vector2.UnitY ? separate : null);
        var paths = new List<Side>();
        for (int i = 0; i < 2; i++) filtered.Run(new(), hops => paths.Add(hops[0].Flow.Pull));
        check("shared inventory pulse follows the filtered lid", paths.SequenceEqual(new[] {Side.North, Side.West}));

        var hopper = Box("275");
        var furnace = Device("13");
        furnace.LoadSucceeds = true;
        var stock = Box();
        stock.Items.Add(new Machine { QualifiedItemId = "(O)378", Stack = 1 });
        hopper.Items.Add(new Machine { QualifiedItemId = "(O)378", Stack = 1 });
        var bank = new Dictionary<Vector2,Machine> { [-Vector2.UnitY] = stock, [Vector2.UnitY] = hopper,
            [2 * Vector2.UnitY] = furnace };
        var lone = new Network(new[] { (Vector2.Zero, line.Set(Side.South,Port.Both)) },
            t => t.Y > 0 ? bank.GetValueOrDefault(t) : null);
        lone.RegisterHopper(Vector2.UnitY, hopper, furnace);
        lone.Run(new(),null);
        check("lone Both hopper leaves manual loading available", !lone.Automates(2*Vector2.UnitY,false) && furnace.Loads == 0);
        Network BuildFeed() => new(new[] { (Vector2.Zero, line.Set(Side.South,Port.Auto)) }, t => bank.GetValueOrDefault(t));
        var feed = BuildFeed();
        feed.RegisterHopper(Vector2.UnitY, hopper, furnace);
        feed.PendingMachine = tile => tile.Y == 2;
        feed.Run(new(),null);
        check("hopper waits for co-op guard", feed.Automates(2*Vector2.UnitY,false) && furnace.Loads == 0);
        check("last delivery left the supply chest", stock.Items.Count == 0);
        feed = BuildFeed();
        feed.RegisterHopper(Vector2.UnitY, hopper, furnace);
        hopper.Locked = true;
        feed.Run(new(),null);
        check("hopper waits for chest lock", furnace.Loads == 0);
        hopper.Locked = false;
        feed.Run(new(),null);
        check("hopper resumes after rebuild and lock", furnace.Loads == 1);
        var mini = Box("248");
        var allow = new Rule(0,false,new[]{"(O)184"});
        check("mini bin refuses default, block and nonmatching filters", !Production.TryMove(a,mini)
            && !Production.TryMove(a,mini,default,allow with { Exclude = true })
            && !Production.TryMove(a,mini,default,new Rule(0,false,new[]{"(O)685"})));
        mini.Locked = true;
        check("locked mini bin preserves source", !Production.TryMove(a,mini,default,allow) && a.Items[0].Stack == 2);
        mini.Locked = false;
        check("allowed mini shipment is one way", Production.TryMove(a,mini,default,allow)
            && mini.Stored == 1 && a.Items[0].Stack == 1 && !Production.CanPull(mini));
        var repeat = Device("10");
        repeat.lastOutputRuleId.Value = "Recalculate";
        repeat.heldObject.Value = new Machine { QualifiedItemId = "(O)184", Stack = 2 };
        repeat.readyForHarvest.Value = true;
        check("partial recalculated harvest is fixed after first delivery",
            Production.TryMove(repeat,mini,default,allow) && repeat.heldObject.Value?.Stack == 1
            && Production.TryMove(repeat,mini,default,allow) && !Production.TryMove(repeat,mini,default,allow)
            && mini.Stored == 3);
        var processor = Device("12");
        processor.lastOutputRuleId.Value = "Recalculate";
        processor.lastInputItem.Value = new Machine { QualifiedItemId = "(O)24" };
        processor.heldObject.Value = new Machine { QualifiedItemId = "(O)184", Stack = 2 };
        processor.readyForHarvest.Value = true;
        processor.MinutesUntilReady = 37;
        check("projected partial shipment preserves the remaining batch",
            Production.TryMove(processor,mini,default,allow) && processor.lastOutputRuleId.Value == null
            && processor.MinutesUntilReady == 37 && !Production.Idle(processor));
        check("final projected shipment retires timer without recipe history",
            Production.TryMove(processor,mini,default,allow) && !Production.TryMove(processor,mini,default,allow)
            && mini.Stored == 5 && processor.MinutesUntilReady == 0 && Production.Idle(processor));
        foreach (var id in new[]{"265","Anvil"})
            check(id + " requires explicit allow", !Production.Enabled(Device(id),default)
                && !Production.Enabled(Device(id),allow with { Exclude = true }) && Production.Enabled(Device(id),allow));
        var grabber = Device("165");
        grabber.heldObject.Value = a;
        grabber.showNextIndex.Value = true;
        a.Locked = true;
        check("locked auto-grabber waits", !Production.TryMove(grabber,sink) && grabber.showNextIndex.Value);
        a.Locked = false;
        check("auto-grabber clears indicator after last item", Production.TryMove(grabber,sink)
            && !grabber.showNextIndex.Value && a.Items.Count == 0 && grabber.heldObject.Value == a);
    }
}
