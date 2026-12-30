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
        static int Left(Machine source) => source is Chest box ? box.Items.Sum(i => i?.Stack ?? 0)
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

        foreach (bool reverse in new[] { true, false })
        {
            var local = (Chest)Source(false,copper,2);
            local.Items.Add(new Item { QualifiedItemId = coal, Stack = 1 });
            var partial = Source(false,copper,3);
            var restrict = join with { Rules = new Routing().Set(Side.East, new Rule(Items:new[] { copper })) };
            var filtered = Furnace();
            Line(restrict, reverse ? local : partial, reverse ? partial : local, filtered).Run(new(),null);
            check($"local auxiliary for filtered partial stock {reverse}", Left(local) == 0 && Left(partial) == 0
                && filtered.Loaded == copper);
        }
        var localOre = (Chest)Source(false,copper,5);
        localOre.Items.Add(new Item { QualifiedItemId = coal, Stack = 1 });
        var external = Source(true,coal,1);
        Line(join,external,localOre,Furnace()).Run(new(),null);
        check("use local fuel before separate kiln", Left(localOre) == 0 && Left(external) == 1);

        foreach (bool filtered in new[] { false, true })
        {
            var high = Source(false,copper,4);
            var low = (Chest)Source(false,copper,8);
            low.Items.Add(new Item { QualifiedItemId = coal, Stack = 1 });
            var rules = new Routing().Set(Side.North,new Rule(1)).Set(Side.West,new Rule(-1));
            if (filtered) rules = rules.Set(Side.East, new Rule(Items:new[] { copper }));
            Line(join with { Rules = rules },high,low,Furnace()).Run(new(),null);
            check($"fuel chest preserves higher ore priority filtered={filtered}",
                Left(high) == 0 && Left(low) == 7 && low.Items.Single().QualifiedItemId == copper);
        }

        // A custom machine can pool a cut across quality stars; the native
        // descriptor still reports its matching RequiredCount for each input.
        foreach (bool reverse in new[] { false, true })
        {
            var normal = (Chest)Source(false,copper,2);
            var gold = (Chest)Source(false,copper,3,2);
            gold.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
            var mixed = Furnace();
            mixed.PoolGrades = true;
            var filtered = join with { Rules = new Routing().Set(Side.East,new Rule(Items:new[]{copper})) };
            Line(filtered, reverse ? gold : normal, reverse ? normal : gold, mixed).Run(new(),null);
            check($"pooled mixed-quality primary can use its own filtered fuel {reverse}", Left(normal)==0 && Left(gold)==0 && mixed.Loaded==copper);
        }

        var rejectedNormal = (Chest)Source(false,copper,2);
        var rejectedGold = (Chest)Source(false,copper,3,2);
        rejectedGold.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
        var strict = Furnace();
        var strictFilter = join with { Rules = new Routing().Set(Side.East,new Rule(Items:new[]{copper})) };
        Line(strictFilter,rejectedNormal,rejectedGold,strict).Run(new(),null);
        check("vanilla still rejects mixed qualities without debiting private fuel", Left(rejectedNormal)==2 && Left(rejectedGold)==4 && strict.Loaded==null);

        var unusedPartial = (Chest)Source(false,copper,2);
        unusedPartial.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
        var fullOtherGrade = (Chest)Source(false,copper,5,2);
        var selectsComplete = Furnace();
        selectsComplete.PoolGrades = true;
        Line(strictFilter,unusedPartial,fullOtherGrade,selectsComplete).Run(new(),null);
        check("complete alternative grade does not take unused short owner's private fuel", Left(unusedPartial)==3
            && Left(fullOtherGrade)==5 && selectsComplete.Loaded==null);

        var unusedLowest = (Chest)Source(false,copper,2);
        unusedLowest.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
        var silver = (Chest)Source(false,copper,3,1);
        var highest = (Chest)Source(false,copper,3,2);
        var prefersHigher = Furnace();
        prefersHigher.PoolGrades = true;
        prefersHigher.PreferHighGrades = true;
        Line(strictFilter.Set(Side.South,Port.Pull),unusedLowest,silver,prefersHigher,highest).Run(new(),null);
        check("alternate partial grades cannot borrow unused grade's private fuel", Left(unusedLowest)==3
            && Left(silver)==3 && Left(highest)==3 && prefersHigher.Loaded==null);

        var donorA = (Chest)Source(false,copper,2);
        var donorB = (Chest)Source(false,copper,2);
        donorA.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
        donorB.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
        var otherGrade = (Chest)Source(false,copper,4,1);
        var needsTwoFuel = Furnace();
        needsTwoFuel.PoolGrades = true;
        needsTwoFuel.PreferHighGrades = true;
        needsTwoFuel.Fuel = 2;
        Line(strictFilter.Set(Side.South,Port.Pull),donorA,donorB,needsTwoFuel,otherGrade).Run(new(),null);
        check("pooled fallback cannot sponsor more owners than guaranteed grade consumption", Left(donorA)==3
            && Left(donorB)==3 && Left(otherGrade)==4 && needsTwoFuel.Loaded==null);

        var misleadingDonor = (Chest)Source(false,copper,2);
        misleadingDonor.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
        var alternative = (Chest)Source(false,copper,4,2);
        var misleading = Furnace();
        misleading.Cost = 4;
        misleading.DiagnosticCost = 5; // later rule has InvalidCountMessage
        misleading.PoolGrades = true;
        Line(strictFilter,misleadingDonor,alternative,misleading).Run(new(),null);
        check("larger diagnostic count cannot authorize a lower-cost alternative's private fuel", Left(misleadingDonor)==3
            && Left(alternative)==4 && misleading.Loaded==null);

        var firstCompleteDonor = (Chest)Source(false,copper,1);
        firstCompleteDonor.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
        var completesNormal = (Chest)Source(false,copper,4);
        var completeGold = (Chest)Source(false,copper,5,2);
        var prefersCompleteGold = Furnace();
        prefersCompleteGold.PoolGrades = true;
        prefersCompleteGold.PreferHighGrades = true;
        Line(strictFilter.Set(Side.South,Port.Pull),firstCompleteDonor,completesNormal,prefersCompleteGold,completeGold).Run(new(),null);
        check("complete local primary cannot donate filtered fuel to a different complete grade", Left(firstCompleteDonor)==0
            && Left(completesNormal)==0 && Left(completeGold)==5 && prefersCompleteGold.Loaded==copper);

        var unrelated = (Chest)Source(false,wood,1);
        var afterEmpty = (Chest)Source(false,copper,2);
        afterEmpty.Items.Add(new Item { QualifiedItemId=coal, Stack=1 });
        var afterEmptyGold = (Chest)Source(false,copper,3,2);
        var leavesEmpty = Furnace();
        leavesEmpty.PoolGrades = true;
        leavesEmpty.AppendEmptyOnReject = true;
        var mixedFilter = join with { Rules = new Routing().Set(Side.East,new Rule(Items:new[]{wood,copper})) };
        Line(mixedFilter.Set(Side.South,Port.Pull),unrelated,afterEmpty,leavesEmpty,afterEmptyGold).Run(new(),null);
        check("rejected custom load empty slot does not break later pooled private fuel", Left(unrelated)==1
            && Left(afterEmpty)==0 && Left(afterEmptyGold)==0 && leavesEmpty.Loaded==copper);

        var ownerA = (Chest)Source(false,copper,1);
        var ownerB = (Chest)Source(false,copper,1);
        var ownerC = (Chest)Source(false,copper,1);
        foreach(var owner in new[]{ownerA,ownerB,ownerC}) owner.Items.Add(new Item { QualifiedItemId=coal,Stack=1 });
        var selectsSmallerRule = Furnace();
        selectsSmallerRule.DescriptorCost = 3; // first matching native rule
        selectsSmallerRule.Cost = 2; // alternate declared rule selected by custom loader
        selectsSmallerRule.Fuel = 3;
        selectsSmallerRule.PoolGrades = true;
        var alternateRule = Line(strictFilter.Set(Side.South,Port.Pull),ownerA,ownerB,selectsSmallerRule,ownerC);
        int alternatePulses = 0, alternateErrors = 0;
        alternateRule.ReportFailure = (_,_) => alternateErrors++;
        alternateRule.Run(new(),_ => alternatePulses++);
        check("complete primary cannot sponsor more owners than another valid rule consumes", Left(ownerA)==2
            && Left(ownerB)==2 && Left(ownerC)==2 && selectsSmallerRule.Loaded==null
            && alternatePulses==0 && alternateErrors==0);

        var largeA = (Chest)Source(false,copper,999);
        var largeB = (Chest)Source(false,copper,999);
        var heavy = new Machine { QualifiedItemId = "(BC)HeavyFurnace", Cost = 25, Fuel = 3, LoadSucceeds = true };
        var oreOnly = join with { Rules = new Routing().Set(Side.East, new Rule(Items:new[]{copper})) };
        Line(oreOnly, largeA, largeB, heavy).Run(new(),null);
        check("no losses when pooled ore exceeds stack capacity", Left(largeA) == 999 && Left(largeB) == 999);
        largeA.Items.Add(new Item { QualifiedItemId = coal, Stack = 1 });
        largeB.Items.Add(new Item { QualifiedItemId = coal, Stack = 2 });
        Line(oreOnly, largeA, largeB, heavy).Run(new(),null);
        check("split private coal charges both filtered primary owners", Left(largeA) == 975 && Left(largeB) == 998
            && largeA.Items.Count == 1 && largeB.Items.Count == 1 && heavy.Loaded == copper);
        var preferred = Source(false,wood,4);
        var bulk = Source(false,wood,100);
        var batch = new Machine { QualifiedItemId = "(BC)114", Cost = 10, LoadSucceeds = true };
        var ranked = join with { Rules = new Routing().Set(Side.West,new Rule(1)).Set(Side.North,new Rule(-1)) };
        Line(ranked,bulk,preferred,batch).Run(new(),null);
        check("use partial high-priority stock before lower complete stacks", Left(preferred) == 0 && Left(bulk) == 94);

        // Separate lines. One passes a higher-priority machine that rejects its item.
        var top = new Vector2(0,-1);
        var left = new Vector2(-1,0);
        var spare = new Machine { QualifiedItemId = "(BC)114" };
        var smelter = Furnace();
        var oreFeed = Source(false,copper,5);
        var coalFeed = Source(true,coal,1);
        var sink = new Chest { QualifiedItemId = "(BC)130", Space = 10 };
        var objects = new Dictionary<Vector2,Machine>
        {
            [top*2] = coalFeed, [left*2] = oreFeed, [Vector2.Zero] = smelter,
            [left+top] = spare, [new(1,-1)] = sink
        };
        var x = Ports.Shut.Set(Side.West,Port.Pull).Set(Side.East,Port.Auto).Set(Side.North,Port.Auto)
            with { Rules = new Routing().Set(Side.North,new Rule(1)) };
        var y = Ports.Shut.Set(Side.North,Port.Pull).Set(Side.South,Port.Auto).Set(Side.East,Port.Auto)
            with { Rules = new Routing().Set(Side.East,new Rule(-1)) };
        var map = new Network(new[] { (top,y), (left,x) }, t => objects.GetValueOrDefault(t));
        var rotation = new Network.Rotation();
        coalFeed.readyForHarvest.Value = false;
        map.Run(rotation,null,0,250);
        map.Wake(left*2);
        coalFeed.readyForHarvest.Value = true;
        map.Run(rotation,null,250,250);
        check("wake synced feeds and retain offers through a rejected first choice",
            Left(oreFeed) == 0 && Left(coalFeed) == 0 && sink.Stored == 0 && smelter.Loaded == copper);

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
