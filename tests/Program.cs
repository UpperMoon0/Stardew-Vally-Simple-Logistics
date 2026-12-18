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

Pipe? saved = null;
var menu = new PipeMenu(default, value => saved = value);
void Click(int x, int y) => menu.receiveLeftClick(menu.xPositionOnScreen + x, menu.yPositionOnScreen + y);
Click(85, 200); // west
Click(399, 200); // west
Click(432, 376);
Check("same-side selection blocks save", saved is null && !menu.Closed);
Click(587, 200); // east
Check("selection is a draft", saved is null);
Click(432, 376);
Check("save applies both directions", saved == east && menu.Closed);

menu = new PipeMenu(east, value => saved = value);
Click(179, 200);
Click(240, 376);
Check("cancel discards changes", saved == east && menu.Closed);
menu = new PipeMenu(east, value => saved = value);
Click(179, 144);
menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Escape);
Check("escape discards changes", saved == east && menu.Closed);
menu = new PipeMenu(east, value => saved = value);
Game1.uiViewport = new(0, 0, 800, 600);
menu.gameWindowSizeChanged(default, Game1.uiViewport);
Check("resize recenters", menu.xPositionOnScreen == 64 && menu.yPositionOnScreen == 80);
Click(493, 200);
Click(432, 376);
Check("off disables and preserves other side", saved == new Pipe(Side.West, Side.Off));

foreach (Side pull in Enum.GetValues<Side>())
foreach (Side outputSide in Enum.GetValues<Side>())
{
    var candidate = new Pipe(pull, outputSide);
    if (pull != Side.Off && pull == outputSide) continue;
    saved = null;
    menu = new PipeMenu(default, value => saved = value);
    void Select(int center, Side side)
    {
        var (x, y) = side == Side.Off ? (0, 0) : Pipe.Offset(side);
        Click(center + 94 * x, 200 + 56 * y);
    }
    Select(179, pull);
    Select(493, outputSide);
    Click(432, 376);
    if (saved != candidate) throw new Exception($"Failed selection {candidate}");
}
Check("all 21 valid direction pairs", true);
