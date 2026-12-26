using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using NsTut.Automation;
using Machine = StardewValley.Object;

internal static class BothChecks
{
    public static void Run(Action<string,bool> check)
    {
        const string ore = "(O)378", bar = "(O)334", bait = "(O)685", fish = "(O)717";
        static Chest Box() => new() { QualifiedItemId = "(BC)130", Space = 99 };
        static Machine Stack(string id,int n = 1) => new() { QualifiedItemId = id, Stack = n };
        var config = Ports.Shut.Set(Side.East,Port.Both).Set(Side.West,Port.Both) with
        {
            Rules = new Routing().Set(Side.West,new Rule(1,false,new[]{ore})).Set(Side.East,new Rule(0,false,new[]{bar})),
            ReceiveRules = new Routing().Set(Side.West,new Rule(-1,false,new[]{bar})).Set(Side.East,new Rule(0,false,new[]{ore}))
        };
        var request = new PipeEdit { Location="Farm", Revision=Guid.NewGuid().ToString("N"),
            Modes=config.Encode(), Rules=config.Rules.Encode(), ReceiveRules=config.ReceiveRules.Encode() };
        check("Both network edit persists distinct priorities and filters",request.TryApply("Farm",request.Revision,out var saved)
            && saved.West == Port.Both && saved.Rules.West.Priority == 1 && saved.ReceiveRules.West.Priority == -1
            && saved.Receive(Side.West).Accepts(bar) && !saved.Receive(Side.West).Accepts(ore));
        request.ReceiveRules = null;
        check("missing Both rules fail closed",!request.TryApply("Farm",request.Revision,out _));
        check("closing and reopening preserves both directions",config.SelectMode(Side.West, Port.Closed)
            .SelectMode(Side.West,Port.Auto).SelectMode(Side.West,Port.Both) == config);
        var removed = config.Unplug(Side.West);
        check("removed Both connection resets both rule sets",removed.West == Port.Auto && removed.Rules.West == default
            && removed.ReceiveRules.West == default && removed.ReceiveRules.East == config.ReceiveRules.East);
        Game1.uiViewport = new(0,0,800,600);
        Ports edited = default;
        var menu = new PipeMenu(default, result => edited = result,
            new() { [Side.West] = "(BC)130" }, samples: new() { ore,bar });
        void Click(int x,int y) => menu.receiveLeftClick(menu.xPositionOnScreen+x,menu.yPositionOnScreen+y);
        Click(576,170); // Both, starting from Receive
        Click(622,228);
        Click(400,270);
        Click(380,390);
        Click(455,155);
        Click(420,228);
        Click(653,270);
        Click(380,390);
        Click(380,155);
        Click(630,490);
        check("Both editor saves independent lists and priorities",edited.West == Port.Both
            && edited.ReceiveRules.West.Priority == -1 && edited.ReceiveRules.West.Items?.Single() == bar
            && edited.Rules.West.Priority == 1 && edited.Rules.West.Items?.Single() == ore);
        var sheet = PipeArt.Build();
        foreach (var side in Ports.Sides)
        {
            var both = PipeArt.Marker(side,Port.Both,0,false)!.Value;
            var pull = PipeArt.Arrow(side,Port.Pull);
            check($"both fitting distinct on {side}",PipeArt.Connection(side,Port.Both,ConnectorProfile.Default,Ports.Shut).Tube.Width > 0
                && Enumerable.Range(0,256).Any(i => sheet[(both.Y+i/16)*PipeArt.Width+both.X+i%16]
                    != sheet[(pull.Y+i/16)*PipeArt.Width+pull.X+i%16]));
        }
        var left = new Vector2(-1,0);
        var right = new Vector2(1,0);
        var chest = Box();
        chest.Items.Add(Stack(ore,5));
        var furnace = new Machine { QualifiedItemId="(BC)13", LoadSucceeds=true, Cost=5 };
        var world = new Dictionary<Vector2,Machine> { [left]=chest, [right]=furnace };
        Network Map(Ports ports) => new(new[] { (Vector2.Zero,ports) }, t => world.GetValueOrDefault(t), t => t.X >= 2);
        var map = Map(config);
        check("Both guards loading and harvest",map.Automates(right,true) && map.Automates(right,false));
        map.Run(new(),null);
        check("Both loads furnace from one shared chest",chest.Items.Count == 0 && furnace.Loaded == ore);
        furnace.readyForHarvest.Value = true;
        furnace.heldObject.Value = Stack(bar);
        map.Run(new(),null);
        check("Both returns output on same pipe",chest.Received == bar && !furnace.readyForHarvest.Value);
        var other = Box();
        chest.Items.Add(Stack(ore,3));
        world[right] = other;
        var bilateral = Ports.Shut.Set(Side.East,Port.Both).Set(Side.West,Port.Both);
        Map(bilateral).Run(new(),null);
        check("no reversible Both chest bounce",other.Stored == 0 && chest.Items[0].Stack == 3);
        Map(config).Run(new(),null);
        check("Both allows non-reversible chest routes",other.Received == ore && chest.Items[0].Stack == 2);
        world.Clear();
        var pot = new CrabPot { QualifiedItemId="(O)710" };
        var stock = Box();
        var worms = Stack(bait,3);
        worms.Category = -21;
        stock.Items.Add(worms);
        world[left] = stock;
        world[right*3] = pot;
        var water = Map(bilateral);
        check("shoreline reaches first pot over bank and water", water.Extensions[(Vector2.Zero,Side.East)] == right*3
            && water.Automates(right*3,true) && water.Automates(right*3,false));
        water.Run(new(),null);
        water.Run(new(),null);
        check("bait once, never twice",worms.Stack == 2 && pot.bait.Value?.Stack == 1 && pot.bait.Value.QualifiedItemId == bait);
        pot.heldObject.Value = Stack(fish);
        pot.readyForHarvest.Value = true;
        pot.tileIndexToShow = 714;
        stock.Space = 0;
        water.Run(new(),null);
        check("full chest leaves catch and bait",pot.readyForHarvest.Value && pot.bait.Value != null && pot.heldObject.Value != null);
        stock.Space = 4;
        water.Run(new(),null);
        water.Run(new(),null);
        check("shoreline catches and rebaits",stock.Received == fish && !pot.readyForHarvest.Value && pot.heldObject.Value == null
            && pot.bait.Value != null && worms.Stack == 1 && pot.tileIndexToShow == 713);
        pot.bait.Value = null;
        pot.Luremaster = true;
        water.Run(new(),null);
        check("Luremaster consumes no bait",worms.Stack == 1 && pot.bait.Value == null);
        world[right] = Stack(ore);
        check("shore reach stops at blocked bank",Map(bilateral).Visible[Vector2.Zero].East == Port.Closed);
        world.Remove(right);
        world[right*2] = new CrabPot();
        check("nearest pot wins",Map(bilateral).Extensions[(Vector2.Zero,Side.East)] == right*2);
        world.Remove(right*2);
        world[right*3] = other;
        check("no distant chest connections",Map(bilateral).Visible[Vector2.Zero].East == Port.Closed);
        world.Remove(right*3);
        world[right*4] = pot;
        check("no unlimited reach",Map(bilateral).Visible[Vector2.Zero].East == Port.Closed);

        world.Clear();
        var store = Box();
        world[left] = store;
        var pond = new FarmPort { Anchor = right, Pond = true, Catch = Stack(fish,3) };
        world[right] = pond;
        var fishLine = Map(bilateral);
        check("pond guards only harvest",fishLine.Automates(right,true) && !fishLine.Automates(right,false));
        fishLine.PendingMachine = tile => tile == right;
        fishLine.Run(new(),null);
        check("pending farmhand guard keeps pond output",pond.Catch?.Stack == 3 && store.Stored == 0);
        fishLine.PendingMachine = null;
        store.Space = 1;
        fishLine.Run(new(),null);
        check("partial pond harvest keeps remainder",pond.Catch?.Stack == 2 && store.Stored == 1);
        fishLine.Run(new(),null);
        check("full destination preserves pond output",pond.Catch?.Stack == 2 && store.Stored == 1);
        store.Space = 10;
        fishLine.Run(new(),null);
        check("pond resumes after space opens",pond.Catch == null && store.Stored == 3);
        var millOutput = Box();
        millOutput.Items.Add(Stack(bar,2));
        world[right] = new FarmPort { Anchor = right, Output = millOutput, Locked = true };
        Map(bilateral).Run(new(),null);
        check("locked mill inventory is left alone",millOutput.Items[0].Stack == 2);
        world[right] = new FarmPort { Anchor = right, Output = millOutput };
        Map(bilateral).Run(new(),null);
        check("mill sends one finished item",millOutput.Items[0].Stack == 1 && store.Received == bar);
        world[right] = new FarmPort { Anchor = right, Shipping = true };
        check("shipping with no list has no active route",!Map(bilateral).Automates(right,false));
        check("shipping supports receive only",Map(config).Automates(right,false) && !Map(config).Automates(right,true));
        var block = config with { ReceiveRules = config.ReceiveRules.Set(Side.East, new Rule(0,true,new[]{ore})) };
        check("block lists never enable shipping",!Map(block).Automates(right,false));
        foreach (string id in new[]{"(BC)105","(BC)264"})
        {
            var tapped = Stack(id);
            world[right] = tapped;
            check("tapper only guards harvest " + id, Map(bilateral).Automates(right,true) && !Map(bilateral).Automates(right,false));
            check("idle tapper rejects input " + id,!Production.Idle(tapped));
        }
    }
}
