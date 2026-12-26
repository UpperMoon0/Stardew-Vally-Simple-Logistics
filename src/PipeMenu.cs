using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace NsTut.Automation;

internal sealed class PipeMenu : IClickableMenu, IKeyboardSubscriber
{
    private const int W = 752, H = 550, PageSize = 20;
    private static readonly Color Brown = new(92, 47, 32), Cream = new(255, 227, 171),
        Green = new(27, 100, 86), Teal = new(96, 241, 200), Gold = new(255, 210, 72);
    private static readonly Port[] InventoryModes = { Port.Auto, Port.Pull, Port.Both, Port.Closed };
    private static readonly Port[] PipeModes = { Port.Auto, Port.Link, Port.Closed };
    private static readonly Port[] EmptyModes = { Port.Auto, Port.Closed };
    private static readonly Port[] ReceiveModes = { Port.Auto, Port.Closed };
    private static readonly Port[] HarvestModes = { Port.Auto, Port.Pull, Port.Closed };
    private readonly HashSet<Side> harvestOnly, receiveOnly;
    private bool Harvest(Side side) => harvestOnly.Contains(side)
        || neighbors.GetValueOrDefault(side) is "Building/Fish Pond" or "(BC)105" or "(BC)264";
    private bool Shipping => neighbors.GetValueOrDefault(selected) is "Building/Shipping Bin" or "(BC)248";
    private bool Restricted => neighbors.GetValueOrDefault(selected) is "(BC)265" or "(BC)Anvil"
        && (draft[selected] == Port.Auto || Receiving);
    private Port[] Modes => Shipping || receiveOnly.Contains(selected) ? ReceiveModes
        : Harvest(selected) ? HarvestModes
        : pipeSides.Contains(selected) ? PipeModes
        : neighbors.ContainsKey(selected) ? InventoryModes : EmptyModes;
    private readonly Func<Ports, Ports>? preview;
    private Ports shape;
    private readonly Action<Ports> save;
    private readonly Dictionary<Side, string> neighbors;
    private readonly List<string> samples;
    private readonly Func<string, string> name;
    private readonly Func<string,bool>? environmental;
    private readonly Func<IEnumerable<string>>? catalog;
    private List<string> results;
    private List<string>? index;
    private string query = "";
    public bool Selected { get; set; }
    private readonly Action<SpriteBatch, string, Rectangle>? item;
    private readonly Action<SpriteBatch, Rectangle, Ports>? tube;
    private Ports draft;
    private Side selected;
    private int slot = -1, page;
    private bool editReceive;
    private bool Receiving => draft[selected] == Port.Both && editReceive;
    private Rule Rule => Receiving ? draft.ReceiveRules[selected] : draft.Rules[selected];
    private Rectangle DirectionTab(bool receive) => Box(receive ? 536 : 356,212,176,36);
    private readonly HashSet<Side> pipeSides;
    private bool Endpoint => Modes == HarvestModes ? draft[selected] == Port.Pull
        : Modes == ReceiveModes ? draft[selected] == Port.Auto
        : Modes == InventoryModes && draft[selected] is Port.Pull or Port.Auto or Port.Both;

    private void RefreshShape()
    {
        if (preview != null) { shape = preview(draft); return; }
        shape = Ports.Shut with { Bridge = draft.Bridge };
        foreach (var side in neighbors.Keys)
            shape = shape.Set(side, draft[side]);
    }

    private string Caption(Side side, Port mode) => mode switch
    {
        Port.Closed => "Closed",
        Port.Pull => "Pull",
        Port.Both => "Both",
        Port.Link => "Connected",
        Port.Auto when Harvest(side) => "Idle",
        Port.Auto when pipeSides.Contains(side) => "Auto",
        _ => neighbors.ContainsKey(side) ? "Receive" : "Auto-connect"
    };

