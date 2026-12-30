using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.GameData.Machines;
using StardewValley.TerrainFeatures;
using StardewValley.Locations;
using StardewValley.Menus;
using StardewValley.Objects;
using Obj = StardewValley.Object;

namespace LogisticsChecks;

// Invoke the installed build through SMAPI, without loading a save or shipping test code.
public sealed class Checks : Mod
{
    public override void Entry(IModHelper helper)
    {
        helper.ConsoleCommands.Add("logistics_check", "Run at the title screen.", (_, _) =>
        {
            if (Context.IsWorldReady || Game1.activeClickableMenu is not TitleMenu)
            {
                Monitor.Log("Return to the title screen first.", LogLevel.Warn);
                return;
            }
            Run();
            Monitor.Log("Logistics integration checks passed.", LogLevel.Info);
        });
        // Optional automated entrypoint, only in an explicitly isolated test install.
        if (File.Exists(Path.Combine(helper.DirectoryPath, "run-in-sandbox")))
        {
            bool ran = false;
            helper.Events.GameLoop.UpdateTicked += (_, e) =>
            {
                if (ran || e.Ticks < 130 || Context.IsWorldReady || Game1.activeClickableMenu is not TitleMenu)
                    return;
                ran = true;
                try
                {
                    Run();
                    Monitor.Log("Logistics integration checks passed.", LogLevel.Info);
                }
                catch (Exception ex)
                {
                    Monitor.Log("Logistics integration checks failed: " + ex, LogLevel.Error);
                    // SMAPI can return zero after catching a test exception; the explicit result is authoritative.
                }
                finally { Game1.game1.Exit(); }
            };
        }
    }

