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
