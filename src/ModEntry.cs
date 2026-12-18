using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Objects;

namespace NsTut.Automation;

public sealed class ModEntry : Mod
{
    private const string Key = "NsTut.Automation/Enabled";
    private static readonly Vector2[] Directions =
        { -Vector2.UnitY, Vector2.UnitX, Vector2.UnitY, -Vector2.UnitX };

    public override void Entry(IModHelper helper)
    {
        helper.Events.Input.ButtonPressed += Toggle;
        helper.Events.GameLoop.TimeChanged += Tick;
    }

    private static bool IsStorage(Chest chest) =>
        chest.QualifiedItemId is "(BC)130" or "(BC)232" or "(BC)BigChest" or "(BC)BigStoneChest";

    private void Toggle(object? sender, ButtonPressedEventArgs e)
    {
        if (e.Button != SButton.F8 || !Context.IsPlayerFree || Context.IsMultiplayer)
            return;

        if (!Game1.currentLocation.Objects.TryGetValue(e.Cursor.GrabTile, out var obj)
            || obj is not Chest chest || !IsStorage(chest))
            return;

        bool enable = !chest.modData.ContainsKey(Key);
        if (enable)
            chest.modData[Key] = "1";
        else
            chest.modData.Remove(Key);
        Game1.showGlobalMessage(enable ? "Chest automation enabled" : "Chest automation disabled");
    }

    private void Tick(object? sender, TimeChangedEventArgs e)
    {
        if (!Context.IsWorldReady || Context.IsMultiplayer || !Context.IsMainPlayer)
            return;

        Utility.ForEachLocation(location =>
        {
            var visited = new HashSet<Vector2>();
            foreach (var pair in location.Objects.Pairs.Where(p => p.Value is Chest c
                && IsStorage(c) && c.modData.ContainsKey(Key)).ToArray())
            {
                var chest = (Chest)pair.Value;
                foreach (var offset in Directions)
                {
                    var tile = pair.Key + offset;
                    if (location.Objects.TryGetValue(tile, out var machine) && visited.Add(tile))
                        Production.Run(machine, chest);
                }
            }
            return true;
        });
    }
}
