# NsTut Automation 0.7.4

Experimental single-player SMAPI mod for Stardew Valley 1.6.15 on PC.

## Build a line

Craft each **Transfer Pipe** with one copper bar and five wood. Place pipes on adjacent tiles, including turns. You can walk over pipes and bridges. New pipes visually connect to adjacent pipes, supported chests and machines. Only Pull extracts items. With no Pull on a connected line, nothing moves. Right-click a pipe and click a neighbor in the diagram. Choose the mode on the right, repeat for any other sides and click **Save**. In the main editor, **Cancel** and **Esc** discard changes. In the picker they return to the editor with your draft intact.

| Neighbor | Available modes | Default behavior |
| --- | --- | --- |
| Chest or machine | Receive, Pull, Closed | Receive items. Pull extracts items or finished products. |
| Another pipe | Auto, Connected, Closed | Auto follows the layout. Select Connected to join parallel lines deliberately. |
| Empty tile | Auto-connect, Closed | Connect when a pipe, supported chest or machine is placed there. |

Closed blocks the edge from either end. Filters and priority appear only for Receive and Pull on a chest or machine. A saved setting that no longer fits its neighbor stays inactive until a compatible neighbor returns or you choose a new mode.

For a west-to-east line, set the first pipe's West side to Pull. Leave the other sides at their defaults. A brass collar with an inward chevron marks each connected Pull side. A red collar with a pale X marks a Pull side with a missing or unsupported source. Hover to see gold Receive arrows. A turquoise pulse follows a successful transfer.

**Upgrading from 0.6.x**

Saved Send sides become Auto with the same filters and priority. Previously neutral Auto sides can now receive items from an existing Pull on their network. Set unwanted destinations to Closed.

## Filtering and priority

Select a chest or machine on a **Pull** or **Receive** side in the diagram. The arrow points in the direction items travel. Rules belong to that side and stay saved if you switch its mode.

1. Choose **High**, **Normal** or **Low**. Sources with higher priority get first access to limited space. The network tries higher-priority destinations before overflow storage. Within a priority level, the next turn starts after the last successful inventory. A failed check keeps the same starting position.
2. Choose **Allow** to pass only listed items or **Block** to reject listed items. Empty lists pass everything.
3. Click **+** and start typing a name or item ID. Search includes the object catalog, even items you do not have. Press Enter to select the first match on the current page. Click X to clear the search and show samples from adjacent chests, machine outputs and your backpack. The picker copies the type without moving the item. Use Prev and Next to page, click a filled slot to replace its sample or right-click to remove it. You can list five types per side. Esc closes the picker first.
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
- Existing configured 0.3.0 pipes keep their two endpoint sides and close unused sides. To extend one, select Connected on the side facing the new pipe. Previously saved Off settings remain closed. New pipes use the defaults above.

## Routing

Active networks check every 250 milliseconds of unpaused real time by default. Each distinct source gets up to one successful transfer per connected network per check. A chest feeding another chest can move four items per second. Machine processing time still follows the game clock.

Change `TransferIntervalMs` in `Mods/NsTut.Automation/config.json` and restart the game to adjust the interval from 50 to 5000 milliseconds. A game pause or frame stall does not cause a burst of missed transfers.

Locations with pipes cache their connections, endpoint groups and frequently used animation paths. Placement, removal and configuration changes invalidate the layout. An idle group backs off to a one-second retry at default speed. Chest changes wake affected groups for the next check. Long routes transfer immediately and display a traveling pulse independently of the schedule.

Round-robin order rotates within each priority tier, skipping full chests, busy machines and incompatible pairs. Rotation resets on reload. Each successful transfer follows a shortest path. Routing loops terminate, and a chest used as an input cannot also be an output within that same network. Separate networks can still move items back and forth through shared storage.

- Chest to chest moves one item from the first eligible slot that fits. If every destination rejects it, the item waits.
- Chest to machine uses the game's hopper logic for one recipe including fuel.
- Machine to chest takes finished goods only. Overflow stays in the machine.
- Machine to machine passes a finished stack directly to an idle machine that accepts it. Only the amount required by the recipe is consumed. A rejected recipe leaves the output untouched. No other inventories contribute fuel or combine stacks during a direct handoff. Use a buffer chest for recipes that need multiple ingredients or several batches.
- A wood chipper can supply a charcoal kiln when it produces at least ten wood. A cheese press or keg can feed a compatible cask in a valid aging location.

Use regular or big wood and stone chests. Supported machines are kegs, preserves jars, mayonnaise machines, cheese presses, looms, oil makers, furnaces, wood chippers, charcoal kilns, recycling machines and casks. Use filters to separate raw ingredients and finished goods. Avoid overlapping automation mods.

The mod uses SMAPI's bundled Harmony for placed pipes. The sprite sheet is generated from tube profiles and connection masks in `src/PipeArt.cs`.

## Troubleshooting

- **Inactive port or red collar.** Pull needs a supported chest or machine. Connected needs another pipe. Replace the neighbor or select a compatible mode and save.
- **Connected but idle.** Confirm at least one Pull has items or finished goods and a different destination has space. Hover to check Receive arrows. Inspect both ends of a Separate link for Closed. Choose Connected to join parallel lines. Use Junction where a route needs to turn across a Bridge.
- **Recipe rejected.** Check the machine is idle, the recipe is valid there and the input stack is large enough. Keep fuel in the source chest. Use a buffer chest if a direct handoff needs extra ingredients.
- **Unexpected filtering.** Check both Pull and Receive lists for the primary item. Inspect every side touching the inventory for alternative rules. Close unwanted connections and check for another network sharing the chest.

## Build on Windows

Install Stardew Valley and [SMAPI 4.1 or later](https://smapi.io/), launch once and close the game. Use the .NET 8 SDK from the repository root.

```powershell
dotnet run --project tests
dotnet build src -c Release
```

To install into the game's Mods folder, run the following with your game path. Omit the GamePath argument if auto-detection works.

```powershell
dotnet build src -c Release -p:EnableModDeploy=true '-p:GamePath=D:\SteamLibrary\steamapps\common\Stardew Valley'
```

The tests exercise filters, priority fallback, direct handoffs, timing, idle wakeup, menus, topology, pixel data, pulse paths and simulated storage and machine calls. The cached-route microbenchmark excludes rendering and real game inventory costs. Test in a disposable save before relying on a production setup.

## Gameplay checks

1. Connect an ore chest to a furnace. Use a separate line from the furnace to an output chest. Verify fuel consumption, blocked output and recovery.
2. Cross a wood line and a stone line on a Bridge. Confirm the outputs stay separate. Close one side and confirm the other line continues.
3. Switch to Junction. Verify output rotation and recovery after freeing a full chest. Save and reload to check the selected sides and mode.