    private string Status(Side side)
    {
        var stored = draft[side];
        if (stored == Port.Closed) return "Closed";
        if (pipeSides.Contains(side))
        {
            if (stored is Port.Pull or Port.Both) return "Inactive";
            return shape[side] == Port.Closed ? "Separate" : Caption(side, stored);
        }
        if (stored == Port.Link || ((stored is Port.Pull or Port.Both) && !neighbors.ContainsKey(side))) return "Inactive";
        return Caption(side, stored);
    }
    private int Pages => Math.Max(1, (results.Count + PageSize - 1) / PageSize);

    public PipeMenu(Ports current, Action<Ports> save, Dictionary<Side,string>? neighbors = null,
        List<string>? samples = null, Func<string,string>? name = null,
        Action<SpriteBatch,string,Rectangle>? item = null, Action<SpriteBatch,Rectangle,Ports>? tube = null,
        Func<IEnumerable<string>>? catalog = null, HashSet<Side>? pipeSides = null,
        Func<Ports, Ports>? preview = null, Func<string,bool>? environmental = null,
        HashSet<Side>? harvest = null, HashSet<Side>? receive = null)
        : base(0, 0, W, H)
    {
        draft = current;
        this.save = save;
        this.neighbors = neighbors ?? new();
        this.samples = samples ?? new();
        results = this.samples;
        this.catalog = catalog;
        this.environmental = environmental;
        this.pipeSides = pipeSides ?? new();
        harvestOnly = harvest ?? new();
        receiveOnly = receive ?? new();
        this.preview = preview;
        RefreshShape();
        this.name = name ?? (id => id);
        this.item = item;
        this.tube = tube;
        selected = Ports.Sides.FirstOrDefault(s => (current[s] is Port.Pull or Port.Both) && this.neighbors.ContainsKey(s) && !this.pipeSides.Contains(s));
        if (selected == Side.Off) selected = this.neighbors.Keys.FirstOrDefault(s => !this.pipeSides.Contains(s));
        if (selected == Side.Off) selected = this.neighbors.Keys.FirstOrDefault(Side.North);
        Center();
    }

    // Hit tests and drawing share one 752 x 550 design space.
    private float zoom;
    private Rectangle Screen(Rectangle r) => new(xPositionOnScreen + (int)(r.X * zoom),
        yPositionOnScreen + (int)(r.Y * zoom), Math.Max(1,(int)(r.Right * zoom) - (int)(r.X * zoom)),
        Math.Max(1,(int)(r.Bottom * zoom) - (int)(r.Y * zoom)));

