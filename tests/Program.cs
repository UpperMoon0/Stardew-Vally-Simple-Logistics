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

{
    var views = new System.Runtime.CompilerServices.ConditionalWeakTable<object, Layout>();
    var pier = new object();
    var deck = new object();
    var before = views.GetOrCreateValue(pier);
    Check("warp skips a world-ready screen with no location", !Layout.TryCurrent(views, null, out var missing) && missing == null);
    Check("warp does not invent a view before the destination syncs", !Layout.TryCurrent(views, deck, out _));
    var after = views.GetOrCreateValue(deck);
    Check("warp resumes the correct view without losing the previous one",
        Layout.TryCurrent(views, deck, out var next) && next == after && next != before
        && Layout.TryCurrent(views, pier, out var old) && old == before);
}

var east = new Pipe(Side.West, Side.East);
var west = new Pipe(Side.East, Side.West);
var input = new Chest { QualifiedItemId = "(BC)130", Space = 10 };
input.Items.Add(new Item { Stack = 1 });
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
Check("bee house rejects loading", furnace.Loads == 1);
input.Items.Clear();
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
var devices = Ports.Sides.ToDictionary(side => side, _ => "(BC)130");
var menu = new PipeMenu(default, value => saved = value, devices);
void Click(int x, int y) => menu.receiveLeftClick(menu.xPositionOnScreen + x, menu.yPositionOnScreen + y);
void SelectSide(Side side)
{
    var (dx, dy) = Pipe.Offset(side);
    Click(184 + dx * 102, 217 + dy * 99);
}
void SetMode(Port mode) => Click(mode == Port.Auto ? 415 : mode == Port.Pull ? 490 : mode == Port.Both ? 575 : 665, 175);
Click(240, 390);
SelectSide(Side.West);
SetMode(Port.Pull);
SelectSide(Side.East);
SetMode(Port.Auto);
SelectSide(Side.North);
SetMode(Port.Closed);
Check("menu changes are drafts", saved == null);
Click(631, 495);
var configured = new Ports(Port.Closed, Port.Auto, Port.Auto, Port.Pull, true);
Check("bridge sides saved independently", saved == configured && menu.Closed);
menu = new PipeMenu(configured, value => saved = value, devices);
Click(90, 398);
Click(480, 492);
Check("cancel preserves mode", saved == configured && menu.Closed);
menu = new PipeMenu(configured, value => saved = value, devices);
SetMode(Port.Auto);
menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Escape);
Check("escape preserves sides", saved == configured && menu.Closed);
Game1.uiViewport = new(0, 0, 800, 600);
menu = new PipeMenu(default, value => saved = value, devices);
menu.gameWindowSizeChanged(default, Game1.uiViewport);
Check("resize recenters", menu.xPositionOnScreen == 24 && menu.yPositionOnScreen == 25);
foreach (var side in Ports.Sides)
foreach (var mode in new[] { Port.Auto, Port.Pull, Port.Both, Port.Closed })
{
    var expected = configured.Set(side, mode);
    menu = new PipeMenu(configured, value => saved = value, devices);
    SelectSide(side);
    SetMode(mode);
    Click(631, 495);
    if (saved != expected || Ports.Read(expected.Encode(), null, null) != expected)
        throw new Exception("Failed port menu or reload");
}
Check("all 16 inventory controls and reload", true);
foreach (var side in Ports.Sides)
foreach (bool pipe in new[] { true, false })
foreach (bool close in new[] { true, false })
{
    var adjacent = new Dictionary<Side,string>();
    var pipeFaces = new HashSet<Side>();
    if (pipe) { adjacent[side] = "pipe"; pipeFaces.Add(side); }
    menu = new PipeMenu(configured, value => saved = value, adjacent, pipeSides:pipeFaces);
    SelectSide(side);
    Click(close ? 655 : pipe ? 535 : 445,170);
    Click(385,390);
    if (Game1.keyboardDispatcher.Subscriber != null) throw new Exception("Hidden picker opened");
    Click(631,495);
    var expected = configured.Set(side,close ? Port.Closed : pipe ? Port.Link : Port.Auto);
    if (saved != expected || !menu.Closed) throw new Exception("Context mode failed");
}
Check("all 16 pipe and empty-side controls hide filters",true);
menu = new PipeMenu(new Ports().Set(Side.North,Port.Link), value => saved = value,
    new() { [Side.North] = "pipe" }, pipeSides:new() { Side.North },
    preview: _ => Ports.Shut.Set(Side.North, Port.Link));