    private static void Require(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    // Exercise the actual Harmony draw hook, real textures and depth sorting
    // on an isolated map. Each 3x3 group has four independent pipe stubs.
    private static void CheckFittings(string[] ids, char mode, string rules)
    {
        var room = new GameLocation();
        var directions = new[] { -Vector2.UnitY, Vector2.UnitX, Vector2.UnitY, -Vector2.UnitX };
        var extra = new[] { "(BC)165", "(BC)130", "(BC)232", "(BC)BigChest", "(BC)BigStoneChest",
            "(BC)216", "(BC)256", "(BC)275", "(BC)248" };
        var stations = ids.Concat(extra).ToArray();
        const int columns = 8;
        var centers = new List<Vector2>();
        for (int i = 0; i < stations.Length; i++)
        {
            var center = new Vector2(i % columns * 3 + 1, i / columns * 3 + 1);
            centers.Add(center);
            var id = stations[i];
            Obj station = id == "(BC)216" ? new Chest("216",center,217,2)
                : i > ids.Length ? new Chest(true,center,id.Substring(4)) : ItemRegistry.Create<Obj>(id);
            if (station is Chest lid) lid.resetLidFrame();
            room.Objects.Add(center, station);
            for (int side = 0; side < 4; side++)
            {
                var stub = ItemRegistry.Create<Obj>("(BC)NsTut.Automation_PushPipe");
                var sides = "J4444".ToCharArray();
                sides[1 + side] = id is "(BC)101" or "(BC)156" or "(BC)254" or "(BC)248" ? '0' : mode;
                stub.modData["NsTut.Automation/Rules"] = rules;
                stub.modData["NsTut.Automation/ReceiveRules"] = rules;
                stub.modData["NsTut.Automation/Ports"] = new string(sides);
                if (id is "(BC)130" or "(BC)BigChest" && side == 2)
                {
                    // Turn west immediately above the lid as on a shoreline network.
                    sides[4] = '1';
                    stub.modData["NsTut.Automation/Ports"] = new string(sides);
                    var west = ItemRegistry.Create<Obj>("(BC)NsTut.Automation_PushPipe");
                    west.modData["NsTut.Automation/Ports"] = "J4144";
                    room.Objects.Add(center - Vector2.One, west);
                }
                room.Objects.Add(center - directions[side], stub);
            }
        }
        var device = Game1.graphics.GraphicsDevice;
        var oldTargets = device.GetRenderTargets();
        var previous = Game1.currentLocation;
        var viewport = Game1.viewport;
        using var image = new RenderTarget2D(device, columns * 192, ((stations.Length + columns - 1) / columns) * 192);
        using var batch = new SpriteBatch(device);
        var bare = new Color[image.Width * image.Height];
        try
        {
            Game1.currentLocation = room;
            Game1.viewport = new(0,0,image.Width,image.Height);
            device.SetRenderTarget(image);
            device.Clear(Color.Transparent);
            batch.Begin(SpriteSortMode.FrontToBack, samplerState: SamplerState.PointClamp);
            foreach (var center in centers)
                room.Objects[center].draw(batch, (int)center.X, (int)center.Y);
            batch.End();
            device.SetRenderTargets(oldTargets);
            image.GetData(bare);
            device.SetRenderTarget(image);
            device.Clear(Color.Transparent);
            batch.Begin(SpriteSortMode.FrontToBack, samplerState: SamplerState.PointClamp);
            foreach (var (tile,obj) in room.Objects.Pairs)
                obj.draw(batch,(int)tile.X,(int)tile.Y);
            batch.End();
        }
        finally
        {
            device.SetRenderTargets(oldTargets);
            Game1.currentLocation = previous;
            Game1.viewport = viewport;
        }
        var pixels = new Color[image.Width * image.Height];
        image.GetData(pixels);
        for (int i = 0; i < stations.Length; i++)
        foreach (var direction in directions)
        {
            var edge = centers[i] * 64 + new Vector2(32) - direction * 32;
            if (stations[i] is "(BC)130" or "(BC)232" or "(BC)BigChest" or "(BC)BigStoneChest" && direction == Vector2.UnitY)
            {
                if (stations[i] == "(BC)BigChest")
                    for (int x = -32; x < 0; x++)
                        Require(pixels[((int)edge.Y - 46) * image.Width + (int)edge.X + x].A > 0,
                            "Disconnected Big Chest elbow");
                for (int y = -64; y < 8; y++)
                for (int x = -16; x < 16; x++)
                {
                    int index = ((int)edge.Y + y) * image.Width + (int)edge.X + x;
                    if (bare[index].A == 255)
                        Require(pixels[index] == bare[index], "Top fitting drew through the chest lid");
                }
            }
            // Verify the rendered chevron survived vanilla object occlusion.
            bool receiveOnly = stations[i] is "(BC)101" or "(BC)156" or "(BC)254" or "(BC)248";
            if (!receiveOnly && mode != '0')
            {
                int engraved = 0;
                var across = new Vector2(-direction.Y, direction.X);
                for (int along = direction == Vector2.UnitY ? -64 : -48; along < 32; along += 4)
                for (int lateral = -20; lateral < 20; lateral += 4)
                {
                    var sample = edge + direction * (along + 2) + across * (lateral + 2);
                    if (pixels[(int)sample.Y * image.Width + (int)sample.X] == new Color(91,42,39)) engraved++;
                }
                Require(engraved >= 4, $"Hidden head {stations[i]} {direction}");
            }
            // Follow the pipe until we meet the machine's own silhouette,
            // measured separately from the composited image.
            bool contact = false;
            for (int step = -28; step < 32; step++)
            {
                var point = edge + direction * step;
                int pixel = (int)point.Y * image.Width + (int)point.X;
                if (bare[pixel].A >= 128) { contact = true; break; }
                Require(pixels[pixel].A > 0, $"Disconnected fitting {stations[i]} {direction} at {step} mode {mode}");
            }
            Require(contact, $"Missing sprite {stations[i]} {direction}");
        }
    }

    private static void CheckOverlappingSprites()
    {
        var room = new GameLocation { waterTiles = new WaterTiles(16,40) };
        room.waterTiles[4,30] = true;
        room.waterColor.Value = Color.White;
        Obj Stub(int x,int y)
        {
            var stub = ItemRegistry.Create<Obj>("(BC)NsTut.Automation_PushPipe");
            stub.modData["NsTut.Automation/Ports"] = "J2444";
            room.Objects.Add(new(x,y),stub);
            return stub;
        }
        room.Objects.Add(new(1,30),ItemRegistry.Create<Obj>("(BC)13"));
        Stub(1,31);
        room.Objects.Add(new(1,32),ItemRegistry.Create<Obj>("(BC)117"));
        room.Objects.Add(new(4,30),new CrabPot());
        Stub(4,31);
        var device = Game1.graphics.GraphicsDevice;
        var old = device.GetRenderTargets();
        var view = Game1.viewport;
        using var image = new RenderTarget2D(device,384,256);
        using var batch = new SpriteBatch(device);
        try
        {
            Game1.viewport = new(0,29*64,384,256);
            device.SetRenderTarget(image);
            device.Clear(Color.Transparent);
            batch.Begin(SpriteSortMode.FrontToBack,samplerState:SamplerState.PointClamp);
            foreach (var (tile,item) in room.Objects.Pairs) item.draw(batch,(int)tile.X,(int)tile.Y);
            batch.End();
        }
        finally { device.SetRenderTargets(old); Game1.viewport = view; }
        var pixels = new Color[image.Width*image.Height];
        image.GetData(pixels);
        foreach (int x in new[]{1,4})
        {
            int count = 0;
            for (int y = 112; y < 152; y++)
            for (int col = x*64+12; col < x*64+52; col++)
                if (pixels[y*image.Width + col] == new Color(91,42,39)) count++;
            Require(count >= 64, $"Occluded head at {x},31 ({count} engraving pixels)");
        }
    }

    public static Item OversizedCollection(Obj machine, Item? input, bool probe, MachineItemOutput output, Farmer player, out int? overrideMinutesUntilReady)
    {
        overrideMinutesUntilReady = null;
        var item = ItemRegistry.Create<Obj>("(O)340");
        item.Stack = 1200;
        item.Quality = 3;
        return item;
    }

    private static void CheckRecalculatedProduct(Type nativeStation)
    {
        var room = new GameLocation();
        var machine = ItemRegistry.Create<Obj>("(BC)10");
        room.Objects.Add(Vector2.UnitX, machine);
        var data = DataLoader.Machines(Game1.content);
        var id = machine.QualifiedItemId;
        var prior = data[id];
        var rule = new MachineOutputRule { Id = "LogisticsCheck", RecalculateOnCollect = true,
            OutputItem = new() { new MachineItemOutput { OutputMethod = "LogisticsChecks.Checks, LogisticsChecks: OversizedCollection" } } };
        var fixture = new MachineData { OutputRules = new() { rule } };
        try
        {
            data[id] = fixture;
            machine.heldObject.Value = ItemRegistry.Create<Obj>("(O)340");
            machine.lastOutputRuleId.Value = rule.Id;
            machine.readyForHarvest.Value = true;
            var initial = machine.heldObject.Value;
            var control = ItemRegistry.Create<Obj>(id);
            Require(control.OutputMachine(fixture, rule, null, Game1.player, room, false, true), "Vanilla recalculation control");
            var expected = control.heldObject.Value;
            Require(expected != null && (expected.Stack != 1200 || expected.Quality != 3), "Native control must normalize malformed output");
            var projection = (Obj?)nativeStation.GetMethod("Harvest", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new[] { machine });
            Require(projection != null && projection.Stack == expected!.Stack && projection.Quality == expected.Quality,
                $"Recalculated product matches vanilla normalization (actual {projection?.Stack}/{projection?.Quality}, expected {expected!.Stack}/{expected.Quality})");
            Require(ReferenceEquals(initial, machine.heldObject.Value) && initial.Stack == 1 && machine.readyForHarvest.Value,
                "Recalculation preview keeps original output untouched");
        }
        finally { data[id] = prior; }
    }

    private static void CheckPooledDiagnostic(Type nativeStation)
    {
        var room = new GameLocation();
        var machine = ItemRegistry.Create<Obj>("(BC)13");
        room.Objects.Add(Vector2.UnitX,machine);
        var data = DataLoader.Machines(Game1.content);
        var id = machine.QualifiedItemId;
        var prior = data[id];
        MachineOutputRule Rule(string ruleId, string primary, int count, string? message = null) => new()
        {
            Id=ruleId, InvalidCountMessage=message, Triggers=new() { new() {
                Trigger=MachineOutputTrigger.ItemPlacedInMachine, RequiredItemId=primary, RequiredCount=count } },
            OutputItem=new() { new() { ItemId="(O)334" } }
        };
        try
        {
            var normal = ItemRegistry.Create("(O)378",2,0);
            var gold = ItemRegistry.Create("(O)378",4,2);
            var narrow = Rule("Actual", "(O)378", 4);
            var diagnostic = Rule("Diagnostic", "378", 5,"Requires five copper");
            var fixture = new MachineData { OutputRules = new() { narrow, diagnostic } };
            data[id] = fixture;
            Require(!MachineDataUtility.TryGetMachineOutputRule(machine, fixture, MachineOutputTrigger.ItemPlacedInMachine,
                normal, Game1.player, room, out _,out _,out _,out var shortTrigger) && shortTrigger?.RequiredCount == 5,
                "Vanilla diagnostic prefers larger required count with message");
            var cost = nativeStation.GetMethod("PrimaryCost", BindingFlags.Static | BindingFlags.NonPublic)!;
            int Budget(params Item[] items) => (int)cost.Invoke(null,new object?[] { machine,items[0],items,false })!;
            Require(Budget(normal,gold)==0,"Diagnostic cannot sponsor unused private owner in lower-cost recipe");
            fixture.OutputRules.Remove(narrow);
            fixture.OutputRules.Add(Rule("Unrelated", "(O)388", 1));
            gold.Stack = 3;
            Require(Budget(normal,gold)==2,"Unique applicable pooled threshold retains guaranteed owner budget");
            Require(Budget(normal,null!,gold)==2,"Empty staged slot retains the same native pooled budget");
            normal.Stack = 5;
            fixture.OutputRules.Add(Rule("SmallerAlternative", "378", 2));
            Require(MachineDataUtility.TryGetMachineOutputRule(machine, fixture, MachineOutputTrigger.ItemPlacedInMachine,
                normal, Game1.player, room, out _,out var completeTrigger,out _,out _) && completeTrigger?.RequiredCount == 5,
                "Vanilla complete trigger chooses first matching rule");
            Require(Budget(normal,gold)==2,"Complete private-fuel sponsorship respects every possible rule threshold");
        }
        finally { data[id] = prior; }
    }

    private static void Run()
    {
        var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "NsTut.Automation");
        Type ModType(string name) => assembly.GetType("NsTut.Automation." + name, true)!;
        var rule = ModType("Rule");
        var empty = Activator.CreateInstance(rule);
        var move = ModType("Production").GetMethod("TryMove")!;
        bool Move(Obj from, Obj to, object? filter = null) =>
            (bool)move.Invoke(null, new[] { from, to, filter ?? empty, empty })!;

        var room = new GameLocation();
        Obj Place(int x, string id)
        {
            var item = ItemRegistry.Create<Obj>("(BC)" + id);
            room.Objects.Add(new Vector2(x,1), item);
            return item;
        }
        const string pipeId = "NsTut.Automation_PushPipe";
        var pipe = Place(2,pipeId);
        var furnace = Place(3,"13");
        var box = new Chest(true);
        room.Objects.Add(new(1,1),box);
        CheckRecalculatedProduct(ModType("NativeStation"));
        CheckPooledDiagnostic(ModType("NativeStation"));
        Require(pipe.isPassable() && !box.isPassable() && !furnace.isPassable(), "Collision patch");
        Require(Game1.content.Load<Texture2D>("Mods/NsTut.Automation/Pipe").Width == 256
            && Game1.content.Load<Dictionary<string,string>>("Data/CraftingRecipes").ContainsKey(pipeId), "Assets");

        var settings = ModType("ModEntry").GetMethod("Settings", BindingFlags.NonPublic | BindingFlags.Static)!;
        var create = ModType("PipeEditor").GetMethod("Create")!;
        var ports = settings.Invoke(null,new object[] {pipe});
        var menu = (IClickableMenu)create.Invoke(null,new object?[] {room,new Vector2(2,1),ports,null})!;
        Require(menu.width <= Game1.uiViewport.Width && menu.height <= Game1.uiViewport.Height, "Editor bounds");
        using (var batch = new SpriteBatch(Game1.graphics.GraphicsDevice))
        {
            batch.Begin(samplerState: SamplerState.PointClamp);
            menu.draw(batch);
            batch.End();
        }

        // Put a prefix collision in samples before the real catalog is indexed.
        box.Items.Add(ItemRegistry.Create("(O)160"));
        foreach (var (query, expected) in new[] {
            (ItemRegistry.Create("(O)390").DisplayName, "(O)390"), ("16", "(O)16"), ("(O)16", "(O)16")
        })
        {
            var picker = (IClickableMenu)create.Invoke(null,new object?[] {room,new Vector2(2,1),ports,null})!;
            void Click(int x, int y) => picker.receiveLeftClick(picker.xPositionOnScreen + x*picker.width/752,
                picker.yPositionOnScreen + y*picker.height/550, false);
            Click(82,217);
            Click(380,390);
            var keyboard = Game1.keyboardDispatcher.Subscriber;
            Require(ReferenceEquals(keyboard, picker), "Picker focus");
            keyboard.RecieveTextInput(query);
            keyboard.RecieveCommandInput((char)13);
            var draft = picker.GetType().GetField("draft", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(picker)!;
            var rules = draft.GetType().GetProperty("Rules")!.GetValue(draft)!;
            var west = rules.GetType().GetProperty("West")!.GetValue(rules);
            var ids = (string[]?)rule.GetProperty("Items")!.GetValue(west);
            Require(ids?.Single() == expected && Game1.keyboardDispatcher.Subscriber != keyboard,
                $"Expected {expected} for {query}");
        }
        box.Items.Clear();
        box.Items.Add(ItemRegistry.Create("(O)380",5));
        box.Items.Add(ItemRegistry.Create("(O)378",6));
        box.Items.Add(ItemRegistry.Create("(O)382",1));
        var copper = Activator.CreateInstance(rule,1,false,new[] { "(O)378" });
        // Vanilla consumes fuel by setting its slot to null until compaction.
        Require(Move(box,furnace,copper) && furnace.heldObject.Value?.QualifiedItemId == "(O)334"
            && box.Items.CountItemStacks() == 2 && box.Items[0]?.QualifiedItemId == "(O)380"
            && box.Items[0].Stack == 5 && box.Items[1]?.QualifiedItemId == "(O)378" && box.Items[1].Stack == 1, "Furnace fuel and ore");

        var chipper = new WoodChipper(new Vector2(4,1));
        room.Objects.Add(new(4,1), chipper);
        var kiln = Place(5,"114");
        chipper.depositedItem.Value = ItemRegistry.Create<Obj>("(O)709");
        chipper.heldObject.Value = ItemRegistry.Create<Obj>("(O)388",14);
        chipper.readyForHarvest.Value = true;
        Require(Move(chipper,kiln) && chipper.heldObject.Value?.Stack == 4
            && kiln.heldObject.Value?.QualifiedItemId == "(O)382" && chipper.depositedItem.Value != null, "Kiln cost");
        Require(Move(chipper,box) && chipper.depositedItem.Value == null, "Chipper reset");

        // A saved kiln can retain its input and timer after the coal is gone.
        // Exercise the game's real loader, including failed and repeated loads.
        var stalled = Place(48,"114");
        stalled.lastInputItem.Value = ItemRegistry.Create<Obj>("(O)388",203);
        stalled.lastOutputRuleId.Value = "Default";
        stalled.MinutesUntilReady = 30;
        stalled.showNextIndex.Value = false;
        var supplyWood = new Chest(true);
        supplyWood.Items.Add(ItemRegistry.Create("(O)388",9));
        Require(!Move(supplyWood,stalled) && supplyWood.Items[0].Stack == 9
            && stalled.heldObject.Value == null, "Empty kiln must still require a full batch");
        supplyWood.Items[0].Stack = 105;
        Require(Move(supplyWood,stalled) && supplyWood.Items[0].Stack == 95
            && stalled.heldObject.Value?.QualifiedItemId == "(O)382" && stalled.MinutesUntilReady == 30
            && stalled.showNextIndex.Value, "Stale empty kiln did not restart");
        Require(!Move(supplyWood,stalled) && supplyWood.Items[0].Stack == 95, "Running kiln loaded twice");

        stalled.readyForHarvest.Value = true;
        var coalBin = new Chest(true);
        Require(Move(stalled,coalBin) && coalBin.Items[0]?.QualifiedItemId == "(O)382"
            && stalled.MinutesUntilReady == 0 && stalled.heldObject.Value == null, "Kiln harvest left a timer");
        room.Objects.Remove(new Vector2(48,1));

        var smelter = Place(8,"13");
        var load = ModType("Production").GetMethod("LoadTogether", BindingFlags.NonPublic | BindingFlags.Static)!;
        var supplyType = ModType("Production+Supply");
        Dictionary<int,string> Feed(Obj target, params (Obj Source, Item Item)[] parts)
        {
            var supplies = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(supplyType))!;
            for (int i = 0; i < parts.Length; i++)
                supplies.Add(Activator.CreateInstance(supplyType, parts[i].Source, parts[i].Item, i));
            var used = new Dictionary<int,string>();
            load.Invoke(null, new object[] { target, supplies, used });
            return used;
        }
        // Title screens normally allow oversize stacks. Exercise the same
        // native Stack setter as a running farm, then restore the title mode.
        var previousMode = Game1.gameMode;
        try
        {
            Game1.gameMode = 3;
            var heavy = Place(60,"HeavyFurnace");
            var high = new Chest(true);
            var low = new Chest(true);
            high.Items.Add(ItemRegistry.Create("(O)378",999));
            low.Items.Add(ItemRegistry.Create("(O)378",999));
            int Smelt() => Feed(heavy, (high,high.Items[0]), (low,low.Items[0])).Count;
            Require(Smelt() == 0 && high.Items[0].Stack == 999 && low.Items[0].Stack == 999, "Stack limit on rejection");
            high.Items.Add(ItemRegistry.Create("(O)382",1));
            low.Items.Add(ItemRegistry.Create("(O)382",2));
            Require(Smelt() == 2 && high.Items[0].Stack == 975 && low.Items[0].Stack == 998
                && high.Items.CountItemStacks() == 1 && low.Items.CountItemStacks() == 1, "Heavy furnace split local coal");
        }
        finally { Game1.gameMode = previousMode; }

        void StaleFurnace(Obj machine)
        {
            machine.lastInputItem.Value = ItemRegistry.Create<Obj>("(O)378",5);
            machine.lastOutputRuleId.Value = "Default_CopperOre";
            machine.MinutesUntilReady = 37;
        }
        StaleFurnace(smelter);
        bool Fire() => Feed(smelter, (kiln, kiln.heldObject.Value!), (box, box.Items[0])).Count == 2;
        kiln.readyForHarvest.Value = true;
        kiln.MinutesUntilReady = 0;
        box.Items.Clear();
        box.Items.Add(ItemRegistry.Create("(O)378",4));
        Require(!Fire() && smelter.MinutesUntilReady == 37 && kiln.heldObject.Value?.Stack == 1 && box.Items[0].Stack == 4, "Wait for ore");
        box.Items[0].Stack = 6;
        Require(!Move(box,smelter) && Fire() && smelter.heldObject.Value?.QualifiedItemId == "(O)334"
            && box.Items[0]?.Stack == 1 && kiln.heldObject.Value == null && !kiln.readyForHarvest.Value,
            "Kiln and ore chest jointly fuel furnace");

        var woodBox = new Chest(true);
        woodBox.Items.Add(ItemRegistry.Create("(O)388", 4));
        var woodBox2 = new Chest(true);
        woodBox2.Items.Add(ItemRegistry.Create("(O)388", 8));
        var secondKiln = Place(9,"114");
        Require(Feed(secondKiln, (woodBox, woodBox.Items[0]), (woodBox2, woodBox2.Items[0])).Count == 2
            && secondKiln.heldObject.Value?.QualifiedItemId == "(O)382" && woodBox.Items.CountItemStacks() == 0
            && woodBox2.Items[0].Stack == 2, "Two partial wood stacks feed a kiln");
        var furnace2 = Place(10,"13");
        var fuelBox = new Chest(true);
        fuelBox.Items.Add(ItemRegistry.Create("(O)382", 2));
        var oreBox = new Chest(true);
        oreBox.Items.Add(ItemRegistry.Create("(O)378", 4));
        Require(Feed(furnace2, (box, box.Items[0]), (oreBox, oreBox.Items[0]), (fuelBox, fuelBox.Items[0])).Count == 3
            && furnace2.heldObject.Value?.QualifiedItemId == "(O)334" && oreBox.Items.CountItemStacks() == 0
            && box.Items.CountItemStacks() == 0 && fuelBox.Items[0].Stack == 1, "Two ore chests plus a fuel chest");

        var furnace3 = Place(11,"13");
        oreBox.Items.Add(ItemRegistry.Create("(O)378", 3));
        box.Items.Add(ItemRegistry.Create("(O)378", 2));
        box.Items.Add(ItemRegistry.Create("(O)382", 1));
        Require(Feed(furnace3, (oreBox, oreBox.Items[0]), (box, box.Items[0])).Count == 2
            && furnace3.heldObject.Value?.QualifiedItemId == "(O)334" && oreBox.Items.CountItemStacks() == 0
            && box.Items.CountItemStacks() == 0, "Primary-only filters retain local auxiliary fuel");

        // West chest removed, north already missing in an older save, east still attached.
        var entry = ModType("ModEntry");
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        const string modes = "NsTut.Automation/Ports", revision = "NsTut.Automation/Revision";
        pipe.modData[modes] = "B2242";
        room.Objects.Remove(new Vector2(1,1));
        entry.GetMethod("UnplugNeighbors", flags)!.Invoke(null, new object[] { room, new Vector2(1,1) });
        Require(pipe.modData[modes] == "B2240", "Reset removed chest side only");
        var previous = pipe.modData[revision];
        entry.GetMethod("RepairPulls", flags)!.Invoke(null, new object[] { room, new Vector2(2,1), pipe });
        Require(pipe.modData[modes] == "B0240" && previous != pipe.modData[revision], "Repair saved empty pull");
        room.Objects.Remove(new Vector2(3,1));
        entry.GetMethod("UnplugNeighbors", flags)!.Invoke(null, new object[] { room, new Vector2(3,1) });
        Require(pipe.modData[modes] == "B0040", "Reset removed furnace side only");

        previous = pipe.modData[revision];
        entry.GetMethod("UnplugNeighbors", flags)!.Invoke(null, new object[] { room, new Vector2(1,1) });
        Require(previous != pipe.modData[revision], "Removing default Receive invalidates stale editors");

        // Read the installed machine catalog, including passive producers whose
        // definitions have no item insertion trigger.
        var production = ModType("Production");
        var passive = new HashSet<string>("10 154 DeluxeWormBin 117 246 231 9 105 264 280 127 160 128 MushroomLog".Split(' '));
        var incubators = new HashSet<string> { "101", "254", "156" };
        var catalog = DataLoader.Machines(Game1.content);
        CheckOverlappingSprites();
        var renderIds = catalog.Keys.Where(id => id.StartsWith("(BC)")).ToArray();
        foreach (var mode in new[] { '0', '2', '5' })
            CheckFittings(renderIds, mode, pipe.modData["NsTut.Automation/Rules"]);
        foreach (var id in catalog.Keys)
        {
            var machine = ItemRegistry.Create<Obj>(id);
            Require((bool)production.GetMethod("Endpoint")!.Invoke(null,new object[]{machine})!, "Machine " + id);
            bool pull = (bool)production.GetMethod("CanPull", flags)!.Invoke(null,new object[]{machine})!;
            bool accepts = (bool)production.GetMethod("CanLoad", flags)!.Invoke(null,new object[]{machine})!;
            Require(pull != incubators.Contains(machine.ItemId) && accepts != passive.Contains(machine.ItemId),
                $"Directions {id} pull={pull} load={accepts}");
        }
        foreach (var (id, baitId) in new[] { ("154","685"), ("DeluxeWormBin","DeluxeBait") })
        {
            var bin = Place(id == "154" ? 30 : 31, id);
            bin.heldObject.Value = ItemRegistry.Create<Obj>("(O)" + baitId, 2);
            bin.readyForHarvest.Value = true;
            var first = new CrabPot();
            var second = new CrabPot();
            Require(Move(bin,first) && first.bait.Value?.ItemId == baitId && bin.readyForHarvest.Value
                && bin.heldObject.Value?.Stack == 1 && !Move(bin,first), id + " partial supply");
            Require(Move(bin,second) && second.bait.Value?.ItemId == baitId && !bin.readyForHarvest.Value
                && bin.heldObject.Value?.ItemId == baitId && bin.MinutesUntilReady > 0, id + " next batch");
        }
        var gemMachine = Place(32,"21");
        var gems = new Chest(true);
        gems.Items.Add(ItemRegistry.Create("(O)72"));
        Require(Move(gems,gemMachine), "Load crystalarium");
        gemMachine.MinutesUntilReady = 0;
        gemMachine.readyForHarvest.Value = true;
        Require(Move(gemMachine,gems) && gems.Items[0].ItemId == "72" && gemMachine.heldObject.Value?.ItemId == "72"
            && gemMachine.MinutesUntilReady > 0, "Crystalarium repeats");
        var grabber = Place(33,"165");
        var inside = new Chest(true);
        grabber.heldObject.Value = inside;
        grabber.showNextIndex.Value = true;
        inside.Items.Add(ItemRegistry.Create("(O)184"));
        Require(Move(grabber,gems) && !grabber.showNextIndex.Value && inside.isEmpty(), "Auto-grabber empties");
        bool AllowedMove(Obj source, Obj destination, string id)
        {
            var allow = Activator.CreateInstance(rule,0,false,new[] { id });
            return (bool)move.Invoke(null,new[] { source, destination, empty, allow })!;
        }
        var mini = new Chest(true,new Vector2(34,1),"248");
        Require(!Move(gems,mini) && AllowedMove(gems,mini,"(O)72") && mini.GetItemsForPlayer()[0].ItemId == "72"
            && !Move(mini,gems), "Mini shipping requires allow list and never returns items");
        var junimo = new Chest(true,new Vector2(35,1),"256");
        var shared = new Chest(true,new Vector2(36,1),"256");
        var hopperChest = new Chest(true,new Vector2(37,1),"275");
        var fridge = new Chest("216",new Vector2(38,1),217,2);
        fridge.fridge.Value = true;
        Require(Move(gems,junimo) && !Move(junimo,shared) && shared.GetItemsForPlayer()[0].ItemId == "184"
            && Move(shared,hopperChest) && Move(hopperChest,fridge) && Move(fridge,gems), "Shared storage and fridge");
        var home = new FarmHouse { fridgePosition = new Point(5,6) };
        var island = new IslandFarmHouse { fridgePosition = new Point(6,7) };
        foreach (var (house,pos,kitchen) in new (GameLocation,Point,Chest)[] {
            (home,home.fridgePosition,home.fridge.Value), (island,island.fridgePosition,island.fridge.Value) })
        {
            var at = ModType("FarmPort").GetMethod("At",flags)!.Invoke(null,new object[]{house,pos.ToVector2()});
            Require(ReferenceEquals(at,kitchen) && Move(gems,kitchen) && Move(kitchen,gems), "Built-in fridge");
        }
        int stationX = 40;
        foreach (var (id,ingredient,amount,coal) in new[] {
            ("13","378",5,1), ("114","388",10,0), ("12","24",1,0), ("15","24",1,0), ("24","176",1,0),
            ("16","184",1,0), ("17","440",1,0), ("19","430",1,0), ("20","168",1,0),
            ("HeavyFurnace","378",25,3), ("FishSmoker","145",1,1), ("BaitMaker","145",1,0),
            ("Dehydrator","398",5,0), ("25","24",1,0), ("158","766",100,0),
            ("90","881",5,0), ("182","535",1,0), ("156","680",1,0) })
        {
            var target = Place(stationX++,id);
            var supply = new Chest(true);
            supply.Items.Add(ItemRegistry.Create("(O)" + ingredient,amount));
            if (coal > 0) supply.Items.Add(ItemRegistry.Create("(O)382",coal));
            Require(Move(supply,target) && target.heldObject.Value != null && supply.Items.CountItemStacks() == 0,
                "Native processing " + id + " " + target.Name);

            // Use real game-created recipe history, then model a save with
            // no remaining product and an orphaned countdown.
            int duration = target.MinutesUntilReady;
            supply.Items.Add(ItemRegistry.Create("(O)" + ingredient,amount));
            if (coal > 0) supply.Items.Add(ItemRegistry.Create("(O)382",coal));
            Require(!Move(supply,target) && supply.Items[0].Stack == amount, "Running batch protected " + id);
            target.heldObject.Value = null;
            target.showNextIndex.Value = false;
            target.readyForHarvest.Value = false;
            target.MinutesUntilReady = 37;
            if (id == "FishSmoker")
            {
                var history = target.lastInputItem.Value;
                target.lastInputItem.Value = ItemRegistry.Create<Obj>("(O)388");
                Require(!Move(supply,target) && target.MinutesUntilReady == 37 && supply.Items.CountItemStacks() == 2,
                    "Non-fish history cannot justify smoker timer recovery");
                target.lastInputItem.Value = history;
            }
            Require(!Move(new Chest(true),target) && target.MinutesUntilReady == 37, "Failed reload changed timer " + id);
            Require(Move(supply,target) && target.heldObject.Value != null && target.MinutesUntilReady == duration
                && supply.Items.CountItemStacks() == 0, "Recover stale timer " + id);
            target.readyForHarvest.Value = true;
            var collected = new Chest(true);
            if (id == "156")
                Require(!Move(target,collected) && target.heldObject.Value != null, "Protect slime incubation");
            else
                Require(Move(target,collected) && target.MinutesUntilReady == 0 && !Move(target,collected),
                    "End batch exactly once " + id);
        }
        var salvage = Place(stationX++,"265");
        var crafts = new Chest(true);
        crafts.Items.Add(ItemRegistry.Create("(BC)13"));
        Require(!Move(crafts,salvage) && AllowedMove(crafts,salvage,"(BC)13")
            && salvage.heldObject.Value != null, "Deconstructor opt-in");
        var anvil = Place(stationX++,"Anvil");
        var trinkets = new Chest(true);
        trinkets.Items.Add(ItemRegistry.Create("(TR)FairyBox"));
        trinkets.Items.Add(ItemRegistry.Create("(O)337",3));
        var previousLocation = Game1.currentLocation;
        try
        {
            // Vanilla OutputAnvil plays its hammer sound in the current room.
            Game1.currentLocation = room;
            Require(!Move(trinkets,anvil) && AllowedMove(trinkets,anvil,"(TR)FairyBox")
                && anvil.heldObject.Value?.QualifiedItemId == "(TR)FairyBox" && trinkets.Items.CountItemStacks() == 0, "Anvil opt-in");
        }
        finally { Game1.currentLocation = previousLocation; }
        foreach (var (id,egg,kind) in new[] { ("101","176","Big Coop"), ("254","289","Big Barn") })
        {
            var parent = Building.CreateInstanceFromId(kind, new Vector2(1,1));
            var barn = new AnimalHouse { ParentBuilding = parent };
            var nest = ItemRegistry.Create<Obj>("(BC)" + id);
            barn.Objects.Add(new Vector2(3,3),nest);
            var eggs = new Chest(true);
            eggs.Items.Add(ItemRegistry.Create("(O)" + egg));
            Require(Move(eggs,nest) && nest.heldObject.Value?.ItemId == egg, "Load " + kind);
            nest.readyForHarvest.Value = true;
            Require(!Move(nest,eggs), "Leave hatching to the game");
        }
        var feedRoom = new GameLocation();
        var loader = new Chest(true,new Vector2(4,4),"275");
        var ore = new Chest(true);
        var smelt = ItemRegistry.Create<Obj>("(BC)13");
        var supplyPipe = ItemRegistry.Create<Obj>("(BC)" + pipeId);
        var outputPipe = ItemRegistry.Create<Obj>("(BC)" + pipeId);
        var bars = new Chest(true);
        supplyPipe.modData[modes] = outputPipe.modData[modes] = "J4042";
        feedRoom.Objects.Add(new(2,4),ore);
        feedRoom.Objects.Add(new(3,4),supplyPipe);
        feedRoom.Objects.Add(new(4,4),loader);
        feedRoom.Objects.Add(new(4,5),smelt);
        feedRoom.Objects.Add(new(5,5),outputPipe);
        feedRoom.Objects.Add(new(6,5),bars);
        loader.Items.Add(ItemRegistry.Create("(O)378",10));
        loader.Items.Add(ItemRegistry.Create("(O)382",1));
        ore.Items.Add(ItemRegistry.Create("(O)382",1));
        StaleFurnace(smelt);
        var loaderMap = entry.GetMethod("Scan",flags)!.Invoke(null,new object[]{feedRoom})!;
        void LoadTick() => loaderMap.GetType().GetMethod("Run")!.Invoke(loaderMap,
            new object?[]{Activator.CreateInstance(ModType("Network+Rotation")),null,0L,0});
        LoadTick();
        Require(smelt.heldObject.Value?.ItemId == "334" && ore.isEmpty(), "Pipe deposit wakes Hopper");
        smelt.MinutesUntilReady = 0;
        smelt.readyForHarvest.Value = true;
        LoadTick();
        Require(bars.Items[0].ItemId == "334" && smelt.heldObject.Value?.ItemId == "334"
            && loader.isEmpty() && !smelt.readyForHarvest.Value, "Pipe harvest wakes Hopper");
        var pot = new CrabPot();
        room.Objects.Add(new Vector2(12,1), pot);
        var baitBox = new Chest(true);
        baitBox.Items.Add(ItemRegistry.Create("(O)685", 2));
        long owner = pot.owner.Value;
        Require(Move(baitBox,pot) && pot.bait.Value?.Stack == 1 && baitBox.Items[0].Stack == 1
            && !Move(baitBox,pot) && pot.owner.Value == owner, "Crab pot bait and owner");
        void RefreshPot() => entry.GetMethod("RefreshPot", flags)!.Invoke(null, new object[]{pot});
        pot.tileIndexToShow = 710;
        RefreshPot();
        Require(pot.tileIndexToShow == 713, "Remote bait sprite");
        pot.lidFlapping = true;
        pot.tileIndexToShow = 711;
        RefreshPot();
        Require(pot.tileIndexToShow == 711, "Manual lid animation preserved");
        pot.lidFlapping = false;
        pot.heldObject.Value = ItemRegistry.Create<Obj>("(O)717");
        pot.tileIndexToShow = 714;
        pot.readyForHarvest.Value = true;
        Require(Move(pot,baitBox) && pot.bait.Value == null && pot.heldObject.Value == null
            && !pot.readyForHarvest.Value && pot.tileIndexToShow == 710 && baitBox.Items.CountItemStacks() == 2,
            "Crab pot empty and reset");
        pot.tileIndexToShow = 714;
        pot.shakeTimer = 2500;
        RefreshPot();
        Require(pot.tileIndexToShow == 710 && pot.shakeTimer == 0, "Remote collection clears shake and catch sprite");
        Require(Move(baitBox,pot) && baitBox.Items.CountItemStacks() == 1 && pot.bait.Value != null,
            "Crab pot rebait");
        // Use actual farm water properties, but never touch a player's farm.
        var shore = new GameLocation { map = Game1.content.Load<xTile.Map>("Maps/Farm") };
        var bank = (from x in Enumerable.Range(3,shore.map.Layers[0].LayerWidth - 7)
                    from y in Enumerable.Range(3,shore.map.Layers[0].LayerHeight - 7)
                    where !shore.isWaterTile(x-1,y) && !shore.isWaterTile(x,y)
                        && shore.isWaterTile(x+2,y) && CrabPot.IsValidCrabPotLocationTile(shore,x+3,y)
                    select new Vector2(x,y)).First();
        var bankPipe = ItemRegistry.Create<Obj>("(BC)" + pipeId);
        var trap = new CrabPot();
        var suppliesBox = new Chest(true);
        suppliesBox.Items.Add(ItemRegistry.Create("(O)685", 3));
        var waterTile = bank + new Vector2(3,0);
        shore.Objects.Add(bank, bankPipe);
        shore.Objects.Add(waterTile, trap);
        shore.Objects.Add(bank - Vector2.UnitX, suppliesBox);
        bankPipe.modData[modes] = "J4545";
        bankPipe.modData["NsTut.Automation/ReceiveRules"] = pipe.modData["NsTut.Automation/Rules"];
        var invalid = settings.Invoke(null,new object[]{bankPipe})!;
        Require((string)invalid.GetType().GetMethod("Encode")!.Invoke(invalid,null)! == "J4444", "Missing primary Both rules fail closed");
        bankPipe.modData["NsTut.Automation/Rules"] = pipe.modData["NsTut.Automation/Rules"];
        entry.GetMethod("RepairPulls", flags)!.Invoke(null, new object[] { shore,bank,bankPipe });
        Require(bankPipe.modData[modes] == "J4545", "Keep shore connection during reload");
        var network = entry.GetMethod("Scan", flags)!.Invoke(null, new object[] { shore })!;
        var turns = Activator.CreateInstance(ModType("Network+Rotation"));
        void Tick() => network.GetType().GetMethod("Run")!.Invoke(network, new object?[] { turns,null,0L,0 });
        Tick();
        Require(trap.bait.Value != null && suppliesBox.Items[0].Stack == 2, "Shoreline bait across water");
        trap.heldObject.Value = ItemRegistry.Create<Obj>("(O)717");
        trap.readyForHarvest.Value = true;
        Tick();
        Tick();
        Require(trap.bait.Value != null && trap.heldObject.Value == null && suppliesBox.Items[0].Stack == 1
            && suppliesBox.Items[1]?.QualifiedItemId == "(O)717", "Both returns catch and reloads bait");
        var worms = ItemRegistry.Create<Obj>("(BC)154");
        worms.heldObject.Value = ItemRegistry.Create<Obj>("(O)685");
        worms.readyForHarvest.Value = true;
        shore.Objects.Add(bank - Vector2.UnitY, worms);
        trap.bait.Value = null;
        bankPipe.modData[modes] = "J2544";
        network = entry.GetMethod("Scan", flags)!.Invoke(null, new object[] { shore })!;
        turns = Activator.CreateInstance(ModType("Network+Rotation"));
        Tick();
        Require(trap.bait.Value?.ItemId == "685" && worms.MinutesUntilReady > 0, "Worm bin to offshore pot through pipe");
        bankPipe.modData[modes] = "J4545";
        shore.Objects.Add(bank + Vector2.UnitX, ItemRegistry.Create<Obj>("(BC)71"));
        shore.Objects.Remove(waterTile);
        entry.GetMethod("UnplugShore", flags)!.Invoke(null,new object[]{shore,waterTile});
        Require(bankPipe.modData[modes] == "J4045", "Removing distant pot resets only its end");

        // Isolated farm with real building definitions, inventories and conversion rules.
        var farm = new Farm { map = shore.map };
        var station = new Vector2(8,8);
        var feeder = ItemRegistry.Create<Obj>("(BC)" + pipeId);
        var depot = new Chest(true);
        farm.Objects.Add(station, feeder);
        farm.Objects.Add(station - Vector2.UnitX, depot);
        var edge = station + Vector2.UnitX;
        Building Install(string type)
        {
            farm.buildings.Clear();
            var building = Building.CreateInstanceFromId(type, edge - Vector2.UnitY);
            building.LoadFromBuildingData(building.GetData(), forConstruction: true);
            building.daysOfConstructionLeft.Value = 0;
            farm.buildings.Add(building);
            feeder.modData[modes] = "J4545";
            feeder.modData["NsTut.Automation/Rules"] = pipe.modData["NsTut.Automation/Rules"];
            feeder.modData["NsTut.Automation/ReceiveRules"] = bankPipe.modData["NsTut.Automation/ReceiveRules"];
            entry.GetMethod("RepairPulls", flags)!.Invoke(null, new object[] { farm,station,feeder });
            Require(feeder.modData[modes] == "J4545", type + " edge recognized");
            network = entry.GetMethod("Scan", flags)!.Invoke(null, new object[] { farm })!;
            turns = Activator.CreateInstance(ModType("Network+Rotation"));
            return building;
        }
        void DrawEditor(string kind)
        {
            var draft = settings.Invoke(null,new object[]{feeder});
            var editor = (IClickableMenu)create.Invoke(null,new object?[]{farm,station,draft,null})!;
            Require(editor.width <= Game1.uiViewport.Width && editor.height <= Game1.uiViewport.Height,kind + " editor bounds");
            editor.receiveLeftClick(editor.xPositionOnScreen + 286 * editor.width / 752,
                editor.yPositionOnScreen + 215 * editor.height / 550, false);
            using var batch = new SpriteBatch(Game1.graphics.GraphicsDevice);
            batch.Begin(samplerState: SamplerState.PointClamp);
            editor.draw(batch);
            batch.End();
        }
        const string machineKey = "NsTut.Automation/Machine";
        var buildingLayout = Activator.CreateInstance(ModType("Layout"));
        void Sync() => entry.GetMethod("SyncMachines",flags)!.Invoke(null,new[]{farm,buildingLayout,network});
        Vector2? Outlet()
        {
            var port = ModType("FarmPort").GetMethod("At",flags)!.Invoke(null,new object[]{farm,edge})!;
            return (Vector2?)port.GetType().GetProperty("Outlet",BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(port);
        }
        var mill = Install("Mill");
        Require(Outlet() == edge + new Vector2(3,0), "Empty mill head on collection box");
        Sync();
        Require(mill.modData[machineKey].StartsWith("B"), "Co-op mill protects both directions");
        DrawEditor("Mill");
        var recipe = mill.GetData().ItemConversions.First();
        var hopper = mill.GetBuildingChest(recipe.SourceChest);
        var flour = mill.GetBuildingChest(recipe.DestinationChest);
        depot.Items.Add(ItemRegistry.Create("(O)388"));
        depot.Items.Add(ItemRegistry.Create("(O)262",2));
        Tick();
        Require(hopper.Items.Count == 1 && hopper.Items[0].ItemId == "262" && depot.Items[1].Stack == 1,
            "Mill accepts wheat and skips wood");
        var wheatRecipe = mill.GetItemConversionForItem(hopper.Items[0], hopper);
        mill.CheckItemConversionRule(wheatRecipe, new StardewValley.Internal.ItemQueryContext(farm,null,null,"Mill integration"));
        Require(flour.Items.Any(i => i.ItemId == "246"), "Native wheat conversion");
        var previousMenu = Game1.activeClickableMenu;
        try
        {
            Game1.activeClickableMenu = new ItemGrabMenu(flour.Items);
            Tick();
            Require(flour.Items.Any(i => i.ItemId == "246"), "Open mill collection menu blocks extraction");
        }
        finally { Game1.activeClickableMenu = previousMenu; }
        Tick();
        Require(flour.Items.Count == 0 && depot.Items.Any(i => i.ItemId == "246"), "Mill returns flour");
        var pond = (FishPond)Install("Fish Pond");
        Require(Outlet() == pond.GetItemBucketTile(), "Empty pond head on collection bucket");
        Sync();
        Require(pond.modData[machineKey].StartsWith("H"), "Co-op pond protects only harvest");
        feeder.modData[modes] = "J4240";
        network = entry.GetMethod("Scan", flags)!.Invoke(null, new object[] { farm })!;
        DrawEditor("Pond");
        pond.output.Value = ItemRegistry.Create("(O)812",2);
        Tick();
        Require(pond.output.Value == null && depot.Items.Any(i => i.ItemId == "812" && i.Stack == 2), "Pond harvest");
        pond.output.Value = ItemRegistry.Create("(O)812");
        pond.tileX.Value += 8;
        Tick();
        Require(pond.output.Value != null, "Moved pond no longer reachable");
        network = entry.GetMethod("Scan", flags)!.Invoke(null, new object[] { farm })!;
        Sync();
        Require(!pond.modData.ContainsKey(machineKey), "Moved pond releases co-op guard");
        if (!Game1.player.team.useSeparateWallets.Value)
        {
            farm.buildings.Clear();
            var shipping = Building.CreateInstanceFromId("Shipping Bin",edge);
            shipping.daysOfConstructionLeft.Value = 0;
            farm.buildings.Add(shipping);
            feeder.modData[modes] = "J4040";
            DrawEditor("Shipping");
            feeder.modData[modes] = "J4042";
            var adapter = (Obj)ModType("FarmPort").GetMethod("At",flags)!.Invoke(null,new object[]{farm,edge})!;
            var shippingBin = farm.getShippingBin(Game1.MasterPlayer);
            network = entry.GetMethod("Scan", flags)!.Invoke(null, new object[] { farm })!;
            Tick();
            Require(!Move(depot,adapter) && shippingBin.Count == 0, "No default sales");
            var deny = Activator.CreateInstance(rule,0,true,new string[]{"(O)388"});
            Require(!(bool)move.Invoke(null,new[]{depot,adapter,empty,deny})! && shippingBin.Count == 0, "Block lists cannot sell");
            var allow = Activator.CreateInstance(rule,0,false,new string[]{"(O)812"});
            var rules = Activator.CreateInstance(ModType("Routing"),empty,allow,empty,empty)!;
            feeder.modData["NsTut.Automation/Rules"] = (string)rules.GetType().GetMethod("Encode")!.Invoke(rules,null)!;
            network = entry.GetMethod("Scan", flags)!.Invoke(null, new object[] { farm })!;
            Tick();
            Require(shippingBin.Count == 0, "An inherited Allow list cannot ship");
            var editType = ModType("PipeEdit");
            var binEdit = Activator.CreateInstance(editType)!;
            void Set(string key, object value) => editType.GetProperty(key)!.SetValue(binEdit,value);
            bool SaveBin() => (bool)entry.GetMethod("SaveEdit", flags)!.Invoke(null, new[]{farm,binEdit})!;
            Set("X",(int)station.X);
            Set("Y",(int)station.Y);
            Set("Location",farm.NameOrUniqueName);
            Set("Modes",feeder.modData[modes]);
            Set("Rules",feeder.modData["NsTut.Automation/Rules"]);
            Set("Revision",feeder.modData[revision] = Guid.NewGuid().ToString("N"));
            Require(!SaveBin(), "Open editor cannot transfer settings onto a new shipping bin");
            Set("ShippingBins",entry.GetMethod("ShippingBins",flags)!.Invoke(null,new object[]{farm,station})!);
            Require(SaveBin(), "Save bin-specific rule");
            network = entry.GetMethod("Scan", flags)!.Invoke(null, new object[] { farm })!;
            Tick();
            Require(shippingBin.Count == 1
                && shippingBin[0].ItemId == "812" && depot.Items.Single(i => i.ItemId == "812").Stack == 1, "Allowlisted shipping");

            // Clearing a bin list changes the farmhand's manual harvest guard
            // even though neither end changes its visible mode.
            var sourceTile = station - Vector2.UnitX;
            farm.Objects.Remove(sourceTile);
            farm.Objects.Add(sourceTile,ItemRegistry.Create<Obj>("(BC)105"));
            var remote = Activator.CreateInstance(ModType("Layout"))!;
            var mapField = remote.GetType().GetField("Map")!;
            bool ScanGuard()
            {
                var view = entry.GetMethod("ScanView",flags)!.Invoke(null,new[]{farm,remote})!;
                mapField.SetValue(remote,view);
                return (bool)view.GetType().GetMethod("Automates",BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(view,new object[]{sourceTile,true})!;
            }
            Require(ScanGuard(),"Farmhand sees active tapper route");
            Set("Revision",feeder.modData[revision]);
            Set("Rules",pipe.modData["NsTut.Automation/Rules"]);
            Require(SaveBin() && feeder.modData[modes] == "J4042","Clear shipping list without changing modes");
            entry.GetMethod("RefreshView",flags)!.Invoke(null,new[]{remote});
            Require(mapField.GetValue(remote) == null && !ScanGuard(),"Filter change releases farmhand harvest guard");
        }
        var treeTile = new Vector2(12,13);
        var oak = new Tree("1",5);
        farm.terrainFeatures.Add(treeTile,oak);
        foreach (string id in new[]{"105","264"})
        {
            var tapper = ItemRegistry.Create<Obj>("(BC)" + id);
            farm.Objects.Add(treeTile,tapper);
            tapper.heldObject.Value = ItemRegistry.Create<Obj>("(O)725");
            tapper.readyForHarvest.Value = true;
            Require(Move(tapper,depot) && !tapper.readyForHarvest.Value && tapper.heldObject.Value != null
                && tapper.MinutesUntilReady > 0, "Tapper restarts " + id);
            farm.Objects.Remove(treeTile);
        }

        var press = Place(6,"16");
        press.heldObject.Value = ItemRegistry.Create<Obj>("(O)424");
        press.readyForHarvest.Value = true;
        var outside = new Cask(new Vector2(7,1));
        room.Objects.Add(new(7,1),outside);
        Require(!Move(press,outside) && press.heldObject.Value != null, "Cask outside cellar");
        var cellar = new Cellar();
        var cask = new Cask(new Vector2(2,2));
        cellar.Objects.Add(new(2,2),cask);
        Require(Move(press,cask) && cask.heldObject.Value?.QualifiedItemId == "(O)424", "Cellar cask");
    }
}
