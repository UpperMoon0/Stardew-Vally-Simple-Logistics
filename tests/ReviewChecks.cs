using Microsoft.Xna.Framework;
using NsTut.Automation;
using StardewValley;
using StardewValley.Objects;
using Machine = StardewValley.Object;

internal static class ReviewChecks
{
    public static void Run(Action<string,bool> check)
    {
        foreach (var id in new[] { "130", "232", "BigChest", "BigStoneChest" })
            check($"storage {id}", Production.Endpoint(new Chest { QualifiedItemId = "(BC)" + id }));
        foreach (var id in new[] { 12,15,24,16,17,19,13,211,114,20,163 })
            check($"machine {id}", Production.Endpoint(new Machine { QualifiedItemId = "(BC)" + id }));

        const string ore = "(O)378", wood = "(O)388";
        var allow = new Rule(1,false,new[] { ore });
        var json = default(Routing).Set(Side.North,allow).Encode();
        foreach (var malformed in new[] { "", "{}", json.Replace("Items","Itmes"), json.Replace("North","Up"),
            json.Replace("\"Items\":", "\"Other\":0,\"Items\":"),
            json.Replace("\"Priority\":1", "\"Priority\":1,\"Priority\":0"),
            json.Replace("\"Exclude\":false,", ""), json.Replace("\"HasFilter\":true", "\"HasFilter\":false") })
            if (malformed == json || Routing.TryRead(malformed,out var parsed) || parsed != default)
                throw new Exception("Accepted invalid settings " + malformed);
        check("damaged rules fail closed",true);
        foreach (int p in new[] { -2, 2 })
            check($"reject priority {p}", !Routing.TryRead(new Routing(new Rule(p),default,default,default).Encode(),out _));
        check("reject oversized filter", !Routing.TryRead(default(Routing).Set(Side.East,
            new Rule(Items:Enumerable.Repeat(ore,6).ToArray())).Encode(),out _));
        check("absent legacy rules and migrated Send",Routing.TryRead(null,out _)
            && Ports.Read("B3240",null,null) == new Ports(Port.Auto,Port.Pull,Port.Closed,Port.Auto,true));
        check("duplicate samples do not occupy a second slot",allow.Change(1,ore).Items?.Length == 1);

        var sheet = PipeArt.Build();
        foreach (var side in Ports.Sides)
        {
            var rect = PipeArt.Arrow(side,Port.Closed);
            check($"visible red warning {side}", Enumerable.Range(0,256).Any(i =>
                sheet[(rect.Y+i/16)*PipeArt.Width+rect.X+i%16] == new Color(202,58,43)));
        }

        Chest Box() => new() { QualifiedItemId = "(BC)BigChest", Space = 100 };
        var source = Box();
        var target = Box();
        var single = new Item { Stack = 1, QualifiedItemId = wood, Quality = 4 };
        var stack = new Item { Stack = 11, QualifiedItemId = ore, Quality = 2 };
        source.Items.Add(single);
        source.Items.Add(stack);
        target.Reject = wood;
        check("rejected first stack skips to metadata-preserving split", Production.TryMove(source,target)
            && target.Last?.Quality == 2 && stack.Stack == 10 && target.Stored == 1 && single.Stack == 1);
        target.Reject = null;
        check("singleton retains identity", Production.TryMove(source,target) && ReferenceEquals(single,target.Last));
        var furnace = new Machine { QualifiedItemId = "(BC)13", Cost = 5, Fuel = 1, LoadSucceeds = true };
        var old = Machine.autoLoadFrom = new();
        check("missing fuel consumes nothing", !Production.TryMove(source,furnace,allow)
            && stack.Stack == 10 && Machine.autoLoadFrom == old);
        source.Items.Add(new Item { QualifiedItemId = "(O)382", Stack = 2 });
        check("filtered recipe consumes exact ore and fuel", Production.TryMove(source,furnace,allow)
            && stack.Stack == 5 && source.Items[1].Stack == 1 && Machine.autoLoadFrom == old);
        furnace.ThrowOnLoad = true;
        bool threw = false;
        try { Production.TryMove(source,furnace); }
        catch (InvalidOperationException) { threw = true; }
        check("exception restores previous hopper", threw && Machine.autoLoadFrom == old);
        furnace.ThrowOnLoad = false;
        check("unfiltered load restores hopper and conserves counts", Production.TryMove(source,furnace)
            && source.Items.Count == 0 && Machine.autoLoadFrom == old && target.Stored == 2);
        Machine.autoLoadFrom = null;
        var chipper = new WoodChipper { QualifiedItemId = "(BC)211" };
        for (int i=0; i<3; i++)
        {
            chipper.depositedItem.Value = new Machine();
            chipper.heldObject.Value = new Machine { Stack = 10, QualifiedItemId = wood };
            chipper.readyForHarvest.Value = true;
            check($"chipper cycle {i+1}", Production.TryMove(chipper,target) && chipper.depositedItem.Value == null
                && !chipper.readyForHarvest.Value && target.Stored == 12 + 10*i);
        }

        source.Items.Add(single);
        var cells = new[] { (Vector2.Zero,default(Ports).Set(Side.West,Port.Pull)) };
        var world = new Dictionary<Vector2,Chest> { [new(-1,0)] = source, [new(1,0)] = target };
        Network Scan() => new(cells,t => world.GetValueOrDefault(t));
        var layout = new Layout { Map = Scan() };
        var replacement = world[new(-1,0)] = Box();
        replacement.Items.Add(new Item { Stack = 3 });
        layout.Map.Run(layout.Rotation,null);
        check("stale source cannot supply", source.Items.Count == 1 && replacement.Items[0].Stack == 3 && target.Stored == 32);
        layout.Reset();
        layout.Map = Scan();
        layout.Map.Run(layout.Rotation,null);
        check("rescan uses replacement", replacement.Items[0].Stack == 2 && target.Stored == 33);
        world.Remove(new(1,0));
        world[new(0,1)] = target;
        layout.Map.Run(layout.Rotation,null);
        check("moved chest rejects stale route", target.Stored == 33);
        layout.Reset();
        layout.Map = Scan();
        layout.Map.Run(layout.Rotation,null);
        check("rescan reaches moved chest", target.Stored == 34);
        var hops = new List<Network.Hop> { new(Vector2.Zero,new Pipe(Side.West,Side.East)) };
        for (int i=0; i<300; i++) layout.Animate(hops);
        layout.Advance(Environment.TickCount64);
        check("animation budget", layout.Pulses[Vector2.Zero].Count == 256);
        var other = new Layout { Map = Scan() };
        var before = layout.Rotation;
        layout.Reset();
        layout.Advance(Environment.TickCount64);
        check("reset drops layout, pulses and rotation without affecting another location",
            layout.Map == null && layout.Pulses.Count == 0 && layout.Rotation != before && other.Map != null);

        // Rebuild a long branched trunk with alternating cuts and many simultaneous inputs.
        var trunk = new Dictionary<Vector2,Ports>();
        world.Clear();
        for (int x = 0; x < 128; x++)
        {
            trunk[new(x,0)] = default(Ports).Set(Side.North,Port.Pull);
            var feeder = world[new(x,-1)] = Box();
            feeder.Items.Add(new Item { Stack = 20 });
            world[new(x,1)] = Box();
        }
        for (int pass = 0; pass < 12; pass++)
        {
            layout.Reset();
            trunk[new(63,0)] = trunk[new(63,0)].Set(Side.East, pass % 2 == 0 ? Port.Auto : Port.Closed);
            layout.Map = new Network(trunk.Select(p => (p.Key,p.Value)), t => world.GetValueOrDefault(t));
            layout.Map.Run(layout.Rotation,layout.Animate);
        }
        check("128 sources across repeated trunk changes conserve items",
            world.Values.Sum(box => box.Stored) == 128*12
            && world.Values.Sum(box => box.Items.Sum(i => i.Stack)) == 128*8);

        foreach (var (term, expected) in new[] { ("16","(O)16"), ("(o)16","(O)16"), ("Stone","(O)390"),
            ("(O)32","(O)32"), ("160","(O)160") })
        {
            Ports? result = null;
            var picker = new PipeMenu(default,p => result=p,new() { [Side.North] = "chest" },
                samples:new() { "(O)160", "(O)32" },
                name:id => id switch { "(O)160" => "Angler", "(O)16" => "Wild Horseradish", _ => "Stone" },
                catalog:() => new[] { "(O)32", "(O)34", "(O)390", "(O)16" },
                environmental:id => id is "(O)32" or "(O)34");
            void Click(int x,int y) => picker.receiveLeftClick(picker.xPositionOnScreen+x,picker.yPositionOnScreen+y);
            Click(380,390);
            picker.RecieveTextInput(term);
            picker.RecieveCommandInput((char)13);
            Click(631,495);
            check($"Enter selects {expected} for {term}", result?.Rules.North.Items?.Single() == expected);
        }

        var original = Game1.uiViewport;
        foreach (var view in new[] { new Rectangle(0,0,640,360), new Rectangle(0,0,480,540) })
        {
            Ports? result = null;
            var menu = new PipeMenu(default,p => result=p,new() { [Side.North] = "chest" },
                name:_ => new string('X',200));
            Game1.uiViewport = view;
            menu.gameWindowSizeChanged(original,view);
            void Click(int x,int y) => menu.receiveLeftClick(menu.xPositionOnScreen+x*menu.width/752,
                menu.yPositionOnScreen+y*menu.height/550);
            Click(490,175);
            Click(380,390);
            Click(480,492);
            Click(631,495);
            check($"scaled picker and save {view.Width}", menu.xPositionOnScreen >= 0 && menu.yPositionOnScreen >= 0
                && menu.width <= view.Width && menu.height <= view.Height && result?.North == Port.Pull
                && Game1.keyboardDispatcher.Subscriber == null);
        }
        Game1.uiViewport = original;
    }
}