Click(415,170);
Click(631,495);
Check("forced pipe can return to Auto while still joined", saved?.North == Port.Auto);
menu = new PipeMenu(default, value => saved = value, devices);
SelectSide(Side.West);
SetMode(Port.Pull);
Click(380,390);
Click(480,492);
Check("picker cancel keeps editor open and releases keyboard", !menu.Closed && Game1.keyboardDispatcher.Subscriber == null);
Click(631,495);
Check("picker cancel preserves pending changes", saved?.West == Port.Pull);
var legacy = new Ports(Port.Link,Port.Pull,Port.Auto,Port.Closed)
    { Rules = new Routing(default,new Rule(1,false,new[]{"(O)378"}),default,default) };
menu = new PipeMenu(legacy, value => saved = value, new() { [Side.North] = "chest" });
SelectSide(Side.East);
Click(631,495);
Check("replaced or removed neighbors keep saved modes and rules",saved == legacy);

var samples = Enumerable.Range(0,24).Select(i => $"(O){i}").ToList();
menu = new PipeMenu(configured, value => saved = value, devices, samples:samples);
SelectSide(Side.West);
Click(650,273);
Click(660,330);
Click(380,390);
Click(657,401);
Click(382,150);
Click(458,385);
menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Escape);
Check("escape backs out of sample picker", !menu.Closed);
Click(631,495);
var settings = saved!.Value.Rules;
Check("item sample and priority saved on selected side only", settings.West.Priority == 1
    && settings.West.Exclude && !settings.West.Accepts("(O)20") && settings.East == default && samples.Count == 24);
Check("serialized rule round trip", Routing.TryRead(settings.Encode(), out var loaded) && !loaded.West.Accepts("(O)20")
    && loaded.West.Accepts("(O)21") && loaded.West.Priority == 1);
Check("malformed rules rejected", !Routing.TryRead("{",out _));
menu = new PipeMenu(saved.Value, value => saved = value, devices, samples:samples);
SelectSide(Side.West);
menu.receiveRightClick(menu.xPositionOnScreen+380, menu.yPositionOnScreen+390);
Click(631,495);
Check("right click clears sample", !saved.Value.Rules.West.HasFilter && !settings.West.Accepts("(O)20"));
menu = new PipeMenu(configured, value => saved = value, devices, samples:samples,
    name: id => id == "(O)378" ? "Copper Ore" : id, catalog: () => new[] { "(O)378" });
SelectSide(Side.East);
Click(380,390);
Click(657,401);
menu.RecieveTextInput("CoPpX");
menu.RecieveCommandInput((char)13);
Check("no matches keeps picker open", Game1.keyboardDispatcher.Subscriber == menu);
menu.RecieveCommandInput((char)8);
menu.RecieveTextInput("er");
menu.RecieveCommandInput((char)13);
Click(631,495);
Check("case-insensitive search resets page and finds unowned item", saved!.Value.Rules.East.Items?.Single() == "(O)378");
Check("picking a result releases keyboard", Game1.keyboardDispatcher.Subscriber == null);
menu = new PipeMenu(configured, value => saved = value, devices, samples:samples);
SelectSide(Side.East);
Click(380,390);
menu.RecieveTextInput("missing");
Click(685,95);
Click(380,155);
Click(631,495);
Check("clear search restores available items", saved!.Value.Rules.East.Items?.Single() == samples[0]);
menu = new PipeMenu(configured, value => saved = value, devices, samples:samples);
SelectSide(Side.East);
Click(380,390);
menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Escape);
Check("escape releases search focus", !menu.Closed && Game1.keyboardDispatcher.Subscriber == null);
Check("old Send becomes Auto and Closed stays closed", Ports.Read("J0342",null,null) == new Ports(Port.Auto,Port.Auto,Port.Closed,Port.Pull));
Check("legacy direct route isolated", Ports.Read(null, "West", "East") == Ports.Shut.Set(Side.West, Port.Pull).Set(Side.East, Port.Auto));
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
Check("missing source retracts only input", Direct(null, furnace) == Ports.Shut.Set(Side.East, Port.Auto));
Check("replacing endpoint restores route", Direct(input, furnace) == Ports.Read(null, "West", "East"));
Check("unsupported endpoint stays capped", Direct(input, new Machine()).East == Port.Closed);
Check("empty machine cannot supply another machine", !Production.TryMove(furnace, new Machine { QualifiedItemId = "(BC)12" }));

