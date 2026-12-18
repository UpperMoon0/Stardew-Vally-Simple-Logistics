# NsTut Automation 0.2.0

Experimental single-player SMAPI mod for Stardew Valley 1.6.15 on PC. The game build and playtest are pending.

## Transfer Pipe

Craft a pipe from one copper bar and five wood. Place it between two adjacent endpoints. No chest settings are required. The old chest flag is ignored. Without a configured pipe the mod does nothing to storage or machines.

Stand beside a pipe and point at it.

| Key | Action |
| --- | --- |
| F7 | Show the current settings |
| F8 | Cycle the side to pull from |
| F9 | Cycle the side to deliver to |

Each side cycles through Off, North, East, South, West and back to Off. Directions are relative to the pipe. Either side Off or both sides equal disables transfers. New pipes start off. Settings are saved on the placed pipe.

```text
[Ore and coal] → [Pipe A] → [Furnace] → [Pipe B] → [Bars]
```

For this layout set both pipes to pull from West and deliver East. Pipe A feeds the furnace. Pipe B collects finished bars. Leave out either pipe to handle that step manually. A turn works too, for example pull from North and deliver East.

## Transfer rules

Every ten in-game minutes each configured pipe tries one transfer.

- Chest to machine uses the game's hopper logic for a single recipe including fuel.
- Machine to chest takes finished goods only. Any overflow stays in the machine.
- Chest to chest moves one item from the first occupied slot. A blocked item waits.

Use regular or big wood and stone chests. Supported machines are kegs, preserves jars, mayonnaise machines, cheese presses, looms, oil makers and furnaces. Pipes connect directly to endpoints. Pipe chains, player backpacks and custom harvest effects are unsupported. Avoid overlapping automation mods or loops. Multiple pipes sharing a chest can each act in the same tick.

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

Tests simulate storage and machine calls. They cannot validate game API compatibility, crafting, placement or recipe consumption. Keep game files and local source references outside version control.

## First playtest

Use a disposable save. Verify that a chest beside a furnace does nothing. Craft two pipes and build the layout above. Add 10 copper ore and 2 coal. Verify no movement until both sides of A are set. Check the first bar waits until B is configured. Fill the output chest before the second bar finishes and verify that freeing a slot later yields exactly one waiting bar. Save and reload to check settings with F7. Disable or remove A and check that further ingredients stay in storage.
