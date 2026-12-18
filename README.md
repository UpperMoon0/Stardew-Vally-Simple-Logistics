# NsTut Automation

Experimental single-player SMAPI mod for Stardew Valley 1.6.15 on PC. The first version still needs a build and playtest against the installed game.

## Use

1. Place a wooden or stone chest (regular or big) immediately above, below, left or right of a machine.
2. Stand beside the chest, point at it and press **F8**. A message confirms the change. Press F8 again to disable it.
3. Add ingredients, for example copper ore and coal for a furnace. Leave room for output.

Every ten in-game minutes the mod checks marked chests, collects finished goods and asks idle machines to load from the same chest. The game handles recipe selection and fuel. Overflow stays on the machine. A chest can feed four machines. Use one marked chest per machine because the first adjacent marked chest found gets priority. Any compatible item in that chest can be used, including returned products.

Supported machines are kegs, preserves jars, mayonnaise machines, cheese presses, looms, oil makers and furnaces. Avoid overlapping automation mods. Custom harvest effects and multiplayer are outside this version.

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

The tests use stand-ins for game objects and exercise transfer and reload decisions. They do not validate the SMAPI integration, game APIs or actual recipes. Keep game files and local source references outside version control.

## First playtest

Use a disposable save. Check that an unmarked chest does nothing. Mark it with F8, add 10 copper ore and 2 coal, and verify two bars over two cycles. Fill the chest before collection and verify that freeing a slot later yields exactly one waiting bar. Check a diagonal chest stays idle, then save and reload to verify the toggle persists.