input.Items.Add(new Item { Stack = 1 });
Check("failed recipe gives no pulse", !Transfer(east, Neighbor));
furnace.LoadSucceeds = true;
Check("machine accepts recipe", Transfer(east, Neighbor));
input.Items.Clear();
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
foreach (var side in Ports.Sides)
{
    var ports = Ports.Shut.Set(side,Port.Pull);
    var grid = new[] { (Vector2.Zero, ports) };
    var absent = new Network(grid, _ => null);
    var present = new Network(grid, _ => input);
    int missing = absent.MissingPulls[Vector2.Zero];
    if (missing != Ports.Bit(side) || present.MissingPulls.Count != 0
        || PipeArt.Marker(side, Port.Closed, missing, false) != PipeArt.Arrow(side, Port.Closed)
        || PipeArt.Marker(side, Port.Pull, 0, false) != PipeArt.Arrow(side, Port.Pull)
        || PipeArt.Marker(side, Port.Auto, 0, false) != null
        || PipeArt.Marker(side, Port.Auto, 0, true) != PipeArt.Arrow(side, Port.Auto)
        || PipeArt.Marker(side, Port.Link, 0, true) != null
        || PipeArt.Marker(side, Port.Closed, 0, true) != null)
        throw new Exception($"Incorrect marker on {side}");
}
Check("pull arrows persist, missing inputs flagged, receive only on hover", true);
foreach (var side in Ports.Sides)
{
    var (dx,dy) = Pipe.Offset(side);
    var profile = new ConnectorProfile(16,16,16,16);
    var area = PipeArt.Connection(side,Port.Auto,profile).Tube;
    var sourceRect = PipeArt.Straight(side);
    Check($"continuous endpoint sleeve {side}", PipeArt.Connection(side,Port.Pull,profile).Tube == area
        && area.Contains(32+dx*33,32+dy*33)
        && area.Contains(32+dx*47,32+dy*47) && !area.Intersects(new Rectangle(0,0,64,64))
        && sheet[sourceRect.Center.Y*PipeArt.Width+sourceRect.Center.X].A == 255);
}
var icon = PipeArt.MenuIcon;
var opaque = (from y in Enumerable.Range(0, icon.Height)
              from x in Enumerable.Range(0, icon.Width)
              where sheet[(icon.Y + y) * PipeArt.Width + icon.X + x].A != 0
              select (x, y)).ToArray();
Check("menu icon fills a separate square cell", icon.Width == 16 && icon.Height == 16 && icon.X >= 16
    && opaque.Min(p => p.x) == 0 && opaque.Max(p => p.x) == 15
    && opaque.Min(p => p.y) == 0 && opaque.Max(p => p.y) == 15);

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
    var visible = Ports.Shut.Set(pull, Port.Pull).Set(send, Port.Auto);
    var idle = PipeArt.Shape(visible);
    var (ix, iy) = Pipe.Offset(pull);
    var (ox, oy) = Pipe.Offset(send);
    bool straight = ix == -ox && iy == -oy;
    var intake = PipeArt.Arrow(pull, Port.Pull);
    var arrow = PipeArt.Arrow(send, Port.Auto);
    int engraving = 0;
    bool hasOut = false;
    for (int y = 0; y < 16; y++)
    for (int x = 0; x < 16; x++)
    {
        var ink = sheet[(intake.Y + y) * PipeArt.Width + intake.X + x];
        if (ink == new Microsoft.Xna.Framework.Color(91, 42, 39))
        {
            double inward = 8 - (x - 7.5) * ix - (y - 7.5) * iy;
            double across = Math.Abs(ix == 0 ? x - 7.5 : y - 7.5);
            if (across > 1.5 || inward + across != 3)
                throw new Exception($"Pull chevron points the wrong way on {pull}");
            engraving++;
        }
        hasOut |= sheet[(arrow.Y + y) * PipeArt.Width + arrow.X + x] == new Microsoft.Xna.Framework.Color(255, 222, 117);
        if (straight)
        {
            var reference = sheet[(idle.Y + (ix == 0 ? 0 : y)) * PipeArt.Width + idle.X + (ix == 0 ? x : 0)];
            if (reference != sheet[(idle.Y + y) * PipeArt.Width + idle.X + x])
                throw new Exception("Straight pipe has a seam");
        }
    }
    if (engraving != 4 || !hasOut) throw new Exception($"Missing port markers on {route}");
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
SharedChecks.Run(Check);
ReviewChecks.Run(Check);
DestinationReview.Run(Check);
RoutingReview.Run(Check);
NetworkTests.Run(Check);
EndpointChecks.Run(Check);
MarkerChecks.Run(Check);
RecipeChecks.Run(Check);
BothChecks.Run(Check);
StationChecks.Run(Check);
