# Simple Logistics

Move items between chests and machines on your Stardew Valley farm. Feed a row of furnaces, sort a mining haul or connect a wood chipper to a charcoal kiln. You can walk over the pipes, and everyone on a co-op farm can edit them.

[Build your first line](#build-a-line) · [Farm layouts](#farm-layouts) · [Troubleshooting](#troubleshooting) · [Release notes](changelog/)

## Install or update

1. Install [SMAPI](https://smapi.io/) for Stardew Valley on PC. Check the latest Simple Logistics file on CurseForge for supported game versions. The [mod manifest](src/manifest.json) lists the minimum SMAPI version for this source tree.
2. Close the game. Extract the latest Simple Logistics ZIP into the game's `Mods` folder. The manifest should be at `Mods/NsTut.Automation/manifest.json`. This folder keeps the original internal ID so saved pipes and configuration still work.
3. For updates, replace the DLL and manifest in that folder. Keep `config.json` and remove any duplicate installation. Update every co-op PC before loading the farm.
4. Launch through SMAPI and look for **Transfer Pipe** in the crafting menu.

Back up your save before uninstalling. Remove placed pipes and any stored pipe items before removing the mod.

## Playing together

Install the same build on the host and every farmhand's PC before loading the farm. Split-screen players share one installation. The recipe unlocks for each farmer. Anyone can place, walk over, configure or remove a pipe, regardless of who crafted it. Settings live on the placed pipe in the farm save. Existing pipes keep their settings.

The host runs each network once using the host's transfer interval, even if the builder leaves. Open chests pause transfers involving that chest until the game releases its lock. Farmhands send edits to the host. If two players edit the same pipe, the first save wins. Reopen the editor if someone changed or replaced the pipe.

To prevent duplicate harvests and lost ingredients under network delay, farmhands can manually load a machine if no complete route feeds it, and harvest if no complete route collects from it. Close the relevant pipe connections before overriding an automated direction or removing a machine. The host can interact directly. When a route changes, the host waits for farmhands in that location to confirm the new machine settings before transferring. This can briefly delay the first transfer. Other machines and chest routes continue running. If someone in a location has a missing or incompatible version, the host gets a warning and machine routes there pause until they leave or reconnect with the matching version.

Animations are sent only to players in the location. Very busy networks may show fewer pulses than actual transfers.

## Build a line

Craft each **Transfer Pipe** with one copper bar and five wood. Place pipes on adjacent tiles, including turns. You can walk over pipes and bridges. New pipes visually connect to adjacent pipes, supported chests and machines. Pull and Both extract items. A line with only Receive connections waits for a source. Right-click a pipe and click a neighbor in the diagram. Choose the mode on the right, repeat for any other sides and click **Save**. In the main editor, **Cancel** and **Esc** discard changes. In the picker they return to the editor with your draft intact.

| Neighbor | Available modes | Default behavior |
| --- | --- | --- |
| Chest or machine | Receive, Pull, Both, Closed | Receive items. Pull extracts items or finished products. Both does both jobs through one side. |
| Passive producer or Auto-Grabber | Idle, Pull, Closed | Choose Pull to start collecting. |
| Incubator or shipping bin | Receive, Closed | Shipping requires an Allow list. |
| Another pipe | Auto, Connected, Closed | Auto follows the layout. Select Connected to join parallel lines deliberately. |
| Empty tile | Auto-connect, Closed | Connect when a pipe, supported chest or machine is placed there. |

Closed blocks the edge from either end. Both has separate **Pull rules** and **Receive rules** tabs. Each tab has its own priority and item filter. A saved setting that no longer fits its neighbor stays inactive until a compatible neighbor returns or you choose a new mode.

For a west-to-east line, set the first pipe's West side to Pull. Leave the other sides at their defaults. A brass collar with an inward chevron marks each connected Pull side. Removing a chest or machine resets just that connection to Auto and clears its filter and priority. A replacement starts on Receive unless you explicitly closed that side. Closed sides stay closed. Saved Pull and Both sides facing empty tiles reset automatically on load. A red collar with a pale X marks an unsupported or unresolved source. Hover to see gold Receive arrows. A turquoise pulse follows a successful transfer.

### Existing farms

Older two-ended pipes keep their configured sides. Unused sides and saved Off settings stay closed. To extend a line, open the side facing the next pipe. Saved Send sides retain their rules and appear as Receive beside a chest or machine. Check any neutral connections, since they can receive from a Pull on the same network. Close unwanted destinations.

## Farm layouts

Feed ore and coal from the red chest. Set Pull on each furnace's right side to collect bars in the blue chest.

![Three furnaces in parallel](artwork/demo/smelting.png)

A bridge keeps wood moving left to right and stone moving top to bottom without mixing.

![Two independent routes](artwork/demo/bridge.png)

Feed hardwood to the wood chipper. Pull wood into the charcoal kiln when there's enough for a batch, then pull coal into storage.

![Chipper and kiln](artwork/demo/charcoal.png)

Use a regular junction and three Receive filters to sort copper, iron and gold ore.

![Ore sorter](artwork/demo/sorting.png)

## Filtering and priority

Select a chest or machine on a **Pull**, **Receive** or **Both** side in the diagram. The arrow points in the direction items travel. Rules belong to that side and stay saved if you switch its mode.

1. Choose **High**, **Normal** or **Low**. Sources with higher priority get first access to limited space. The network tries higher-priority destinations before overflow storage. Within each priority level, sources still waiting go first on the next check. Successful sources move to the back together, so a separate stone delivery cannot reset the turn of two wood sources competing for space.
2. Choose **Allow** to pass only listed items or **Block** to reject listed items. Empty lists pass everything.
3. Click **+** and start typing a name or item ID. Search includes the object catalog, even items you do not have. Exact IDs such as `16` or `(O)16` rank first. For duplicate names like Stone, inventory materials appear ahead of breakable nodes. Hover over a match to see its qualified ID. Press Enter to select the first match on the current page. Click X to clear the search and show samples from adjacent chests, machine outputs and your backpack. The picker copies the type without moving the item. Use Prev and Next to page, click a filled slot to replace its sample or right-click to remove it. You can list five types per side. Esc closes the picker first.
4. Save the pipe. The Pull and Receive filters must both allow the primary item. Quality and flavor variants sharing a qualified item ID match together. A recipe can also consume required fuel from its source chest.

For example, set a furnace's Receive side to High and allow copper ore. Set an overflow chest to Low. Keep coal with the ore and block coal on the overflow chest so it stays available for smelting. If the furnace cannot accept the recipe, another matching destination can receive the ore.

### Multiple connections to one inventory

Within each network these rules apply separately to Pull and Receive on the same chest or machine.

- If any side has a nonempty filter, only filtered sides participate. Even a High unfiltered side cannot bypass a filter.
- Each filtered side is an alternative. Wood-only and stone-only sides accept both materials between them. To ban an item, reject it on every participating side.
- Without filters, High or Low overrides plain Normal sides. High wins if both High and Low are present.
- Each inventory gets one turn per priority level regardless of side count. Each source gets at most one successful transfer per check across all priorities.

## Separate, cross or combine

- **Adjacent lines** can run side by side. Automatic routing uses local neighbors and cannot infer every layout. To guarantee isolation, set one side of each unwanted shared edge to Closed. To reconnect, select Connected and check that the other side allows links.
- **Bridge** keeps north/south and east/west independent on the same tile. The raised horizontal pipe passes over the vertical pipe. Both can transfer at once. The lines can still meet at a junction elsewhere.
- **Junction** connects all open pipe links. Use branches and multiple Pull and Receive sides for many-to-many routing. Use Connected to force a branch when Auto leaves a gap. A bridge and junction use the same item.

## One pipe for input and output

Put one pipe between a chest and a furnace. Set both ends to **Both**. Put five copper ore and one coal in the chest. The furnace loads, then returns the bar to the same chest when finished. On a larger network, set the chest's Pull rules to allow ore and the Receive rules to allow bars. A double chevron marks Both.

For two Both chests, give items a clear direction. A transfer is skipped if the same item could go straight back through the same network. For example, let one chest pull wood and receive stone, and let the other pull stone and receive wood.

## Crab pots

Place a pipe on land in the same row or column as a crab pot. The pipe reaches the first pot up to three tiles away, spanning one empty bank tile and then water. A placed object in the gap stops the connection. The extension follows the floating pot and cannot be picked up separately.

For automatic bait, set a **Worm Bin** or **Deluxe Worm Bin** to **Pull**, each crab pot to **Both**, and the catch chest to **Receive**. Block Bait and Deluxe Bait on the chest so it leaves bait for the pots. Both bins start another production cycle when their last bait is taken.

For a chest supplying bait, set the pot side and a connected bait chest to **Both**. Put bait in the chest. The pipe delivers one bait, waits for a catch, then collects it and rebaits the pot. If storage is full, the catch stays in the pot. The pot keeps its owner and respects Luremaster. Automated collection gives the stored catch without manual fishing XP, catch records or the manual double-catch bonus.

## Farm buildings and tappers

Place a pipe directly beside the building footprint or tapped tree trunk. Multiple connections to a building share one inventory. The pipe enters at the chosen edge. A single brass head marks the mill output box or fish pond bucket. A double chevron appears if any mill connection uses Both. Moving a building disconnects the old pipe sides.

- **Mill your crops.** Connect a pipe to any edge of a completed mill. Set the mill and chest to Both to send eligible crops and collect finished goods after overnight processing.
- **Collect pond and tree products.** Choose Pull beside a fish pond, tapper or heavy tapper. Stock fish and complete pond requests by hand.
- **Ship selected goods.** Connect to a farm shipping bin or mini-shipping bin and set a Receive **Allow** list on the bin side. Empty lists and Block pause sales. All qualities of each listed, shippable item qualify. With separate wallets, the host receives the proceeds. Sales are tied to the specific bin. Set the list again if the bin changes or a saved filter has no bin identity.

Ponds and tappers start on **Idle**. Pull collects the pond bucket without manual fishing XP and lets a tapped tree start its next cycle after collection. If storage fills up, the remaining product stays in place. Mini-shipping bins use their own storage capacity and the host’s inventory partition.

## Adjusting connector alignment

Pipes measure the visible edges of standard 16×32 station sprites automatically. The tube and the head use the same contact point for Receive, Pull and Both. You normally need no settings for a new machine.

For custom artwork, edit `ConnectorOverrides` in `Mods/NsTut.Automation/config.json` and restart the game. For example, to adjust only the left and bottom faces of the Worm Bin, keep your other settings and add this entry.

```json
{
  "TransferIntervalMs": 250,
  "ConnectorOverrides": {
    "(BC)154": { "Left": 12, "Bottom": 16 }
  }
}
```

- Use the qualified item ID, such as `(BC)DeluxeWormBin` or `(BC)Author.Mod_Machine`. The built-in refrigerators share `KitchenFridge`. For the moving crab pot use `(O)710`. Building sleeve keys include `Building/Mill` and `Building/Fish Pond`. Their shared output markers follow the game’s box and bucket locations.
- Name the face of the **machine**. A pipe to its left uses `Left`. A pipe below it uses `Bottom`. Omit any face to keep the automatic value.
- Each value is the distance into the 64-pixel tile from that edge. Zero touches the tile boundary. Try steps of 4 world pixels, equal to one sprite pixel. Values are limited to 0–32. For tall sprites, `Top` also accepts −48 to 0 so the head can sit above the tile. Bends and crossings use the same contact point as straight pipes.
- These settings are local visuals. They do not change which tiles connect or what items move. Custom drawing code or nonstandard textures may need manual overrides.

## Routing

Active networks check every 250 milliseconds of unpaused real time by default. Each distinct source gets up to one successful transfer per connected network per check. A chest feeding another chest can move four items per second. Machine processing time still follows the game clock.

Change `TransferIntervalMs` in `Mods/NsTut.Automation/config.json` and restart the game to adjust the interval from 50 to 5000 milliseconds. A game pause or frame stall does not cause a burst of missed transfers.

Locations with pipes cache their connections, endpoint groups and frequently used animation paths. Placement, removal and configuration changes invalidate the layout. An idle group backs off to a one-second retry at default speed. Chest changes wake affected groups for the next check. Long routes transfer immediately and display a traveling pulse independently of the schedule.

Within a priority tier, only the destination that accepted a delivery moves to the back of the queue. Skipped destinations keep their relative order. For example, deliveries to a stone chest leave two wood chests free to alternate. Busy machines, full chests and incompatible pairs are skipped. Rebuilding the layout or reloading resets the order. The pulse uses the shortest pipe path among equivalent connections to the chosen inventories with the same priority and filter. Different rules and inventory priorities take precedence over distance. A source cannot send to itself. A chest that supplies this network can receive through an explicit Both side. Separate networks can still move items back and forth through shared storage.

- Chest to chest moves one item from the first eligible slot that fits. For the chosen pair of chests, equal-priority Pull and Receive alternatives are checked together in slot order. If every destination rejects it, the item waits.
- Chest to machine uses the game's hopper logic for one recipe including fuel.
- Multiple chests, finished machine outputs or a mix of both can contribute to one recipe. Each source needs a Pull or Both path to the same idle machine. The paths may enter on different sides. Only stack-compatible items combine. Each contribution must pass the filters along its own route. The game decides the recipe and how much to consume. For example, a furnace can draw coal directly from a ready charcoal kiln. Set Pull beside the ore chest and beside the kiln. Both routes must reach a Receive or Both side of the same furnace. They can share a line or enter separately. The ore route must allow the primary item and the kiln route must allow coal. Coal already in the ore chest is used first. Coal waits in the kiln until a whole recipe can start, unless another destination accepts it.
- Machine to chest takes finished goods only. Overflow stays in the machine.
- Machine to machine passes a finished stack directly to an idle machine that accepts it. Only the amount required by the recipe is consumed. A rejected recipe leaves the output untouched. If the stack is insufficient, other connected sources can supply the rest. Use a buffer chest to accumulate successive batches from one machine.
- Two wood chippers can supply a charcoal kiln when their finished stacks add up to ten wood or more. A cheese press or keg can feed a compatible cask in a valid aging location.

## Stations and storage

- **Storage** includes regular and big wood and stone chests, Junimo Chests, Hoppers, Mini-Fridges and kitchen refrigerators on both farms. Junimo Chests share an inventory and a transfer turn on the same network. A Hopper still performs its own vanilla loading.
- **Pull only** includes both Worm Bins, Bee Houses, Mushroom Logs and Boxes, Coffee Makers, Soda Machines, Solar Panels, Lightning Rods, both Tappers, the three daily gift statues and Auto-Grabbers.
- **Receive only** includes regular, Ostrich and Slime Incubators. The game handles egg compatibility and hatching.
- **Load and collect** includes Furnaces, Heavy Furnaces, Charcoal Kilns, Wood Chippers, Recycling Machines, Kegs, Casks, Preserves Jars, Mayonnaise Machines, Cheese Presses, Looms, Oil Makers, Fish Smokers, Bait Makers, Dehydrators, Bone Mills, Seed Makers, Slime Egg-Presses, Geode Crushers and Crystalariums. A seeded Crystalarium keeps repeating its gem.
- **Anvil and Deconstructor** require an explicit Receive Allow list. Choose the input trinket or crafted item. Keep the Anvil’s output separate from its supply or it can reforge the same trinket repeatedly and consume more Iridium Bars.
- Simple Logistics reads the game’s machine definitions. Machines with custom interactions may need separate integration. Avoid overlapping automation mods.

The mod uses SMAPI's bundled Harmony for placed pipes. The sprite sheet is generated from tube profiles and connection masks in `src/PipeArt.cs`.

## Troubleshooting

- **Machine errors in the SMAPI log.** If a transfer throws an exception, the network skips that source for the rest of the check, including lower priorities. Other sources and independent networks continue. The failing destination sits out the rest of the check. The network remembers failed destinations until they accept a transfer or the layout resets. Each check lets one of them retry. Checks alternate between trying healthy destinations first and retrying in normal priority order. Direct handoffs deduct the ingredients consumed from the staged stack even if the loader throws. The log identifies the location and source tile. A machine may already have consumed ingredients before throwing. Check its inventory and output before retrying manually. The scheduler cannot undo changes inside another mod.

- **All sides closed after loading.** A missing rules record is valid for older pipes. A present record must have four directions with Priority, Exclude and Items on each. Unknown, duplicate, incomplete or invalid fields disable the pipe. Review the sides and filters before saving a fresh configuration.

- **Inactive port or red collar.** Pull and Both need a supported chest or machine. Connected needs another pipe. Replace the neighbor or select a compatible mode and save.
- **Connected but idle.** Confirm at least one Pull or Both side has items or finished goods and a different destination has space. Hover to check Receive arrows. Check whether either side of a pipe link is Closed. Choose Connected to join parallel lines. Use Junction where a route needs to turn across a Bridge.
- **Recipe rejected.** Check the machine is idle, the recipe is valid there and the input stack is large enough. Keep fuel in the source chest or connect a ready charcoal kiln to the furnace. Check for a full ore batch and a route that accepts coal. Check each source filter and ensure any partial stacks can stack together.
- **Unexpected filtering.** Check both Pull and Receive lists for the primary item. Inspect every side touching the inventory for alternative rules. Close unwanted connections and check for another network sharing the chest.

## Build on Windows

Install Stardew Valley and [SMAPI](https://smapi.io/), launch once and close the game. Use a .NET SDK that supports the targets in the [mod](src/NsTut.Automation.csproj) and [test](tests/Tests.csproj) projects. Run these commands from the repository root.

```powershell
dotnet run --project tests
dotnet build src -c Release
```

For a CI build, run `./ci/build.ps1` in PowerShell. It uses `-GamePath`, then `STARDEW_GAME_PATH`, then the Steam installation registered on Windows. The build checks the game and SMAPI assemblies before compiling.

To install into the game's Mods folder, run the following with your game path. Omit the GamePath argument if auto-detection works.

```powershell
dotnet build src -c Release -p:EnableModDeploy=true '-p:GamePath=D:\SteamLibrary\steamapps\common\Stardew Valley'
```

For a complete release build, see the [release checklist](changelog/README.md).

The tests exercise filters, priority fallback, direct handoffs, timing, idle wakeup, menus, topology, pixel data, pulse paths and simulated storage and machine calls. The cached-route microbenchmark excludes rendering and real game inventory costs. Test in a disposable save before relying on a production setup.

## Optional SMAPI integration checks

Build the separate test mod with `dotnet build integration -c Release` using the same GamePath argument as above. In an isolated SMAPI mods directory, put the release mod and the test mod in separate subfolders, each with its own DLL and manifest. Launch SMAPI with `--mods-path` pointing to that directory and run `logistics_check` from the SMAPI console at the title screen. The command uses temporary locations and exercises the installed collision patch, assets, editor, live catalog searches, furnace fuel, kiln, chipper and cask behavior, a two-way crab pot line, mill conversion, pond harvest, shipping filters, tapper restarts, building editor rendering and co-op guards. These checks use a temporary farm in memory and leave player saves alone. The test mod is excluded from the release ZIP.

## Multiplayer checks

Use a disposable farm with one cabin, two matching installations or two split-screen players, and the default 250 ms interval.

1. Have the host place a pipe between two chests. Put 50 wood on the left. Open both editors before saving. Let the farmhand save Pull on the west side, then try saving Closed from the host's stale menu. Expect Pull to remain, a conflict warning and about four moves per second total.
2. Open the receiving chest on the farmhand. After the lock settles, both counts should stop changing until the menu closes. Confirm the two stacks still total 50. Repeat with the source.
3. Leave the farm as host. Have the farmhand remove and replace the pipe. The new pipe should start idle. Set Pull again and verify movement and pulses while the host is elsewhere.
4. Feed a furnace five copper ore and one coal. Pull from the other side into another chest. Verify one copper bar appears across both screens.
5. Test a bridge and filtered junction in separate sheds. Disconnect the builder, rejoin, sleep and reload. Check that settings and contents agree on both machines. Repeat with a remote farmhand and check manual machine interactions under latency.

6. Connect a mill on Both and a pond on Pull. Check the farmhand cannot collect an automated harvest twice, then close the connections and verify manual access returns. Move the buildings and check the old pipes reset.
7. With separate wallets, allow only wheat on the farm shipping bin, supply wheat and stone, and verify the host receives the wheat proceeds after sleeping. Clear the list and verify sales stop.

## Gameplay checks

1. Connect an ore chest to a furnace. Use a separate line from the furnace to an output chest. Verify fuel consumption, blocked output and recovery.
2. Cross a wood line and a stone line on a Bridge. Confirm the outputs stay separate. Close one side and confirm the other line continues.
3. Switch to Junction. Verify output rotation and recovery after freeing a full chest. Save and reload to check the selected sides and mode.
4. Place straight pipes and a bridge on flooring. Walk across both in four directions. Confirm boots draw above the pipe and the pipe above the floor. Open the editor, pick up a pipe with a tool and check the adjacent links retract. Check nearby chests still block movement.
5. Set each side to Pull in turn. Verify the brass chevron points inward without hovering, removing a source resets only its side, and replacing it starts on Receive. Set Pull again and check the collar meets the source. Check Receive arrows only appear on hover.
6. Increase UI scale and resize with the picker open. Check long localized names, search focus, Cancel, right-click removal and Save at the smallest usable window.
7. Move a chest, change locations, save and reload. Check that routes follow the new chest position and that no old pulse or transfer persists after returning to the title screen and loading another farm.
