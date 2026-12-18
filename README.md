# NsTut Automation 0.4.0

Experimental single-player SMAPI mod for Stardew Valley 1.6.15 on PC.

## Build a line

Craft each **Transfer Pipe** with one copper bar and five wood. Place pipes on adjacent tiles, including turns. Right-click a pipe, choose one setting per compass side and click **Save**. **Cancel** and **Esc** discard changes.

| Side setting | Effect |
| --- | --- |
| Auto | Connect to adjacent pipes, avoiding obvious parallel runs. Never access storage or machines on this side. |
| Link | Force a pipe connection where Auto skipped it. The opposite side must allow pipe links. |
| Pull | Take from the adjacent chest or collect finished goods from the adjacent machine. |
| Send | Deliver to the adjacent chest or load the adjacent machine. |
| Closed | Cut this connection on both ends. Overrides Link. |

For a west-to-east line, set the first pipe's West side to Pull and the last pipe's East side to Send. Leave intermediate pipes on Auto. A single pipe can have both settings. Hover over an endpoint pipe for turquoise input and gold output arrows. A turquoise pulse follows a successful transfer.

## Separate, cross or combine

- **Adjacent lines** can run side by side. Auto uses local neighbors and cannot infer every layout. To guarantee isolation, set one side of each unwanted shared edge to Closed. To reconnect, return that side to Auto or Link and check that the other side allows links.
- **Bridge** keeps north/south and east/west independent on the same tile. The raised horizontal pipe passes over the vertical pipe. Both can transfer at once. The lines can still meet at a junction elsewhere.
- **Junction** connects all open pipe links. Use branches and multiple Pull and Send sides for many-to-many routing. Use Link to force a branch when Auto leaves a gap. A bridge and junction use the same item.
- Existing configured 0.3.0 pipes keep their two endpoint sides and close unused sides. To extend one, change the side facing the new pipe to Auto. Previously saved Off settings remain closed. New pipes start with all sides on Auto.

## Routing

Every ten in-game minutes each distinct source gets up to one successful transfer per connected network. Source priority rotates. Destinations are tried in round-robin order, skipping full chests, busy machines and incompatible pairs. Rotation resets on reload. Each successful transfer follows a shortest path. Routing loops terminate, and a chest used as an input cannot also be an output within that same network. Separate networks can still move items back and forth through shared storage.

- Chest to chest moves one item from the first occupied slot. If every destination rejects it, the item waits.
- Chest to machine uses the game's hopper logic for one recipe including fuel.
- Machine to chest takes finished goods only. Overflow stays in the machine.
- Machine to machine is unsupported. Add an intermediate chest between two networks.

Use regular or big wood and stone chests. Supported machines are kegs, preserves jars, mayonnaise machines, cheese presses, looms, oil makers and furnaces. A shared network does not filter by item type. Separate raw ingredients and finished goods when they need different destinations. Avoid overlapping automation mods.

The mod uses SMAPI's bundled Harmony for placed pipes. The sprite sheet is generated from tube profiles and connection masks in `src/PipeArt.cs`.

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

The tests exercise menus, topology, pixel data, pulse paths and simulated storage and machine calls. Test in a disposable save before relying on a production setup.

## Gameplay checks

1. Connect an ore chest to a furnace. Use a separate line from the furnace to an output chest. Verify fuel consumption, blocked output and recovery.
2. Cross a wood line and a stone line on a Bridge. Confirm the outputs stay separate. Close one side and confirm the other line continues.
3. Switch to Junction. Verify output rotation and recovery after freeing a full chest. Save and reload to check the selected sides and mode.