    private void Center()
    {
        var view = Game1.uiViewport;
        zoom = Math.Min(1f, Math.Min(Math.Max(1,view.Width) / (float)W, Math.Max(1,view.Height) / (float)H));
        width = (int)(W * zoom);
        height = (int)(H * zoom);
        xPositionOnScreen = (view.Width - width) / 2;
        yPositionOnScreen = (view.Height - height) / 2;
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Center();
    private Rectangle Box(int x, int y, int w, int h) => new(x, y, w, h);
    private Rectangle Cancel => Box(416, 469, 140, 48);
    private Rectangle Save => Box(568, 469, 144, 48);
    private Rectangle Mode(Port port)
    {
        int width = 360 / Modes.Length;
        return Box(356 + width * Array.IndexOf(Modes,port), 134, width - 4, 74);
    }
    private Rectangle Priority(int p) => Box(356 + (p + 1) * 120, 252, 116, 44);
    private Rectangle Slot(int i) => Box(356 + i * 72, 364, 66, 62);
    private Rectangle Choice(int i) => Box(356 + i % 5 * 72, 132 + i / 5 * 62, 66, 58);
    private Rectangle Allow => Box(486, 310, 106, 42);
    private Rectangle Block => Box(600, 310, 112, 42);
    private Rectangle Bridge => Box(190, 368, 138, 56);
    private Rectangle Junction => Box(40, 368, 144, 56);
    private Rectangle Back => Box(356, 387, 92, 39);
    private Rectangle Next => Box(620, 387, 92, 39);
    private Rectangle Face(Side side)
    {
        var (x, y) = Pipe.Offset(side);
        return Box(143 + x * 102, 176 + y * 99, 82, 82);
    }

    private Rectangle Search => Box(356, 77, 302, 44);
    private Rectangle Clear => Box(664, 77, 48, 44);

    private void Filter(string text)
    {
        query = text;
        page = 0;
        string term = query.Trim();
        if (term.Length == 0) { results = samples; return; }

        // Build a local name index only once search is used. Sprites load on demand.
        index ??= samples.Concat(catalog?.Invoke() ?? Array.Empty<string>()).Distinct().ToList();
        results = index.Where(id => name(id).Contains(term, StringComparison.CurrentCultureIgnoreCase)
                || id.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(id => id.Equals(term, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(id => id.AsSpan(id.IndexOf(')') + 1).Equals(term.AsSpan(), StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(id => name(id).Equals(term, StringComparison.CurrentCultureIgnoreCase))
            .ThenByDescending(id => name(id).StartsWith(term, StringComparison.CurrentCultureIgnoreCase))
            .ThenBy(id => environmental?.Invoke(id) == true)
            .ToList();
    }

    public void RecieveTextInput(char input) => RecieveTextInput(input.ToString());
    public void RecieveTextInput(string input)
    {
        if (!Selected || slot < 0) return;
        Filter(query + new string(input.Where(c => !char.IsControl(c)).Take(40 - query.Length).ToArray()));
    }

    public void RecieveCommandInput(char command)
    {
        if (!Selected || slot < 0) return;
        if (command == (char)8 && query.Length > 0) Filter(query[..^1]);
        if (command == (char)13 && results.Count > 0) Pick(page * PageSize);
    }
    public void RecieveSpecialInput(Keys key) { }

    private void Pick(int index)
    {
        SetRule(Rule.Change(slot, results[index]));
        ClosePicker();
    }

    private void ClosePicker()
    {
        slot = -1;
        if (Game1.keyboardDispatcher.Subscriber == this) Game1.keyboardDispatcher.Subscriber = null;
    }

    protected override void cleanupBeforeExit()
    {
        ClosePicker();
        base.cleanupBeforeExit();
    }

    private void SetRule(Rule rule) => draft = Receiving
        ? draft with { ReceiveRules = draft.ReceiveRules.Set(selected, rule) }
        : draft with { Rules = draft.Rules.Set(selected, rule) };

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (Screen(Cancel).Contains(x,y))
        {
            if (slot >= 0) ClosePicker();
            else exitThisMenu();
            return;
        }
        if (slot >= 0)
        {
            if (Screen(Save).Contains(x,y)) ClosePicker();
            else if (Screen(Search).Contains(x,y) || Screen(Clear).Contains(x,y))
            {
                if (Screen(Clear).Contains(x,y)) Filter("");
                Game1.keyboardDispatcher.Subscriber = this;
            }
            else if (Screen(Back).Contains(x,y)) page = Math.Max(0, page - 1);
            else if (Screen(Next).Contains(x,y)) page = Math.Min(Pages - 1, page + 1);
            else
                for (int i = 0; i < PageSize && page * PageSize + i < results.Count; i++)
                    if (Screen(Choice(i)).Contains(x,y))
                    {
                        Pick(page * PageSize + i);
                        break;
                    }
            return;
        }
        if (Screen(Save).Contains(x,y)) { save(draft); exitThisMenu(); return; }
        if (Screen(Bridge).Contains(x,y) || Screen(Junction).Contains(x,y))
        {
            draft = draft with { Bridge = Screen(Bridge).Contains(x,y) };
            RefreshShape();
        }
        foreach (var side in Ports.Sides)
            if (Screen(Face(side)).Contains(x,y)) { selected = side; editReceive = false; }
        foreach (var mode in Modes)
            if (Screen(Mode(mode)).Contains(x,y))
            {
                editReceive = draft[selected] == Port.Auto;
                draft = draft.SelectMode(selected, mode);
                RefreshShape();
                break;
            }
        if (Endpoint)
        {
            if (draft[selected] == Port.Both)
            {
                if (Screen(DirectionTab(false)).Contains(x,y)) editReceive = false;
                if (Screen(DirectionTab(true)).Contains(x,y)) editReceive = true;
            }
            for (int p = -1; p <= 1; p++)
                if (Screen(Priority(p)).Contains(x,y)) SetRule(Rule with { Priority = p });
            if (Screen(Allow).Contains(x,y) || Screen(Block).Contains(x,y)) SetRule(Rule with { Exclude = Screen(Block).Contains(x,y) });
            for (int i = 0; i < Rule.Slots; i++)
                if (Screen(Slot(i)).Contains(x,y)) {
                    slot = i;
                    Filter("");
                    Game1.keyboardDispatcher.Subscriber = this;
                }
        }
        if (playSound) Game1.playSound("shwip");
    }

    public override void receiveRightClick(int x, int y, bool playSound = true)
    {
        if (slot >= 0) { ClosePicker(); return; }
        if (!Endpoint) return;
        for (int i = 0; i < Rule.Slots; i++)
            if (Screen(Slot(i)).Contains(x,y)) SetRule(Rule.Change(i, null));
    }

    public override void receiveKeyPress(Keys key)
    {
        if (slot >= 0)
        {
            if (key == Keys.Escape) ClosePicker();
            return;
        }
        if (key != Keys.Escape) base.receiveKeyPress(key);
        else exitThisMenu();
    }

    private bool Over(Rectangle r) => Screen(r).Contains(Game1.getMouseX(),Game1.getMouseY());
    private void Fill(SpriteBatch b, Rectangle r, Color color) => b.Draw(Game1.staminaRect, Screen(r), color);
    private void Panel(SpriteBatch b, Rectangle r, bool active = false)
    {
        Fill(b, r, Over(r) ? Color.White : Brown);
        r.Inflate(-3,-3);
        Fill(b, r, active ? Green : Cream);
    }

    private void Button(SpriteBatch b, Rectangle r, string text, bool active = false)
    {
        Panel(b, r, active);
        Label(b, r, text, active ? Color.White : Brown);
    }

    private void Label(SpriteBatch b, Rectangle r, string text, Color color, SpriteFont? font = null)
    {
        font ??= Game1.smallFont;
        var size = font.MeasureString(text);
        float scale = Math.Min(1f, (r.Width - 8) / Math.Max(1,size.X));
        r = Screen(r);
        scale *= zoom;
        var pos = new Vector2(r.Center.X, r.Center.Y) - size * (scale / 2);
        b.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }

    private void Glyph(SpriteBatch b, Point at, Port mode, Side side, Color color, bool receive = false)
    {
        var (dx, dy) = Pipe.Offset(side);
        if (mode == Port.Pull) { dx = -dx; dy = -dy; }
        void Dot(int x,int y) => Fill(b,new Rectangle(at.X + 4*(x*dx-y*dy)-2, at.Y + 4*(x*dy+y*dx)-2,4,4),color);
        for (int i = -3; i <= 3; i++)
        {
            if (mode == Port.Closed) { Dot(i,i); Dot(i,-i); }
            else if (mode == Port.Auto && !receive) { Dot(i,0); Dot(0,i); }
            else if (mode == Port.Link) { Dot(i,-1); Dot(i,1); Dot(-2,i); Dot(2,i); }
            else { Dot(i,0); Dot(3-Math.Abs(i),i); if (mode == Port.Both) Dot(Math.Abs(i)-3,i); }
        }
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.staminaRect, new Rectangle(0,0,Game1.uiViewport.Width,Game1.uiViewport.Height), Color.Black * .45f);
        drawTextureBox(b, xPositionOnScreen,yPositionOnScreen,width,height,Color.White);
        Label(b,Box(35,24,680,42),"Transfer Pipe",Brown,Game1.dialogueFont);
        Fill(b,Box(340,77,3,352),new Color(176,104,53));
        Fill(b,Box(36,450,680,3),new Color(176,104,53));
        string hint = "Select a neighbor to edit its side.";
        tube?.Invoke(b,Screen(Box(122,155,124,124)),shape);
        foreach (var side in Ports.Sides)
        {
            var r = Face(side);
            var mode = draft[side];
            bool active = side == selected;
            Panel(b,r,active);
            if (neighbors.TryGetValue(side,out string? id))
            {
                item?.Invoke(b,id,Screen(new Rectangle(r.X+18,r.Y+7,46,46)));
                if (Over(r)) hint = $"{side}   {name(id)}   ({Status(side)})";
            }
            else Label(b,new Rectangle(r.X,r.Y+10,82,34),side.ToString(),active ? Color.White : Brown);
            var strip = new Rectangle(r.X+3,r.Y+52,76,27);
            bool receive = mode == Port.Auto && !Harvest(side) && neighbors.ContainsKey(side) && !pipeSides.Contains(side);
            bool extracts = mode is Port.Pull or Port.Both;
            Fill(b,strip, extracts || receive ? Brown : active ? Green : new Color(238,184,116));
            Label(b,strip,Status(side),extracts ? (shape[side] == mode ? Teal : Color.White) : receive ? Gold : active ? Color.White : Brown);
            if (receive || extracts || mode == Port.Closed)
            {
                var (dx,dy) = Pipe.Offset(side);
                var badge = Box(166+dx*44,199+dy*44,36,36);
                Fill(b,badge,Brown);
                Glyph(b,badge.Center,mode,side,extracts ? Teal : receive ? Gold : Color.White,receive);
            }
        }
        foreach (bool crossing in new[] {false,true})
        {
            var r = crossing ? Bridge : Junction;
            bool active = draft.Bridge == crossing;
            Panel(b,r,active);
            tube?.Invoke(b,Screen(new Rectangle(r.X+7,r.Y+9,38,38)),new Ports { Bridge = crossing });
            Label(b,new Rectangle(r.X+45,r.Y,r.Width-49,r.Height),crossing ? "Bridge" : "Junction",active ? Color.White : Brown);
            if (Over(r)) hint = crossing ? "Cross two lines without mixing." : "Join all connected sides.";
        }
        if (slot >= 0)
        {
            Panel(b,Search);
            string display = query.Length == 0 ? "Search items..." : query;
            if (Selected && Environment.TickCount64 % 1000 < 500) display += "|";
            Label(b,Search,display,query.Length == 0 ? new Color(140,87,52) : Brown);
            Button(b,Clear,"X");
            hint = "Samples stay in their original slots.";
            for (int i = 0; results.Count > 0 && i < PageSize; i++)
            {
                var r = Choice(i);
                int index = page * PageSize + i;
                Panel(b,r);
                if (index >= results.Count) continue;
                var id = results[index];
                item?.Invoke(b,id,Screen(new Rectangle(r.X+10,r.Y+6,46,46)));
                if (Over(r)) hint = $"{name(id)}  {id}";
            }
            if (results.Count == 0) Label(b,Box(355,209,359,64),query.Length == 0 ? "Type to search the item catalog." : "No matching items.",Brown);
            Button(b,Back,"Prev");
            Button(b,Next,"Next");
            Label(b,Box(452,386,164,42),$"{page+1} / {Pages}",Brown);
        }
        else
        {
            var title = neighbors.TryGetValue(selected,out var id) ? name(id) : "Empty tile";
            Label(b,Box(350,77,368,44),$"{selected}  /  {title}",Brown);
            foreach (var mode in Modes)
            {
                var r = Mode(mode);
                bool active = mode == draft[selected];
                Panel(b,r,active);
                Glyph(b,new Point(r.Center.X,r.Y+22),mode,selected,active ? Color.White : Brown,mode == Port.Auto && (Modes == InventoryModes || Modes == ReceiveModes));
                Label(b,new Rectangle(r.X,r.Y+40,r.Width,30),Caption(selected,mode),active ? Color.White : Brown);
                if (Over(r)) hint = mode switch
                {
                    Port.Auto when Shipping => "Only items on this side's Allow list will be sold.",
                    Port.Auto when Modes == HarvestModes => "Choose Pull to collect the harvest.",
                    Port.Auto when Modes == PipeModes => "Let the layout decide whether to join.",
                    Port.Auto => Modes == EmptyModes ? "Connect when a neighbor is placed." : "Accept items from Pull or Both.",
                    Port.Link => "Join this pipe to its neighbor.",
                    Port.Pull => "Take items from this side.",
                    Port.Both => "Pull and receive. Set each direction below.",
                    _ => "Disconnect this side."
                };
            }
            if (Endpoint)
            {
                if (hint == "Select a neighbor to edit its side.")
                    hint = Shipping ? "Allow items to sell. Block pauses sales."
                        : Restricted ? "Allow specific inputs to enable processing."
                        : Rule.HasFilter ? "Right-click a sample to remove it." : "No filter. Click + to add a sample.";
                if (draft[selected] == Port.Both)
                {
                    Button(b,DirectionTab(false),"Pull rules",!Receiving);
                    Button(b,DirectionTab(true),"Receive rules",Receiving);
                }
                else Label(b,Box(356,214,356,36),Shipping ? (Rule.HasFilter && !Rule.Exclude ? "Selling allowed items" : "Sales paused - Allow items")
                    : draft[selected] == Port.Auto ? "Receive priority" : "Pull priority",Brown);
                for (int p = -1; p <= 1; p++)
                {
                    var r = Priority(p);
                    Button(b,r,p < 0 ? "Low" : p > 0 ? "High" : "Normal",Rule.Priority == p);
                    if (Over(r)) hint = "High goes first. Equal sides take turns.";
                }
                Label(b,Box(353,310,124,42),"Item filter",Brown);
                Button(b,Allow,"Allow",!Rule.Exclude);
                Button(b,Block,"Block",Rule.Exclude);
                if (Over(Allow) || Over(Block)) hint = Shipping ? "Sales require a nonempty Allow list." : Restricted ? "Processing requires an Allow list." : "Empty filters allow all items.";
                for (int i = 0; i < Rule.Slots; i++)
                {
                    var r = Slot(i);
                    Panel(b,r);
                    var sample = Rule.Items?.ElementAtOrDefault(i);
                    if (sample != null) item?.Invoke(b,sample,Screen(new Rectangle(r.X+9,r.Y+7,48,48)));
                    else Label(b,r,"+",Brown);
                    if (Over(r)) hint = sample == null ? "Click to choose an item sample." : $"{name(sample)}  {sample}   Right-click to remove";
                }
            }
            else
            {
                string status = Status(selected);
                string help = status switch
                {
                    "Idle" => "Choose Pull to collect products.",
                    "Closed" => "This side blocks all connections.",
                    "Separate" when draft[selected] == Port.Link => "Open the opposite side on the other pipe.",
                    "Separate" => "Choose Connected to join the lines.",
                    "Auto" => "Joined automatically by the layout.",
                    "Connected" => "Items can move in either direction.",
                    "Inactive" => "The saved mode needs a different neighbor.",
                    _ => "Ready for a pipe, chest or machine."
                };
                Label(b,Box(357,248,354,44),status,Brown,Game1.dialogueFont);
                Label(b,Box(357,304,354,36),help,Brown);
                Label(b,Box(357,350,354,36),Modes == PipeModes ? "Set filters at a chest or machine."
                    : Modes == EmptyModes ? "Pull and Both can extract items." : status == "Idle" ? "Pull enables output filters." : "Open this side to set filters.",Brown);
            }
        }
        Label(b,Box(36,467,365,52),hint,Brown);
        Button(b,Cancel,"Cancel");
        Button(b,Save,slot >= 0 ? "Back" : "Save",true);
        drawMouse(b);
    }
}
