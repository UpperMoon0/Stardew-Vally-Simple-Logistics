using StardewValley.GameData.Machines;
using NsTut.Automation;
using StardewValley;
using StardewValley.Objects;
using Machine = StardewValley.Object;

void Check(string name, bool ok)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {name}");
}

var east = new Pipe(Side.West, Side.East);
var west = new Pipe(Side.East, Side.West);
var input = new Chest { QualifiedItemId = "(BC)130", Space = 10 };
var furnace = new Machine { QualifiedItemId = "(BC)13" };
Machine? Neighbor(Side side) => side switch
{
    Side.West => input, Side.East => furnace, _ => null
};
foreach (var invalid in new Pipe[] { default, new(Side.West, Side.Off), new(Side.Off, Side.East),
    new(Side.West, Side.West), new(Pipe.Read("unknown"), Side.East) })
    Production.Transfer(invalid, _ => throw new Exception("inactive pipe accessed inventory"));
Check("disabled pipes skip all inventory access", true);
Check("side cycle", Pipe.Next(Side.West) == Side.Off && Pipe.Next(Side.Off) == Side.North);
Check("tile offsets", Pipe.Offset(Side.North) == (0,-1) && Pipe.Offset(Side.West) == (-1,0)
    && Pipe.Offset(Side.South) == (0,1) && Pipe.Offset(Side.East) == (1,0));
Production.Transfer(new Pipe(Side.North, Side.East), Neighbor);
Production.Transfer(west, Neighbor);
Check("missing source and reversed pipe cannot feed", furnace.Loads == 0);
Production.Transfer(east, Neighbor);
Check("configured pull requests one load", furnace.Loads == 1);
furnace.MinutesUntilReady = 10;
Production.Transfer(east, Neighbor);
Check("busy machine", furnace.Loads == 1);
furnace.MinutesUntilReady = 0;
furnace.heldObject.Value = new Machine { Stack = 3 };
Production.Transfer(west, Neighbor);
Check("unfinished product stays put", input.Stored == 0);
furnace.readyForHarvest.Value = true;
Production.Transfer(east, Neighbor);
Check("feed pipe cannot collect", input.Stored == 0 && furnace.Loads == 1);
input.Space = 0;
Production.Transfer(west, Neighbor);
Check("blocked output", furnace.heldObject.Value.Stack == 3 && MachineDataUtility.Count == 0);
input.Space = 2;
Production.Transfer(west, Neighbor);
Check("partial transfer", furnace.heldObject.Value.Stack == 1 && furnace.readyForHarvest.Value
    && input.Stored == 2 && MachineDataUtility.Count == 2);
input.Space = 3;
Production.Transfer(west, Neighbor);
Check("collection does not reload", furnace.Reset && furnace.heldObject.Value is null
    && !furnace.readyForHarvest.Value && input.Stored == 3 && furnace.Loads == 1 && MachineDataUtility.Count == 3);
furnace.QualifiedItemId = "(BC)10";
Production.Transfer(east, Neighbor);
Check("unsupported machine", furnace.Loads == 1);
var output = new Chest { QualifiedItemId = "(BC)232" };
input.Items.Add(new Item { Stack = 2 });
void Move() => Production.Transfer(east, side => side == Side.West ? input : output);
Move();
Check("full chest preserves source stack", input.Items[0].Stack == 2);
output.Space = 2;
Move();
Check("one item per tick", input.Items[0].Stack == 1 && output.Stored == 1);
Move();
Move();
Check("empty source cannot duplicate", input.Items.Count == 0 && output.Stored == 2);
