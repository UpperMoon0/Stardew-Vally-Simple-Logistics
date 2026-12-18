using Microsoft.Xna.Framework;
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
bool Transfer(Pipe pipe, Func<Side,Machine?> lookup)
{
    var ports = Ports.Read(null, pipe.Pull.ToString(), pipe.Output.ToString());
    var net = new Network(new[] { (Vector2.Zero, ports) }, tile =>
        lookup(Ports.Sides.Single(s => Network.Next(Vector2.Zero, s) == tile)));
    bool moved = false;
    net.Run(new Network.Rotation(), _ => moved = true);
    return moved;
}
foreach (var invalid in new Pipe[] { default, new(Side.West, Side.Off), new(Side.Off, Side.East),
    new(Side.West, Side.West), new(Pipe.Read("unknown"), Side.East) })
    Transfer(invalid, _ => throw new Exception("inactive pipe accessed inventory"));
Check("disabled pipes skip all inventory access", true);
Check("tile offsets", Pipe.Offset(Side.North) == (0,-1) && Pipe.Offset(Side.West) == (-1,0)
    && Pipe.Offset(Side.South) == (0,1) && Pipe.Offset(Side.East) == (1,0));
Transfer(new Pipe(Side.North, Side.East), Neighbor);
Transfer(west, Neighbor);
Check("missing source and reversed pipe cannot feed", furnace.Loads == 0);
Transfer(east, Neighbor);
Check("configured pull requests one load", furnace.Loads == 1);
furnace.MinutesUntilReady = 10;
Transfer(east, Neighbor);
Check("busy machine", furnace.Loads == 1);
furnace.MinutesUntilReady = 0;
furnace.heldObject.Value = new Machine { Stack = 3 };
Transfer(west, Neighbor);
Check("unfinished product stays put", input.Stored == 0);
furnace.readyForHarvest.Value = true;
Transfer(east, Neighbor);
Check("feed pipe cannot collect", input.Stored == 0 && furnace.Loads == 1);
input.Space = 0;
Transfer(west, Neighbor);
Check("blocked output", furnace.heldObject.Value.Stack == 3 && MachineDataUtility.Count == 0);
input.Space = 2;
Transfer(west, Neighbor);
Check("partial transfer", furnace.heldObject.Value.Stack == 1 && furnace.readyForHarvest.Value
    && input.Stored == 2 && MachineDataUtility.Count == 2);
input.Space = 3;
Transfer(west, Neighbor);
Check("collection does not reload", furnace.Reset && furnace.heldObject.Value is null
    && !furnace.readyForHarvest.Value && input.Stored == 3 && furnace.Loads == 1 && MachineDataUtility.Count == 3);
furnace.QualifiedItemId = "(BC)10";
Transfer(east, Neighbor);
Check("unsupported machine", furnace.Loads == 1);
var output = new Chest { QualifiedItemId = "(BC)232" };
input.Items.Add(new Item { Stack = 2 });
void Move() => Transfer(east, side => side == Side.West ? input : output);
Move();
Check("full chest preserves source stack", input.Items[0].Stack == 2);
output.Space = 2;
Move();
Check("one item per tick", input.Items[0].Stack == 1 && output.Stored == 1);
Move();
Move();
Check("empty source cannot duplicate", input.Items.Count == 0 && output.Stored == 2);

Ports? saved = null;
var menu = new PipeMenu(default, value => saved = value);
void Click(int x, int y) => menu.receiveLeftClick(menu.xPositionOnScreen + x, menu.yPositionOnScreen + y);
Click(420, 98);
Click(360, 305);
Click(460, 205);
Click(560, 155);
Check("menu changes are drafts", saved == null);
Click(430, 424);
var configured = new Ports(Port.Closed, Port.Send, Port.Auto, Port.Pull, true);
Check("bridge sides saved independently", saved == configured && menu.Closed);
menu = new PipeMenu(configured, value => saved = value);
Click(90, 98);
Click(230, 427);
Check("cancel preserves mode", saved == configured && menu.Closed);
menu = new PipeMenu(configured, value => saved = value);
Click(150, 152);
menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Escape);
Check("escape preserves sides", saved == configured && menu.Closed);
Game1.uiViewport = new(0, 0, 800, 600);
menu = new PipeMenu(default, value => saved = value);
menu.gameWindowSizeChanged(default, Game1.uiViewport);
Check("resize recenters", menu.xPositionOnScreen == 64 && menu.yPositionOnScreen == 54);
foreach (var side in Ports.Sides)
foreach (var mode in Enum.GetValues<Port>())
{
    var expected = configured.Set(side, mode);
    menu = new PipeMenu(configured, value => saved = value);
    Click(160 + (int)mode * 100, 155 + ((int)side - 1) * 50);
    Click(430, 424);
    if (saved != expected || Ports.Read(expected.Encode(), null, null) != expected)
        throw new Exception("Failed port menu or reload");
}
Check("all 20 port controls and reload", true);
Check("legacy direct route isolated", Ports.Read(null, "West", "East") == Ports.Shut.Set(Side.West, Port.Pull).Set(Side.East, Port.Send));
Check("old disabled stays disabled", Ports.Read(null, "Off", "East") == Ports.Shut);
Check("corrupt config fails closed", Ports.Read("B0009", null, null) == Ports.Shut);
Check("fresh pipe automatic", Ports.Read(null, null, null) == default);

furnace.QualifiedItemId = "(BC)13";
Ports Direct(Machine? from, Machine? to)
{
    var ports = Ports.Read(null, "West", "East");
    var net = new Network(new[] { (Vector2.Zero, ports) }, tile => tile.X < 0 ? from : to);
    return net.Visible[Vector2.Zero];
}
Check("missing target retracts only output", Direct(input, null) == Ports.Shut.Set(Side.West, Port.Pull));
Check("missing source retracts only input", Direct(null, furnace) == Ports.Shut.Set(Side.East, Port.Send));
Check("replacing endpoint restores route", Direct(input, furnace) == Ports.Read(null, "West", "East"));
Check("unsupported endpoint stays capped", Direct(input, new Machine()).East == Port.Closed);
Check("machine pair cannot transfer", !Production.TryMove(furnace, new Machine { QualifiedItemId = "(BC)12" }));

Check("failed recipe gives no pulse", !Transfer(east, Neighbor));
furnace.LoadSucceeds = true;
Check("machine accepts recipe", Transfer(east, Neighbor));
input.Items.Add(new Item { Stack = 1 });
bool TryMove() => Transfer(east, side => side == Side.West ? input : output);
Check("blocked chest gives no pulse", !TryMove());
output.Space++;
Check("only successful chest transfer pulses", TryMove() && !TryMove());
furnace.heldObject.Value = new Machine { Stack = 2 };
furnace.readyForHarvest.Value = true;
Check("blocked harvest gives no pulse", !Transfer(west, Neighbor));
input.Space++;
Check("partial harvest pulses", Transfer(west, Neighbor));

var sheet = PipeArt.Build();
var frames = new HashSet<Rectangle>();
for (int mask = 0; mask < 16; mask++)
foreach (bool bridge in new[] { false, true })
{
    var ports = Ports.Shut with { Bridge = bridge };
    foreach (var side in Ports.Sides)
        if ((mask & (1 << ((int)side - 1))) != 0) ports = ports.Set(side, Port.Link);
    var frame = PipeArt.Shape(ports);
    if (!frames.Add(frame)) throw new Exception("Frame collision");
    foreach (var side in Ports.Sides)
    {
        var (dx,dy) = Pipe.Offset(side);
        int x = frame.X + 7 + (dx > 0 ? 8 : 7) * dx;
        int y = frame.Y + 7 + (dy > 0 ? 8 : 7) * dy;
        if ((sheet[y * PipeArt.Width + x].A != 0) != (ports[side] == Port.Link))
            throw new Exception($"Wrong edge {side} for {ports}");
    }
}
Check("all junction and bridge masks", frames.Count == 32);
foreach (Side pull in Ports.Sides)
foreach (Side send in Ports.Sides)
{
    if (pull == send) continue;
    var route = new Pipe(pull, send);
    var visible = Ports.Shut.Set(pull, Port.Pull).Set(send, Port.Send);
    var idle = PipeArt.Shape(visible);
    var (ix, iy) = Pipe.Offset(pull);
    var (ox, oy) = Pipe.Offset(send);
    bool straight = ix == -ox && iy == -oy;
    var hover = PipeArt.Arrow(pull, Port.Pull);
    var arrow = PipeArt.Arrow(send, Port.Send);
    bool hasIn = false, hasOut = false;
    for (int y = 0; y < 16; y++)
    for (int x = 0; x < 16; x++)
    {
        var ink = sheet[(hover.Y + y) * PipeArt.Width + hover.X + x];
        hasIn |= ink == new Microsoft.Xna.Framework.Color(113, 249, 203);
        hasOut |= sheet[(arrow.Y + y) * PipeArt.Width + arrow.X + x] == new Microsoft.Xna.Framework.Color(255, 222, 117);
        if (straight)
        {
            var reference = sheet[(idle.Y + (ix == 0 ? 0 : y)) * PipeArt.Width + idle.X + (ix == 0 ? x : 0)];
            if (reference != sheet[(idle.Y + y) * PipeArt.Width + idle.X + x])
                throw new Exception("Straight pipe has a seam");
        }
    }
    if (!hasIn || !hasOut) throw new Exception($"Missing hover arrows on {route}");
    double last = -20;
    for (int i = 0; i < 15; i++)
    {
        var pt = PipeArt.PulsePoint(route, i / 14f, visible);
        int px = Math.Clamp((int)pt.X, 0, 15), py = Math.Clamp((int)pt.Y, 0, 15);
        var color = sheet[(idle.Y + py) * PipeArt.Width + idle.X + px];
        if (color.A == 0 || color.R == 64) throw new Exception("Pulse left tube");
        double sx = pt.X - 8, sy = pt.Y - 8;
        double u = sx * ix + sy * iy, v = sx * ox + sy * oy;
        double error = straight ? Math.Abs(sx * iy - sy * ix)
            : Math.Abs(Math.Sqrt((8-u)*(8-u) + (8-v)*(8-v)) - 8);
        if (error > .65 || v - u <= last || (i == 0 && u < 6.5) || (i == 14 && v < 6.5))
            throw new Exception($"Incorrect path {route} step {i} ({u}, {v})");
        last = v - u;
    }
}
Check("hover marks and 180 directed pulse positions", true);
NetworkTests.Run(Check);
